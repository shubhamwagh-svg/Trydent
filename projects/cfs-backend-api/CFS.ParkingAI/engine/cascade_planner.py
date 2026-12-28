"""
Cascade Planner and Unstacking Engine.
Handles container picking validation, blocker detection, and step-by-step
reshuffle orchestration for buried containers.
"""
import logging
from typing import List, Dict, Tuple, Optional, Any
from .models import (
    ContainerPlacement, ContainerSize, ParkingSpot, PickResult, CascadingStep, ContainerInfo, Coordinate
)
from .stack_rules import ParkingStackRules

logger = logging.getLogger("CascadePlanner")

class CascadePlanner:
    @staticmethod
    def plan_pick(
        target_container_number: str,
        active_placements_by_number: Dict[str, ContainerPlacement],
        active_placements_by_cell: Dict[Tuple[str, int], ContainerPlacement],
        all_spots: Dict[str, ParkingSpot],
        parking_agent: Optional[Any] = None
    ) -> PickResult:
        """
        Evaluates picking safety for a target container.
        Detects all blocking containers above it and plans top-down cascade extraction,
        calculating the optimal empty buffer parking slot for each blocker according to its size.
        """
        clean_num = target_container_number.strip().upper()
        placement = active_placements_by_number.get(clean_num)

        if not placement or not placement.is_active:
            raise ValueError(f"Container '{clean_num}' is not currently active in yard inventory.")

        footprint_spot_ids = [cell.parking_spot_id for cell in placement.cells]
        if not footprint_spot_ids:
            # Fallback if cells not populated: use placement properties or parse location
            bay = placement.bay
            logical_stack = placement.logical_stack
            row_code = placement.row_code
            tier = placement.tier
            if not bay or not logical_stack:
                bay, logical_stack, row_code, tier = ParkingStackRules.parse_location_name(placement.parking_location)

            if placement.size == ContainerSize.FT20:
                matching = [s.id for s in all_spots.values() if s.bay == bay and s.row_code == row_code and s.stack_number == logical_stack]
                footprint_spot_ids = matching[:1]
            else:
                p1, p2 = ParkingStackRules.get_40ft_physical_stacks(logical_stack)
                matching = [s.id for s in all_spots.values() if s.bay == bay and s.row_code == row_code and s.stack_number in (p1, p2)]
                footprint_spot_ids = matching[:2]

        max_tier = max((all_spots[sid].max_tier for sid in footprint_spot_ids if sid in all_spots), default=4)

        # Detect all blockers above footprint
        is_blocked, blockers = ParkingStackRules.is_pick_blocked(
            tier=placement.tier,
            footprint_spot_ids=footprint_spot_ids,
            max_tier=max_tier,
            occupied_cells=active_placements_by_cell
        )

        # Defense-in-depth: check active placements sharing the same stack column
        if not blockers:
            for other in active_placements_by_number.values():
                if other.id == placement.id or not other.is_active:
                    continue
                is_same_column = (
                    other.bay.upper() == placement.bay.upper() and
                    other.row_code.upper() == placement.row_code.upper() and
                    (other.logical_stack == placement.logical_stack or
                     (placement.size == ContainerSize.FT40 and abs(other.logical_stack - placement.logical_stack) <= 1) or
                     (other.size == ContainerSize.FT40 and abs(other.logical_stack - placement.logical_stack) <= 1))
                )
                if is_same_column and other.tier > placement.tier:
                    if other not in blockers:
                        blockers.append(other)
            if blockers:
                is_blocked = True

        # Sort blockers top-down (highest tier first for extraction order)
        blockers_sorted = sorted(blockers, key=lambda b: b.tier, reverse=True)

        instructions: List[str] = []
        cascading_steps: List[CascadingStep] = []

        reserved_buffer_spot_ids = set(footprint_spot_ids)

        target_tier_code = ParkingStackRules.format_tier_code(placement.tier)

        if is_blocked:
            instructions.append(
                f"STOP: Container {clean_num} at tier {target_tier_code} ({placement.parking_location}) is buried under {len(blockers_sorted)} container(s)."
            )
            for idx, blocker in enumerate(blockers_sorted, 1):
                # Calculate blocker coordinate
                blocker_coord = blocker.center_point
                if not blocker_coord:
                    # Lookup center of blocker's spots
                    b_spot_ids = [c.parking_spot_id for c in blocker.cells]
                    if b_spot_ids and b_spot_ids[0] in all_spots:
                        blocker_coord = all_spots[b_spot_ids[0]].center
                    else:
                        blocker_coord = Coordinate(lat=18.9035, lon=73.0470)

                recommended_slot_str: Optional[str] = None
                buf_coord: Optional[Coordinate] = None
                suggested_buffer_slots = []

                # If parking_agent is provided, find the best empty slot for this blocker.
                blocker_metadata_verified = True
                if parking_agent:
                    try:
                        b_info = ContainerInfo(
                            container_number=blocker.container_number,
                            size=blocker.size,
                            weight_kg=max(blocker.weight_kg, 14000.0),
                            cargo_type=blocker.cargo_type,
                            hold_type=blocker.hold_type,
                            etd=blocker.etd,
                            container_type=blocker.container_type,
                            movement_category=blocker.movement_category,
                            special_handling=blocker.special_handling,
                            task_purpose="REHANDLE",
                            task_type="Rehandle",
                            size_verified=True,
                            weight_verified=True,
                            cargo_verified=True,
                            hold_verified=True,
                        )
                        # Restrict buffer suggestions strictly to THAT BLOCK ONLY
                        target_block = blocker.bay or (blocker.parking_location.split('-')[0] if blocker.parking_location else placement.bay)

                        # Exclude target container footprint spots so blocker isn't put back on the same column
                        recs = parking_agent.recommend_parking_slot(
                            b_info,
                            origin_coord=blocker_coord,
                            top_k=4,
                            target_bay=target_block,
                            exclude_spot_ids=set(reserved_buffer_spot_ids)
                        )
                        # Fallback only if the current block has zero available slots
                        if not recs:
                            logger.warning(f"Block {target_block} has no available buffer slots for blocker {blocker.container_number}; expanding search.")
                            recs = parking_agent.recommend_parking_slot(
                                b_info,
                                origin_coord=blocker_coord,
                                top_k=4,
                                exclude_spot_ids=set(reserved_buffer_spot_ids)
                            )

                        if recs:
                            suggested_buffer_slots = recs[:4]
                            best_buf = recs[0]
                            recommended_slot_str = best_buf.parking_location
                            buf_coord = best_buf.center_coord
                            reserved_buffer_spot_ids.update(best_buf.physical_spot_ids)
                    except Exception as e:
                        logger.warning(f"Error computing buffer slot for blocker {blocker.container_number}: {e}")

                b_tier_code = ParkingStackRules.format_tier_code(blocker.tier)
                if recommended_slot_str:
                    inst = f"Step {idx}: Unstack blocker {blocker.container_number} ({blocker.size.value}FT) at tier {b_tier_code} ({blocker.parking_location}) and relocate to buffer slot {recommended_slot_str} (Rank #1 of {len(suggested_buffer_slots)} suggested slots)."
                elif parking_agent and not blocker_metadata_verified:
                    inst = (f"Step {idx}: Unstack blocker {blocker.container_number} ({blocker.size.value}FT) at tier "
                            f"{b_tier_code} ({blocker.parking_location}); automated buffer placement withheld because "
                            "authoritative blocker weight/cargo/hold metadata is incomplete.")
                else:
                    inst = f"Step {idx}: Unstack blocker {blocker.container_number} ({blocker.size.value}FT) at tier {b_tier_code} ({blocker.parking_location}) to temporary buffer."

                instructions.append(inst)
                cascading_steps.append(CascadingStep(
                    step_number=idx,
                    blocker_container_number=blocker.container_number,
                    blocker_size=blocker.size.value,
                    blocker_weight_kg=blocker.weight_kg,
                    current_location=blocker.parking_location,
                    current_tier=blocker.tier,
                    current_coordinates=blocker_coord,
                    recommended_buffer_slot=recommended_slot_str,
                    buffer_coordinates=buf_coord,
                    suggested_buffer_slots=suggested_buffer_slots,
                    instruction=inst
                ))

            instructions.append(
                f"Step {len(blockers_sorted) + 1}: Target container {clean_num} is now clear for direct lift and transfer onto trailer."
            )
        else:
            instructions.append(
                f"CLEAR: Container {clean_num} at tier {target_tier_code} ({placement.parking_location}) has zero blockers and is ready for immediate pick."
            )

        return PickResult(
            container_number=clean_num,
            parking_location=placement.parking_location,
            size=placement.size,
            tier=placement.tier,
            tier_code=ParkingStackRules.format_tier_code(placement.tier),
            physical_spot_ids=footprint_spot_ids,
            is_blocked=is_blocked,
            can_pick_immediately=not is_blocked,
            total_blockers=len(blockers_sorted),
            blocking_containers=blockers_sorted,
            cascade_moves_required=len(blockers_sorted),
            cascading_steps=cascading_steps,
            instructions=instructions
        )
