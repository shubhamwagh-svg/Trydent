"""Mandatory hard-constraint evaluator for parking candidates.

Unlike the original implementation, every H01-H22 gate has executable policy.
The extended policies are deliberately conservative: special cargo/operations
must be explicitly supported by yard metadata rather than silently allowed.
"""
from __future__ import annotations

from datetime import datetime, timezone
from typing import Dict, List, Set, Tuple

from .models import (
    CargoType,
    ContainerInfo,
    ContainerPlacement,
    ContainerSize,
    HoldType,
    ParkingSpot,
    SlotReservation,
)
from .stack_rules import ParkingStackRules

try:
    from config import config
except ImportError:  # pragma: no cover
    from ..config import config


class HardConstraintEvaluator:
    AUTHORIZED_PURPOSES = {
        "PARK", "DROP", "REHANDLE", "HOUSEKEEPING", "CUSTOMS_EXAM",
        "REEFER_STORAGE", "HAZMAT_STORAGE",
    }

    @staticmethod
    def evaluate_candidate(
        container: ContainerInfo,
        footprint_spots: List[ParkingSpot],
        target_tier: int,
        occupied_cells: Set[Tuple[str, int]],
        active_placements: Dict[Tuple[str, int], ContainerPlacement],
        active_reservations: List[SlotReservation],
        spots_by_nomenclature: Optional[Dict[Tuple[str, str, int], ParkingSpot]] = None,
    ) -> Tuple[bool, Dict[str, bool], List[str]]:
        results: Dict[str, bool] = {}
        failures: List[str] = []

        def check(code: str, ok: bool, failure: str) -> None:
            results[code] = bool(ok)
            if not ok:
                failures.append(f"{code}: {failure}")

        # H01: Valid container identity.
        check("H01", bool(container.container_number and container.container_number.strip()), "Invalid or missing container number.")

        # H02: The requested operation must be a recognized yard purpose.
        purpose = (container.task_purpose or "").strip().upper()
        check("H02", purpose in HardConstraintEvaluator.AUTHORIZED_PURPOSES, f"Unauthorized task purpose '{purpose}'.")

        # H03: Holds block ordinary parking, but an explicit customs exam move may proceed.
        hold_ok = container.hold_type in (HoldType.NONE, HoldType.SYSTEM)
        if purpose == "CUSTOMS_EXAM" and container.hold_type in (HoldType.CUSTOMS, HoldType.REGULATORY):
            hold_ok = True
        check("H03", hold_ok, f"Container has active {container.hold_type.value} hold for this task purpose.")

        # H04: All physical footprints are operational.
        check("H04", bool(footprint_spots) and all(s.is_active for s in footprint_spots), "One or more parking spots is inactive.")

        # H05: Target cells must be neither occupied nor actively reserved.
        is_free_from_occupation = all((s.id, target_tier) not in occupied_cells for s in footprint_spots)
        is_free_from_reservation = not any(
            r.tier == target_tier and any(s.id in r.physical_spot_ids for s in footprint_spots)
            for r in active_reservations
        )
        check("H05", is_free_from_occupation and is_free_from_reservation, "Slot/tier is occupied or reserved.")

        # H06: Physical footprint and 45FT explicit capability.
        footprint_ok = False
        if container.size == ContainerSize.FT20:
            footprint_ok = len(footprint_spots) == 1 and ParkingStackRules.is_valid_physical_20ft_stack(footprint_spots[0].stack_number)
        elif container.size in (ContainerSize.FT40, ContainerSize.FT45) and len(footprint_spots) == 2:
            s1, s2 = sorted(footprint_spots, key=lambda s: s.stack_number)
            # Physical distance on live map check: centers must not be separated by gaps/driveways (> 7.8m)!
            dlat = (s2.center.lat - s1.center.lat) * 111320.0 if (s1.center and s2.center) else 0.0
            dlon = (s2.center.lon - s1.center.lon) * 105280.0 if (s1.center and s2.center) else 0.0
            dist_m = (dlat**2 + dlon**2)**0.5
            # Known physical gaps and isolated spots (B-9, B-13 <-> B-15, B-7 <-> B-9, B-17 <-> B-19)
            is_gap = s1.bay.upper() == "B" and (
                s1.stack_number == 9 or s2.stack_number == 9
                or (s1.stack_number == 13 and s2.stack_number == 15)
                or (s1.stack_number == 7 and s2.stack_number == 9)
                or (s1.stack_number == 17 and s2.stack_number == 19)
            )
            is_surveyed_live_spot = bool(s1.boundary and len(s1.boundary) >= 4 and s2.boundary and len(s2.boundary) >= 4)
            is_contiguous = (not is_surveyed_live_spot) or (dist_m <= 7.8)

            footprint_ok = (
                s1.bay.upper() == s2.bay.upper()
                and s1.row_code.upper() == s2.row_code.upper()
                and s2.stack_number == s1.stack_number + 2
                and not is_gap
                and is_contiguous
            )
            if container.size == ContainerSize.FT45:
                footprint_ok = footprint_ok and all(s.supports_45ft for s in footprint_spots)
        check("H06", footprint_ok, f"Invalid physical footprint for {container.size.value}FT container (must be contiguous <= 7.8m along same row).")

        # H07: Tier limit.
        max_tier = min((s.max_tier for s in footprint_spots), default=0)
        check("H07", 1 <= target_tier <= max_tier, f"Target tier {target_tier} exceeds max tier {max_tier}.")

        # H08: Weight hierarchy; heavier units must not be stacked on materially lighter support.
        weight_ok = True
        if target_tier > 1:
            for s in footprint_spots:
                under = active_placements.get((s.id, target_tier - 1))
                if under and under.weight_kg <= 0:
                    # Unknown supporting weight is not safe for an automated upper-tier decision.
                    weight_ok = False
                    break
                if under and container.weight_kg > under.weight_kg * 1.15:
                    weight_ok = False
                    break
        check("H08", weight_ok, "Weight hierarchy violation: heavier container would overload a lighter supporting container.")

        # H09: Reefer/powered containers require powered footprints.
        needs_power = container.is_reefer or container.requires_power or container.cargo_type == CargoType.REEFER
        check("H09", (not needs_power) or all(s.is_reefer_equipped for s in footprint_spots), "Reefer container requires powered reefer positions.")

        # H10: Hazmat requires approved zone.
        hazmat = container.cargo_type == CargoType.HAZMAT or bool(container.imo_class)
        check("H10", (not hazmat) or all(s.is_hazmat_approved for s in footprint_spots), "Hazmat container requires approved hazmat positions.")

        # H11: OOG requires an explicit OOG-approved footprint.
        oog = container.is_oog or container.cargo_type == CargoType.OOG
        check("H11", (not oog) or all(s.is_oog_approved for s in footprint_spots), "OOG container requires an OOG-approved footprint.")

        # H12: Customs examination moves must use the designated examination zone.
        check("H12", purpose != "CUSTOMS_EXAM" or all(s.is_customs_exam_zone for s in footprint_spots), "Customs examination requires an examination zone.")

        # H13: Optional shipping-line segregation.
        line_ok = True
        if container.line_operator:
            requested = container.line_operator.strip().upper()
            for s in footprint_spots:
                allowed = {x.strip().upper() for x in s.allowed_line_operators}
                if allowed and requested not in allowed:
                    line_ok = False
                    break
        check("H13", line_ok, "Shipping-line segregation policy does not allow this footprint.")

        # H14: Equipment Route Accessibility - reach-stacker transit corridor and approach lane must be unobstructed.
        route_ok = all(s.route_accessible for s in footprint_spots)
        transit_msg = "Reach-stacker route to candidate is blocked/unavailable."
        if route_ok and spots_by_nomenclature:
            from .reach_kinematics import ReachKinematics
            for s in footprint_spots:
                depth = ReachKinematics.get_row_depth_index(s.row_code, s.bay) if s.row_code else (getattr(s, "row_depth_index", 1) or 1)
                if depth <= 1:
                    continue
                bay_clean = s.bay.upper()
                is_two_sided = bay_clean in ("C", "CX", "D")

                if not is_two_sided:
                    # Single-sided bay (e.g. Bay B, F, E, G): working aisle is strictly in front of Row A
                    cand_char = s.row_code.upper()[0]
                    for r_ord in range(ord('A'), ord(cand_char)):
                        front_row = chr(r_ord)
                        front_spot = spots_by_nomenclature.get((bay_clean, front_row, s.stack_number))
                        if front_spot:
                            front_has_containers = (
                                ((front_spot.active_containers or 0) > 0)
                                or any((front_spot.id, t) in occupied_cells or (front_spot.id, t) in active_placements for t in range(1, front_spot.max_tier + 1))
                                or any(r.tier >= 1 and front_spot.id in r.physical_spot_ids for r in active_reservations)
                            )
                            if front_has_containers:
                                occupied_front_tiers = [
                                    t for t in range(1, front_spot.max_tier + 1)
                                    if (front_spot.id, t) in occupied_cells or (front_spot.id, t) in active_placements or any(r.tier == t and front_spot.id in r.physical_spot_ids for r in active_reservations)
                                ]
                                max_front_tier = max(occupied_front_tiers) if occupied_front_tiers else (front_spot.active_containers or 1)
                                if target_tier == 1 or max_front_tier >= target_tier:
                                    route_ok = False
                                    p = active_placements.get((front_spot.id, max_front_tier))
                                    p_desc = getattr(p, "parking_location", f"{front_spot.name} (Tier {max_front_tier})") if p else f"{front_spot.name} (Tier {max_front_tier})"
                                    transit_msg = (
                                        f"Reach-stacker approach corridor obstructed: Row {front_row} in front is occupied by {p_desc}, "
                                        f"physically blocking boom access to {s.name} at Tier {ParkingStackRules.format_tier_code(target_tier)}."
                                    )
                                    break
                    if not route_ok:
                        break
                else:
                    # Two-sided bay (Bay C / D): check approach from nearest aisle side
                    cand_char = s.row_code.upper()[0]
                    if ord(cand_char) <= ord('E'):
                        for r_ord in range(ord('A'), ord(cand_char)):
                            front_row = chr(r_ord)
                            front_spot = spots_by_nomenclature.get((bay_clean, front_row, s.stack_number))
                            if front_spot:
                                front_has = ((front_spot.active_containers or 0) > 0) or any((front_spot.id, t) in occupied_cells or (front_spot.id, t) in active_placements for t in range(1, front_spot.max_tier + 1))
                                if front_has:
                                    tiers = [t for t in range(1, front_spot.max_tier + 1) if (front_spot.id, t) in occupied_cells or (front_spot.id, t) in active_placements]
                                    max_t = max(tiers) if tiers else (front_spot.active_containers or 1)
                                    if target_tier == 1 or max_t >= target_tier:
                                        route_ok = False
                                        transit_msg = f"Approach corridor from Row A obstructed by {front_spot.name} (Tier {max_t})."
                                        break
                    else:
                        for r_ord in range(ord('J'), ord(cand_char), -1):
                            front_row = chr(r_ord)
                            front_spot = spots_by_nomenclature.get((bay_clean, front_row, s.stack_number))
                            if front_spot:
                                front_has = ((front_spot.active_containers or 0) > 0) or any((front_spot.id, t) in occupied_cells or (front_spot.id, t) in active_placements for t in range(1, front_spot.max_tier + 1))
                                if front_has:
                                    tiers = [t for t in range(1, front_spot.max_tier + 1) if (front_spot.id, t) in occupied_cells or (front_spot.id, t) in active_placements]
                                    max_t = max(tiers) if tiers else (front_spot.active_containers or 1)
                                    if target_tier == 1 or max_t >= target_tier:
                                        route_ok = False
                                        transit_msg = f"Approach corridor from Row {front_row} obstructed by {front_spot.name} (Tier {max_t})."
                                        break
                    if not route_ok:
                        break
        check("H14", route_ok, transit_msg)

        # H15: Continuous structural support & shuffling rule
        check(
            "H15",
            ParkingStackRules.can_place_at_tier(
                target_tier,
                footprint_spots,
                occupied_cells,
                active_placements=active_placements,
                container_size=container.size,
            ),
            "Underlying tiers do not provide continuous structural support or violate shuffling constraints.",
        )

        # H16: Yard sensor/state source for the position is online.
        check("H16", all(s.sensor_online for s in footprint_spots), "One or more position sensors/state feeds is offline.")

        # H17: Static position weight limit.
        check("H17", all(container.weight_kg <= s.max_container_weight_kg for s in footprint_spots), "Container exceeds parking-position gross weight limit.")

        # H18: Ground/stack bearing condition.
        check("H18", all(s.ground_bearing_ok for s in footprint_spots), "Ground/stack bearing condition is not approved.")

        # H19: Fire/emergency lane clearance.
        check("H19", all(s.fire_lane_clear for s in footprint_spots), "Candidate conflicts with fire/emergency lane clearance.")

        # H20: Operational lockout/maintenance block.
        check("H20", all(not s.is_blocked for s in footprint_spots), "Candidate is operationally blocked/locked out.")

        # H21: Candidate state must be fresh enough for automated allocation.
        now = datetime.now(timezone.utc)
        stale_after = max(config.runtime.state_stale_after_seconds * 2, 300)
        fresh = all((now - s.state_updated_at).total_seconds() <= stale_after for s in footprint_spots)
        check("H21", fresh, "Parking-position state is stale; refresh yard state before allocation.")

        # H22: Footprint identity consistency / duplicate physical-cell guard.
        ids = [s.id for s in footprint_spots]
        expected_count = 1 if container.size == ContainerSize.FT20 else 2
        consistency = len(ids) == expected_count and len(set(ids)) == len(ids)
        check("H22", consistency, "Candidate footprint contains duplicate/inconsistent physical cells.")

        # H23: Equipment reach kinematics & lifting capacity by row depth
        reach_ok = True
        reach_msg = "OK"
        from .reach_kinematics import ReachKinematics
        for s in footprint_spots:
            depth = getattr(s, "row_depth_index", None) or ReachKinematics.get_row_depth_index(s.row_code, s.bay)
            wall_backed = getattr(s, "is_wall_backed", False) or s.bay.upper() in ("A", "W")
            two_sided = s.bay.upper() in ("C", "CX", "D")
            ok, msg = ReachKinematics.evaluate_reach_capacity(
                row_depth=depth,
                gross_weight_kg=container.weight_kg,
                is_wall_backed=wall_backed,
                has_two_sided_access=two_sided
            )
            if not ok:
                reach_ok = False
                reach_msg = msg
                break
        check("H23", reach_ok, reach_msg)

        return all(results.values()), results, failures
