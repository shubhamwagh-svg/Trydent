"""
CFS SmartYard AI Parking Allocation Agent.
Orchestrates Candidate Discovery, Hard Constraint Validation (H01-H22),
Multi-Criteria Cost Optimization, Explainable Top-K Recommendations,
Atomic Slot Reservation, and Blocker Detection on Container Pick.
"""
from typing import List, Dict, Tuple, Optional, Set, Any, Iterable
from datetime import datetime, timezone, timedelta
import uuid

from .models import (
    Coordinate, ContainerInfo, ContainerSize, CargoType, HoldType,
    ScenarioType, ParkingSpot, ContainerPlacement, PlacementCell, SlotReservation,
    RecommendationCandidate, CandidateScoreBreakdown, PickResult,
    ReachStacker, EquipmentStatus
)
from .stack_rules import ParkingStackRules
from .hard_constraints import HardConstraintEvaluator
from .cost_model import CostModelCalculator
from .cascade_planner import CascadePlanner
from .rule_evaluator import RuleEvaluator, TaskRuleModel
from .reach_kinematics import ReachKinematics
try:
    from config import config
except ImportError:
    from ..config import config

def is_matching_bay_or_block(spot_bay: str, target_bay: Optional[str]) -> bool:
    """Checks whether a spot's bay matches the requested bay or block family."""
    if not target_bay:
        return True
    s_b = (spot_bay or "").strip().upper()
    t_b = (target_bay or "").strip().upper()
    if s_b == t_b:
        return True
    # Normalize aliases to main block letter (e.g. BX belongs to Block B)
    block_aliases = {
        "BX": "B",
        "CX": "C",
        "EX": "E", "ED": "E",
        "HS": "H",
        "14": "F"
    }
    return block_aliases.get(s_b, s_b) == block_aliases.get(t_b, t_b)

PENDING_TASK_STATUSES = {
    "UNASSIGNED", "ASSIGNED", "IN_PROGRESS", "INPROGRESS", "IN-PROGRESS",
    "IN_REVIEW", "IN-REVIEW",
    "PENDING", "STARTED", "WAITING", "ARRIVED_AT_DROPOFF", "ARRIVED_AT_PICKUP",
    "PICKUP_DONE", "ACTIVE", "ON_HOLD"
}

class SmartYardAIParkingAgent:
    def __init__(self, cost_calculator: Optional[CostModelCalculator] = None):
        self.cost_calculator = cost_calculator or CostModelCalculator(config.weights)
        self.spots: Dict[str, ParkingSpot] = {}
        # Key: (bay, row_code, stack_number) -> ParkingSpot
        self.spots_by_nomenclature: Dict[Tuple[str, str, int], ParkingSpot] = {}
        # Key: (spot_id, tier) -> ContainerPlacement
        self.active_placements: Dict[Tuple[str, int], ContainerPlacement] = {}
        # Key: container_number -> ContainerPlacement
        self.placements_by_number: Dict[str, ContainerPlacement] = {}
        # Active slot reservations
        self.reservations: List[SlotReservation] = []
        # Reach Stackers and handling equipment
        self.reach_stackers: Dict[str, ReachStacker] = {}
        # Active CFS operational rules
        self.task_rules: List[TaskRuleModel] = []
        # Inbound and outbound gate locations based on surveyed Gate-In coordinates
        self.inbound_gate: Coordinate = Coordinate(lat=config.gate_in.centroid_lat, lon=config.gate_in.centroid_lon)
        self.outbound_gate: Coordinate = Coordinate(lat=config.gate_in.centroid_lat, lon=config.gate_in.centroid_lon)

    def load_reach_stackers(self, stackers: List[ReachStacker]):
        """Registers active Reach Stackers and cranes."""
        self.reach_stackers.clear()
        for rs in stackers:
            self.reach_stackers[rs.equipment_id] = rs

    def find_best_reach_stacker(
        self,
        container_size: ContainerSize,
        in_gate_coord: Coordinate,
        target_spot_coord: Optional[Coordinate] = None
    ) -> Tuple[Optional[ReachStacker], Optional[float]]:
        """
        Finds the Reach Stacker that is FREE and equipped to handle the container size,
        selecting the machine nearest to the target empty spot from the gate.
        """
        if not self.reach_stackers:
            return None, None

        candidates = [
            rs for rs in self.reach_stackers.values()
            if rs.status == EquipmentStatus.FREE and container_size in rs.spreader_capabilities
        ]
        if not candidates:
            # Safety first: never assign a free machine that does not explicitly
            # advertise the required spreader/container-size capability.
            return None, None

        def _calc_dist(c1: Coordinate, c2: Coordinate) -> float:
            dlat = (c2.lat - c1.lat) * 111320.0
            dlon = (c2.lon - c1.lon) * 105280.0
            return (dlat**2 + dlon**2)**0.5

        def _score_stacker(rs: ReachStacker) -> float:
            # Distance from stacker to gate-in
            d_to_gate = _calc_dist(rs.current_coordinate, in_gate_coord)
            # Distance from stacker to target empty spot
            d_to_spot = _calc_dist(rs.current_coordinate, target_spot_coord) if target_spot_coord else 0.0
            # Total path: Machine positioned between Gate-In and the target empty spot
            effective_dist = d_to_gate + (0.5 * d_to_spot if target_spot_coord else 0.0)
            # Spreader adjustment transition penalty if spreader mode differs
            if rs.current_spreader_mode != container_size:
                effective_dist += 25.0
            return effective_dist

        best_rs = min(candidates, key=_score_stacker)
        dist_result = _calc_dist(best_rs.current_coordinate, in_gate_coord)
        return best_rs, round(dist_result, 1)

    def load_spots(self, spots: List[ParkingSpot]):
        """Registers physical 20FT surveyed parking spots into agent memory."""
        self.spots.clear()
        self.spots_by_nomenclature.clear()
        for s in spots:
            self.spots[s.id] = s
            self.spots_by_nomenclature[(s.bay.upper(), s.row_code.upper(), s.stack_number)] = s

    def load_placements(self, placements: List[ContainerPlacement]):
        """Registers active container placements and occupancy cells."""
        self.active_placements.clear()
        self.placements_by_number.clear()
        for p in placements:
            if p.is_active:
                is_pending = getattr(p, "is_reservation", False) or (getattr(p, "task_status", None) and p.task_status in PENDING_TASK_STATUSES)
                is_inv = getattr(p, "is_inventory_record", False)
                # If any cell is mapped to a spot that explicitly reports active_containers == 0,
                # the spot is physically empty so this placement cannot be active unless it is an active/unassigned task reservation
                # or an authoritative Gate inventory record.
                if not is_pending and not is_inv and any(
                    self.spots.get(cell.parking_spot_id) is not None
                    and self.spots[cell.parking_spot_id].active_containers == 0
                    for cell in p.cells
                ):
                    continue
                self.placements_by_number[p.container_number.upper()] = p
                for cell in p.cells:
                    self.active_placements[(cell.parking_spot_id, cell.tier)] = p

    def load_reservations(self, reservations: List[SlotReservation]):
        """Registers active slot reservations into agent memory."""
        now = datetime.now(timezone.utc)
        active_in_mem = [r for r in self.reservations if r.expires_at > now and not r.reservation_id.startswith("task-")]
        seen_keys = {(tuple(sorted(r.physical_spot_ids)), r.tier) for r in active_in_mem}
        merged = list(active_in_mem)
        for r in reservations:
            key = (tuple(sorted(r.physical_spot_ids)), r.tier)
            if key not in seen_keys:
                seen_keys.add(key)
                merged.append(r)
        self.reservations = merged

    def load_task_rules(self, rules: List[TaskRuleModel]):
        """Registers active CFS operational rules."""
        self.task_rules = list(rules)

    def get_occupied_cells_set(self) -> Set[Tuple[str, int]]:
        """Returns set of (spot_id, tier) tuples currently occupied."""
        occupied = set(self.active_placements.keys())
        for spot in self.spots.values():
            cnt = spot.active_containers
            if cnt is not None and cnt > 0:
                for t in range(1, cnt + 1):
                    occupied.add((spot.id, t))
            elif cnt == 0 and (spot.id, 1) not in self.active_placements:
                occupied.discard((spot.id, 1))
        return occupied

    def purge_expired_reservations(self):
        """Removes expired slot reservations."""
        now = datetime.now(timezone.utc)
        self.reservations = [r for r in self.reservations if r.expires_at > now]

    def _resolve_excluded_locations(
        self,
        exclude_locations: Optional[Iterable[str]],
    ) -> Tuple[Set[str], Set[Tuple[str, int]]]:
        """Convert caller-supplied reserved location codes into exact names and (spot_id, tier) pairs."""
        excluded_names: Set[str] = set()
        excluded_spot_tiers: Set[Tuple[str, int]] = set()
        if not exclude_locations:
            return excluded_names, excluded_spot_tiers

        for raw_loc in exclude_locations:
            loc_clean = str(raw_loc or "").strip().upper()
            if not loc_clean or loc_clean in {"GATE", "UNKNOWN", "UNASSIGNED"}:
                continue
            excluded_names.add(loc_clean)
            try:
                bay, stack_num, row_code, tier = ParkingStackRules.parse_location_name(loc_clean)
                canonical = ParkingStackRules.create_location_name(bay, stack_num, row_code, tier)
                excluded_names.add(canonical.upper())
                if ParkingStackRules.is_valid_physical_20ft_stack(stack_num):
                    phys_stacks = [stack_num]
                else:
                    phys_stacks = list(ParkingStackRules.get_40ft_physical_stacks(stack_num))
                for ps in phys_stacks:
                    spot = self.spots_by_nomenclature.get((bay.upper(), row_code.upper(), ps))
                    if spot is not None:
                        excluded_spot_tiers.add((spot.id, tier))
            except Exception:
                # Non-standard destination strings still match excluded_names verbatim.
                continue

        return excluded_names, excluded_spot_tiers

    def recommend_parking_slot(
        self,
        container: ContainerInfo,
        origin_coord: Coordinate,
        top_k: int = 5,
        target_bay: Optional[str] = None,
        exclude_spot_ids: Optional[Set[str]] = None,
        exclude_locations: Optional[Iterable[str]] = None,
    ) -> List[RecommendationCandidate]:
        """
        Main AI Agent workflow:
        1. Clean expired reservations.
        2. Generate feasible candidate footprints & tiers for 20FT vs 40FT.
        3. Apply 22 Hard Constraints (H01-H22) to filter out illegal/unsafe slots.
        4. Apply multi-factor Cost Model (Travel, Rehandles, Departure, Congestion, Fragmentation, Energy).
        5. Rank candidates, flag nearest vs best, and formulate human-readable explanations.
        """
        self.purge_expired_reservations()
        occupied_cells = self.get_occupied_cells_set()

        candidates: List[RecommendationCandidate] = []
        all_spots_list = list(self.spots.values())

        # Step 0: Match active CFS operational rules against container attributes
        matched_rules = RuleEvaluator.match_rules(
            self.task_rules,
            container_type=getattr(container, "container_type", None),
            movement_category=getattr(container, "movement_category", None),
            special_handling=getattr(container, "special_handling", None),
            container_size=container.size.value if hasattr(container.size, "value") else int(container.size),
            cargo_type=container.cargo_type.value if hasattr(container.cargo_type, "value") else str(container.cargo_type),
            is_reefer=container.is_reefer,
            requires_power=container.requires_power,
            hold_type=container.hold_type.value if hasattr(container.hold_type, "value") else str(container.hold_type),
            is_oog=container.is_oog,
            task_purpose=container.task_purpose,
            weight_kg=getattr(container, "weight_kg", None),
        )
        exact_rule_locs, base_rule_slots, rule_blocks, is_critical_rule, primary_rule = (
            RuleEvaluator.extract_rule_allocations(matched_rules)
        )

        # Precompute yard scoring & reservation indexes once per recommendation call
        scoring_ctx = self.cost_calculator.build_scoring_context(all_spots_list, self.active_placements)
        excluded_loc_names, excluded_spot_tiers = self._resolve_excluded_locations(exclude_locations)
        reserved_spot_tiers = {
            (spot_id, r.tier)
            for r in self.reservations
            for spot_id in r.physical_spot_ids
        } | excluded_spot_tiers

        # Step 1: Candidate Footprint Discovery
        if container.size == ContainerSize.FT20:
            # 20FT: Each single physical 20FT spot
            for spot in all_spots_list:
                if target_bay and not is_matching_bay_or_block(spot.bay, target_bay):
                    continue
                if not spot.is_active:
                    continue
                if exclude_spot_ids and spot.id in exclude_spot_ids:
                    continue

                # If spot explicitly reports active_containers == 0,
                # Ground tier (tier 1 / 'G') is definitely free UNLESS actively occupied or reserved!
                is_spot_reserved_t1 = (spot.id, 1) in reserved_spot_tiers
                if spot.active_containers == 0 and (spot.id, 1) not in self.active_placements and not is_spot_reserved_t1:
                    occupied_cells.discard((spot.id, 1))

                for tier in range(1, spot.max_tier + 1):
                    if spot.active_containers == 0 and tier > 1:
                        # Cannot stack on upper tiers when ground tier is empty
                        continue

                    # Quick preliminary filter: tier must be neither occupied nor reserved
                    is_reserved = (spot.id, tier) in reserved_spot_tiers
                    if (
                        is_reserved
                        or (spot.id, tier) in occupied_cells
                        or (spot.id, tier) in self.active_placements
                    ):
                        continue

                    footprint = [spot]
                    # Evaluate Hard Constraints
                    is_eligible, hard_results, failures = HardConstraintEvaluator.evaluate_candidate(
                        container=container,
                        footprint_spots=footprint,
                        target_tier=tier,
                        occupied_cells=occupied_cells,
                        active_placements=self.active_placements,
                        active_reservations=self.reservations,
                        spots_by_nomenclature=self.spots_by_nomenclature,
                    )

                    if not is_eligible:
                        continue

                    # Compute Cost Model
                    score, dist_m = self.cost_calculator.compute_candidate_score(
                        container=container,
                        origin_coord=origin_coord,
                        candidate_center=spot.center,
                        footprint_spots=footprint,
                        target_tier=tier,
                        active_placements=self.active_placements,
                        all_spots=all_spots_list,
                        outbound_gate_coord=self.outbound_gate,
                        scoring_ctx=scoring_ctx,
                    )

                    loc_name = ParkingStackRules.create_location_name(
                        spot.bay, spot.stack_number, spot.row_code, tier
                    )
                    if loc_name.upper() in excluded_loc_names:
                        continue

                    # Vertical stack completion priority (G -> 1 -> 2 -> 3)
                    # Operational rule: Always complete a started stack up to max tier before opening new ground spots
                    cand_explanation = ""
                    under_p = self.active_placements.get((spot.id, tier - 1)) if tier > 1 else None
                    is_burial = bool(under_p and under_p.etd and container.etd and under_p.etd < container.etd)
                    is_matching_20ft = (under_p is None) or (under_p.size == ContainerSize.FT20)
                    is_supported = (spot.id, tier - 1) in occupied_cells or bool(spot.active_containers and spot.active_containers >= tier - 1)
                    is_valid_20ft_stack = tier > 1 and is_matching_20ft and not is_burial and is_supported

                    if is_valid_20ft_stack:
                        score.total_cost = max(0.05, score.total_cost - 1.5)
                        cand_explanation = (
                            f"Priority Vertical Completion: Stacking at {loc_name} (Tier {ParkingStackRules.format_tier_code(tier)}). "
                            "Rule: Complete existing stack up to Tier 3 before opening new ground spots."
                        )
                    elif tier == 1:
                        # Ground slot row and stack progression (local tie-breaker without cross-bay distortion)
                        row_idx = min(abs(ord(spot.row_code.upper()) - ord('A')), abs(ord(spot.row_code.upper()) - ord('F')))
                        score.total_cost += row_idx * 0.05 + (spot.stack_number - 1) * 0.001
                        cand_explanation = (
                            f"20FT ground slot at {loc_name} along Row {spot.row_code}."
                        )

                    # Check companion side-fill rule:
                    # If placing 20FT on Level 2 (Tier 1) on top of Ground 40FT:
                    # If companion side of Tier 1 already has a 20FT container, prioritize this slot!
                    if tier == 2:  # Tier 1 in G-1-2-3 notation
                        under_g = self.active_placements.get((spot.id, 1))
                        if under_g and under_g.size in (ContainerSize.FT40, ContainerSize.FT45):
                            logical = ParkingStackRules.get_40ft_logical_stack(spot.stack_number)
                            p1_s, p2_s = ParkingStackRules.get_40ft_physical_stacks(logical)
                            partner_num = p2_s if spot.stack_number == p1_s else p1_s
                            partner_spot = self.spots_by_nomenclature.get((spot.bay.upper(), spot.row_code.upper(), partner_num))
                            if partner_spot:
                                partner_level2 = self.active_placements.get((partner_spot.id, 2))
                                if partner_level2 and partner_level2.size == ContainerSize.FT20:
                                    score.fragmentation_cost = 0.0
                                    score.rehandle_cost = 0.0
                                    score.total_cost = max(0.05, score.total_cost - 40.0)
                                    cand_explanation = "Priority: Fills companion side of Tier 1 above Ground 40FT container to complete tier."

                    # Rule evaluation
                    rule_bonus, win_rule, rule_exp = RuleEvaluator.evaluate_candidate_for_rules(
                        candidate_location=loc_name,
                        bay=spot.bay,
                        physical_spot_names=[spot.name],
                        logical_location=None,
                        odd_location=loc_name,
                        exact_locations=exact_rule_locs,
                        base_slots=base_rule_slots,
                        allocated_blocks=rule_blocks,
                        matched_rules=matched_rules
                    )
                    if rule_bonus > 0:
                        score.total_cost = max(0.01, score.total_cost - rule_bonus)
                        cand_explanation = f"{rule_exp} {cand_explanation}".strip()

                    candidates.append(
                        RecommendationCandidate(
                            parking_location=loc_name,
                            tier=tier,
                            tier_code=ParkingStackRules.format_tier_code(tier),
                            logical_stack=spot.stack_number,
                            bay=spot.bay,
                            row_code=spot.row_code,
                            physical_spot_names=[spot.name],
                            physical_spot_ids=[spot.id],
                            center_coord=spot.center,
                            distance_meters=round(dist_m, 1),
                            score=score,
                            ai_score=round(max(0.0, 100.0 - score.total_cost), 2),
                            hard_checks=hard_results,
                            explanation=cand_explanation,
                            matched_rule_id=win_rule.id if win_rule else None,
                            matched_rule_name=win_rule.name if win_rule else None,
                            matched_rule_priority=win_rule.priority if win_rule else None,
                            matched_rules=[r.name for r in matched_rules],
                        )
                    )

        elif container.size in (ContainerSize.FT40, ContainerSize.FT45):
            # 40FT: Group physical 20FT spots by (Bay, RowCode) and form contiguous physical pairs (s1, s2).
            # Operational rule: spots must be physically contiguous on live map (distance <= 7.8m).
            # Non-contiguous spots across driveways or isolated spots (e.g. B-9) cannot hold 40ft containers.
            grouped_pairs: Dict[Tuple[str, str, int], Tuple[ParkingSpot, ParkingSpot]] = {}
            spots_by_row: Dict[Tuple[str, str], List[ParkingSpot]] = {}
            for spot in all_spots_list:
                if target_bay and not is_matching_bay_or_block(spot.bay, target_bay):
                    continue
                if not spot.is_active:
                    continue
                # B-9 is an isolated 20FT-only spot in yard roadway, cannot be paired into 40FT
                if spot.stack_number == 9 and spot.bay.upper() == "B":
                    continue
                spots_by_row.setdefault((spot.bay.upper(), spot.row_code.upper()), []).append(spot)

            is_live_yard = len(all_spots_list) > 50
            MAX_40FT_PAIR_DISTANCE_METERS = 7.8

            for (bay, row_code), row_spots in spots_by_row.items():
                row_spots.sort(key=lambda s: s.stack_number)
                i = 0
                while i < len(row_spots) - 1:
                    s1 = row_spots[i]
                    s2 = row_spots[i+1]
                    if s2.stack_number == s1.stack_number + 2:
                        is_gap = bay.upper() == "B" and (
                            (s1.stack_number == 13 and s2.stack_number == 15)
                            or (s1.stack_number == 7 and s2.stack_number == 9)
                            or (s1.stack_number == 17 and s2.stack_number == 19)
                            or (s1.stack_number == 25 and s2.stack_number == 27 and is_live_yard)
                        )
                        if is_gap:
                            i += 1
                            continue

                        dlat = (s2.center.lat - s1.center.lat) * 111320.0
                        dlon = (s2.center.lon - s1.center.lon) * 105280.0
                        dist_between = (dlat**2 + dlon**2)**0.5
                        has_coords = bool(s1.center and s2.center and (s1.center.lat != 0.0 or s1.center.lon != 0.0))
                        is_surveyed_live_spot = bool(s1.boundary and len(s1.boundary) >= 4 and s2.boundary and len(s2.boundary) >= 4)
                        if (not is_surveyed_live_spot) or dist_between <= MAX_40FT_PAIR_DISTANCE_METERS:
                            logical_stack = (s1.stack_number + s2.stack_number) // 2
                            key = (bay, row_code, logical_stack)
                            grouped_pairs[key] = (s1, s2)
                            i += 2
                            continue
                    i += 1

            for (bay, row_code, logical_stack), (s1, s2) in grouped_pairs.items():
                if exclude_spot_ids and (s1.id in exclude_spot_ids or s2.id in exclude_spot_ids):
                    continue

                footprint = [s1, s2]
                max_t = min(s1.max_tier, s2.max_tier)

                # 40FT center is midpoint between centers of s1 and s2
                mid_lat = (s1.center.lat + s2.center.lat) / 2.0
                mid_lon = (s1.center.lon + s2.center.lon) / 2.0
                center_40ft = Coordinate(lat=mid_lat, lon=mid_lon)

                # If either physical spot reports active_containers == 0,
                # its ground tier is free UNLESS actively occupied or reserved
                is_s1_reserved_t1 = (s1.id, 1) in reserved_spot_tiers
                is_s2_reserved_t1 = (s2.id, 1) in reserved_spot_tiers
                if s1.active_containers == 0 and (s1.id, 1) not in self.active_placements and not is_s1_reserved_t1:
                    occupied_cells.discard((s1.id, 1))
                if s2.active_containers == 0 and (s2.id, 1) not in self.active_placements and not is_s2_reserved_t1:
                    occupied_cells.discard((s2.id, 1))

                for tier in range(1, max_t + 1):
                    if (s1.active_containers == 0 or s2.active_containers == 0) and tier > 1:
                        # Cannot stack 40FT on upper tiers if either underlying 20FT spot is empty
                        continue

                    loc_name = ParkingStackRules.create_location_name(bay, logical_stack, row_code, tier)
                    # Both halves must be free and unreserved at target tier
                    is_reserved_40ft = (
                        (s1.id, tier) in reserved_spot_tiers
                        or (s2.id, tier) in reserved_spot_tiers
                        or loc_name.upper() in excluded_loc_names
                    )
                    if (
                        is_reserved_40ft
                        or (s1.id, tier) in occupied_cells
                        or (s2.id, tier) in occupied_cells
                        or (s1.id, tier) in self.active_placements
                        or (s2.id, tier) in self.active_placements
                    ):
                        continue

                    # Evaluate Hard Constraints
                    is_eligible, hard_results, failures = HardConstraintEvaluator.evaluate_candidate(
                        container=container,
                        footprint_spots=footprint,
                        target_tier=tier,
                        occupied_cells=occupied_cells,
                        active_placements=self.active_placements,
                        active_reservations=self.reservations,
                        spots_by_nomenclature=self.spots_by_nomenclature,
                    )

                    if not is_eligible:
                        continue

                    # Compute Cost Model
                    score, dist_m = self.cost_calculator.compute_candidate_score(
                        container=container,
                        origin_coord=origin_coord,
                        candidate_center=center_40ft,
                        footprint_spots=footprint,
                        target_tier=tier,
                        active_placements=self.active_placements,
                        all_spots=all_spots_list,
                        outbound_gate_coord=self.outbound_gate,
                        scoring_ctx=scoring_ctx,
                    )

                    loc_name = ParkingStackRules.create_location_name(bay, logical_stack, row_code, tier)
                    odd_loc_name = ParkingStackRules.create_location_name(s1.bay, s1.stack_number, s1.row_code, tier)
                    partner_loc_name = ParkingStackRules.create_location_name(s2.bay, s2.stack_number, s2.row_code, tier)

                    # Vertical stack completion priority (G -> 1 -> 2 -> 3)
                    # Operational rule: Always complete a started stack up to max tier before opening new ground spots
                    under_p1 = self.active_placements.get((s1.id, tier - 1)) if tier > 1 else None
                    under_p2 = self.active_placements.get((s2.id, tier - 1)) if tier > 1 else None
                    under_placements = [p for p in (under_p1, under_p2) if p is not None]
                    has_burial = any(p.etd and container.etd and p.etd < container.etd for p in under_placements)
                    is_supported = (
                        ((s1.id, tier - 1) in occupied_cells and (s2.id, tier - 1) in occupied_cells)
                        or (bool(s1.active_containers and s1.active_containers >= tier - 1) and bool(s2.active_containers and s2.active_containers >= tier - 1))
                    )
                    is_valid_40ft_stack = tier > 1 and is_supported and (len(under_placements) == 2 or not under_placements) and not has_burial

                    if is_valid_40ft_stack:
                        score.total_cost = max(0.05, score.total_cost - 1.5)
                        cand_exp = (
                            f"Priority Vertical Completion: 40FT stacking at {loc_name} (Tier {ParkingStackRules.format_tier_code(tier)}). "
                            "Rule: Complete existing stack up to Tier 3 before opening new ground spots."
                        )
                    elif tier == 1:
                        # Ground slot row and stack progression (local tie-breaker without cross-bay distortion)
                        row_idx = min(abs(ord(row_code.upper()) - ord('A')), abs(ord(row_code.upper()) - ord('F')))
                        score.total_cost += row_idx * 0.05 + (logical_stack - 1) * 0.001
                        cand_exp = (
                            f"40FT ground slot spanning odd stacks {s1.stack_number} & {s2.stack_number} along matching Row {row_code} (Tier G)."
                        )
                    else:
                        cand_exp = f"40FT spanning odd stacks {s1.stack_number} & {s2.stack_number} along matching Row {row_code} (Tier {ParkingStackRules.format_tier_code(tier)})."

                    # Rule evaluation for 40FT footprint
                    rule_bonus, win_rule, rule_exp = RuleEvaluator.evaluate_candidate_for_rules(
                        candidate_location=loc_name,
                        bay=bay,
                        physical_spot_names=[s1.name, s2.name],
                        logical_location=loc_name,
                        odd_location=odd_loc_name,
                        exact_locations=exact_rule_locs,
                        base_slots=base_rule_slots,
                        allocated_blocks=rule_blocks,
                        matched_rules=matched_rules
                    )
                    if rule_bonus > 0:
                        score.total_cost = max(0.01, score.total_cost - rule_bonus)
                        cand_exp = f"{rule_exp} {cand_exp}".strip()

                    candidates.append(
                        RecommendationCandidate(
                            parking_location=loc_name,
                            odd_parking_location=odd_loc_name,
                            paired_odd_location=partner_loc_name,
                            logical_40ft_location=loc_name,
                            tier=tier,
                            tier_code=ParkingStackRules.format_tier_code(tier),
                            logical_stack=logical_stack,
                            bay=bay,
                            row_code=row_code,
                            physical_spot_names=[s1.name, s2.name],
                            physical_spot_ids=[s1.id, s2.id],
                            center_coord=center_40ft,
                            distance_meters=round(dist_m, 1),
                            score=score,
                            ai_score=round(max(0.0, 100.0 - score.total_cost), 2),
                            hard_checks=hard_results,
                            explanation=cand_exp,
                            matched_rule_id=win_rule.id if win_rule else None,
                            matched_rule_name=win_rule.name if win_rule else None,
                            matched_rule_priority=win_rule.priority if win_rule else None,
                            matched_rules=[r.name for r in matched_rules],
                        )
                    )

        if not candidates:
            return []

        # Operational Rule: Within each bay, prioritize completing existing in-progress stacks (Tier 1/2)
        # before opening brand-new ground spots in that same bay.
        bays_with_vertical_completion = {
            c.bay.upper() for c in candidates
            if c.tier > 1 and "Priority Vertical Completion" in c.explanation
        }
        if bays_with_vertical_completion:
            for c in candidates:
                if c.tier == 1 and not c.matched_rule_name and c.bay.upper() in bays_with_vertical_completion:
                    c.score.total_cost += 1.0
                    c.ai_score = round(max(0.0, 100.0 - c.score.total_cost), 2)

        def _candidate_sort_key(c: RecommendationCandidate):
            if c.matched_rule_name and "Priority Rule Match" in c.explanation:
                prio_key = (c.matched_rule_priority or "medium").strip().lower()
                inv_prio = 5 - RuleEvaluator.PRIORITY_WEIGHTS.get(prio_key, 2)
                if "full slot" in c.explanation or len(c.physical_spot_names) <= 1:
                    rule_tier = inv_prio * 10
                else:
                    rule_tier = inv_prio * 10 + 5
            elif c.matched_rule_name and "Rule Block Match" in c.explanation:
                prio_key = (c.matched_rule_priority or "medium").strip().lower()
                inv_prio = 5 - RuleEvaluator.PRIORITY_WEIGHTS.get(prio_key, 2)
                has_exact_allocations = bool(exact_rule_locs or base_rule_slots)
                rule_tier = (150 + inv_prio) if has_exact_allocations else (100 + inv_prio)
            else:
                rule_tier = 200
            return (rule_tier, c.score.total_cost, c.distance_meters)

        # Sort candidates primarily by rule adherence tier, secondary by Total Cost, tertiary by Distance
        candidates.sort(key=_candidate_sort_key)

        # Identify nearest physical candidate and best recommendation before slicing to top_k
        nearest_candidate = min(candidates, key=lambda c: c.distance_meters)
        best_candidate = candidates[0]
        top_candidates = candidates[:top_k]

        # Ensure nearest_candidate is annotated and included if needed cleanly while avoiding stacker
        # distance scans across hundreds of rejected low-ranked slots.
        for idx, c in enumerate(top_candidates, start=1):
            c.rank = idx
            c.ai_score = round(max(0.0, 100.0 - c.score.total_cost), 2)
            spot_coord = c.center_coord or origin_coord
            rs_for_c, dist_for_c = self.find_best_reach_stacker(
                container.size,
                in_gate_coord=origin_coord,
                target_spot_coord=spot_coord
            )
            c.assigned_stacker = rs_for_c
            c.stacker_distance_meters = dist_for_c
            if c.parking_location == nearest_candidate.parking_location:
                c.is_nearest = True
            if c.parking_location == best_candidate.parking_location:
                c.is_recommended = True

            # Formulate explainable AI rationale
            reasons = []
            if c.is_recommended:
                reasons.append(f"Rank #1 BEST: Lowest composite cost ({c.score.total_cost}/100).")
                if c.is_nearest:
                    reasons.append(f"Optimal proximity: nearest to origin ({c.distance_meters}m).")
                else:
                    reasons.append(
                        f"Superior to nearest slot ({nearest_candidate.parking_location} @ {nearest_candidate.distance_meters}m) "
                        f"due to lower rehandle risk (score {c.score.rehandle_cost} vs {nearest_candidate.score.rehandle_cost}) "
                        f"and lower fragmentation (score {c.score.fragmentation_cost} vs {nearest_candidate.score.fragmentation_cost})."
                    )
            elif c.is_nearest:
                reasons.append(
                    f"NEAREST physical distance ({c.distance_meters}m), but composite cost is {c.score.total_cost} "
                    f"(rehandle penalty {c.score.rehandle_cost}, fragmentation {c.score.fragmentation_cost})."
                )
            else:
                reasons.append(
                    f"Feasible alternative @ {c.distance_meters}m (cost {c.score.total_cost}, tier {c.tier})."
                )

            if container.size in (ContainerSize.FT40, ContainerSize.FT45):
                reasons.append(f"Spans physical 20FT twin pair: {', '.join(c.physical_spot_names)} (matching Row {c.row_code} on odd stacks {c.physical_spot_names[0]} & {c.physical_spot_names[1]}).")
                if container.size == ContainerSize.FT45:
                    reasons.append("45FT-capable footprint explicitly verified.")
            else:
                reasons.append(f"Allocated to physical 20FT spot: {c.physical_spot_names[0]}.")

            if c.explanation:
                reasons.insert(1, c.explanation)
            c.explanation = " ".join(reasons)

        return top_candidates

    def reserve_slot(
        self,
        candidate: RecommendationCandidate,
        container_number: str,
        ttl_minutes: int = 15,
        container_size: ContainerSize = ContainerSize.FT20,
        recommendation_id: Optional[str] = None
    ) -> SlotReservation:
        """Atomically reserves a recommended slot with expiration TTL."""
        self.purge_expired_reservations()
        occupied = self.get_occupied_cells_set()

        # CAS (Compare-And-Swap) Check
        for spot_id in candidate.physical_spot_ids:
            if (spot_id, candidate.tier) in occupied:
                raise ValueError(f"Concurrency conflict: Slot {candidate.parking_location} was occupied by another process.")
            for r in self.reservations:
                if r.tier == candidate.tier and spot_id in r.physical_spot_ids:
                    raise ValueError(f"Concurrency conflict: Slot {candidate.parking_location} is already reserved by {r.container_number}.")

        res = SlotReservation(
            recommendation_id=recommendation_id,
            parking_location=candidate.parking_location,
            tier=candidate.tier,
            physical_spot_ids=candidate.physical_spot_ids,
            container_number=container_number.strip().upper(),
            size=container_size,
            expires_at=datetime.now(timezone.utc) + timedelta(minutes=ttl_minutes)
        )
        self.reservations.append(res)
        return res

    def commit_placement(
        self,
        candidate: RecommendationCandidate,
        container: ContainerInfo
    ) -> ContainerPlacement:
        """Commits container placement to authoritative in-memory inventory."""
        self.purge_expired_reservations()
        # Remove any matching reservation
        self.reservations = [
            r for r in self.reservations
            if not (r.parking_location == candidate.parking_location and r.container_number == container.container_number.upper())
        ]

        cells = [
            PlacementCell(
                placement_id="",
                parking_spot_id=spot_id,
                tier=candidate.tier
            )
            for spot_id in candidate.physical_spot_ids
        ]

        placement = ContainerPlacement(
            container_number=container.container_number.upper(),
            size=container.size,
            bay=candidate.bay,
            logical_stack=candidate.logical_stack,
            row_code=candidate.row_code,
            tier=candidate.tier,
            parking_location=candidate.parking_location,
            weight_kg=container.weight_kg,
            cargo_type=container.cargo_type,
            hold_type=container.hold_type,
            etd=container.etd,
            center_point=candidate.center_coord,
            cells=cells
        )

        for c in cells:
            c.placement_id = placement.id
            self.active_placements[(c.parking_spot_id, c.tier)] = placement

        self.placements_by_number[placement.container_number] = placement
        return placement

    def pick_container(self, container_number: str) -> PickResult:
        """
        Validates picking safety for a container.
        Detects blockers on single spot (20FT) or BOTH spots (40FT) and returns
        top-down unstacking sequence with optimal buffer recommendations.
        """
        return CascadePlanner.plan_pick(
            target_container_number=container_number,
            active_placements_by_number=self.placements_by_number,
            active_placements_by_cell=self.active_placements,
            all_spots=self.spots,
            parking_agent=self
        )

    def handle_scenario(
        self,
        scenario: ScenarioType,
        container: ContainerInfo,
        origin_coord: Optional[Coordinate] = None,
        top_k: int = 5,
        target_bay: Optional[str] = None
    ) -> Dict[str, Any]:
        """
        Executes scenario-specific AI Agent decision pipeline.
        Differentiates logic based on operational context:
          - GATE_IN_ARRIVAL: Inbound discharge from truck to yard stack.
          - GATE_OUT_RETRIEVAL: Outbound retrieval with blocker unstacking check.
          - HOUSEKEEPING_DEFRAG: Consolidating 20FTs to recover contiguous 40FT slots.
          - CUSTOMS_EXAMINATION: Restricted transfer to designated inspection bays.
          - REEFER_STORAGE: Cold-chain power plug availability.
          - HAZMAT_STORAGE: IMDG segregation and certified containment.
        """
        origin = origin_coord or self.outbound_gate
        decision_steps: List[str] = []

        if scenario == ScenarioType.GATE_IN_ARRIVAL:
            container.task_purpose = "DROP"
            decision_steps.append("1. [Gate-In Inbound Discharge]: Container arriving on trailer at Gate In.")
            decision_steps.append(f"2. [Container Analysis]: Size={container.size.value}FT, Weight={container.weight_kg}kg, Type={container.cargo_type.value}, ETD={container.etd or 'Standard'}.")
            decision_steps.append("3. [Footprint Discovery]: Filtering surveyed physical 20FT spots and calculating 20FT single vs 40FT twin pairing.")
            decision_steps.append("4. [Hard Constraints H01-H22]: Screening hold status, weight hierarchy, and solid bottom support.")
            decision_steps.append("5. [Cost Optimization]: Balancing distance against future rehandle risk, 40FT fragmentation, and gate departure proximity.")

            recs = self.recommend_parking_slot(container, origin_coord=origin, top_k=top_k, target_bay=target_bay)
            if not recs:
                decision_steps.append("6. [Result]: NO_FEASIBLE_LOCATION meeting safety constraints.")
                return {
                    "scenario": scenario.value,
                    "status": "NO_FEASIBLE_LOCATION",
                    "container_number": container.container_number,
                    "decision_flow": decision_steps,
                    "recommendations": []
                }

            best = recs[0]
            nearest = min(recs, key=lambda r: r.distance_meters)
            decision_steps.append(f"6. [Best Location]: Selected {best.parking_location} (Cost {best.score.total_cost}/100, Dist {best.distance_meters}m).")
            if best.parking_location != nearest.parking_location:
                decision_steps.append(f"7. [Trade-Off Explanation]: Nearest slot {nearest.parking_location} ({nearest.distance_meters}m) was deprioritized due to fragmentation/rehandle penalties.")

            return {
                "scenario": scenario.value,
                "status": "SUCCESS",
                "container_number": container.container_number,
                "size": container.size.value,
                "recommended_slot": best,
                "nearest_slot": nearest,
                "recommendations": recs,
                "decision_flow": decision_steps
            }

        elif scenario == ScenarioType.GATE_OUT_RETRIEVAL:
            decision_steps.append("1. [Gate-Out Delivery Retrieval]: Outbound truck present for pickup.")
            decision_steps.append(f"2. [Inventory Lookup]: Locating container {container.container_number} in yard.")
            
            try:
                pick_res = self.pick_container(container.container_number)
            except ValueError as e:
                decision_steps.append(f"3. [Error]: {e}")
                return {
                    "scenario": scenario.value,
                    "status": "NOT_FOUND",
                    "container_number": container.container_number,
                    "decision_flow": decision_steps
                }

            if pick_res.is_blocked:
                decision_steps.append(f"3. [Blocker Detection]: Container is BURIED at tier {pick_res.tier} under {pick_res.cascade_moves_required} blocker(s).")
                decision_steps.append("4. [Cascade Unstacking]: Generated top-down unstacking sequence before target can be lifted.")
                # Recommend buffer slots for each blocker
                buffer_recommendations = []
                for b in pick_res.blocking_containers:
                    b_info = ContainerInfo(container_number=b.container_number, size=b.size, weight_kg=b.weight_kg)
                    b_recs = self.recommend_parking_slot(b_info, origin_coord=origin, top_k=1, target_bay=b.bay)
                    if b_recs:
                        buffer_recommendations.append({
                            "blocker_container": b.container_number,
                            "current_location": b.parking_location,
                            "buffer_destination": b_recs[0].parking_location,
                            "reason": "Temporary same-block shuffle to unblock target"
                        })
                return {
                    "scenario": scenario.value,
                    "status": "BLOCKED_REQUIRES_UNSTACKING",
                    "container_number": container.container_number,
                    "pick_result": pick_res,
                    "buffer_allocations": buffer_recommendations,
                    "decision_flow": decision_steps
                }
            else:
                decision_steps.append(f"3. [Direct Clearance]: Container at tier {pick_res.tier} has zero blockers. Ready for immediate direct lift to delivery truck.")
                return {
                    "scenario": scenario.value,
                    "status": "CLEAR_FOR_PICK",
                    "container_number": container.container_number,
                    "pick_result": pick_res,
                    "decision_flow": decision_steps
                }

        elif scenario == ScenarioType.HOUSEKEEPING_DEFRAG:
            decision_steps.append("1. [Housekeeping & Defragmentation]: Scanning yard for split 40FT pairs.")
            defrag_candidates = []
            all_spots_list = list(self.spots.values())
            # Find 20FT containers sitting in a 40FT pair where the twin half is empty
            for p in self.placements_by_number.values():
                if p.size == ContainerSize.FT20 and p.tier == 1:
                    spot_id = p.cells[0].parking_spot_id if p.cells else None
                    spot = self.spots.get(spot_id) if spot_id else None
                    if spot:
                        logical_40ft = ParkingStackRules.get_40ft_logical_stack(spot.stack_number)
                        p1, p2 = ParkingStackRules.get_40ft_physical_stacks(logical_40ft)
                        twin_stack = p2 if spot.stack_number == p1 else p1
                        twin_spot = self.spots_by_nomenclature.get((spot.bay.upper(), spot.row_code.upper(), twin_stack))
                        if twin_spot and (twin_spot.id, 1) not in self.active_placements:
                            # This 20FT container is splitting a 40FT pair!
                            defrag_candidates.append({
                                "container_number": p.container_number,
                                "current_slot": p.parking_location,
                                "blocking_40ft_logical_stack": f"{spot.bay}-{logical_40ft}-{spot.row_code}",
                                "reason": "Moving this 20FT container restores a pristine 40FT twin-slot on ground tier."
                            })

            decision_steps.append(f"2. [Defrag Scan]: Found {len(defrag_candidates)} fragmented 20FT container(s) splitting 40FT capacity.")
            return {
                "scenario": scenario.value,
                "status": "SUCCESS",
                "fragmented_containers_found": len(defrag_candidates),
                "defrag_proposals": defrag_candidates,
                "decision_flow": decision_steps
            }

        elif scenario == ScenarioType.CUSTOMS_EXAMINATION:
            decision_steps.append("1. [Customs / Regulatory Examination]: Routing container to designated inspection area.")
            decision_steps.append("2. [Zone Constraint]: Constraining search strictly to inspection bays (e.g. Bay 'EX' or 'C').")
            container_copy = container.model_copy()
            container_copy.task_purpose = "CUSTOMS_EXAM"
            recs = self.recommend_parking_slot(container_copy, origin_coord=origin, top_k=top_k, target_bay="C")
            return {
                "scenario": scenario.value,
                "status": "SUCCESS" if recs else "NO_EXAMINATION_SLOT",
                "container_number": container.container_number,
                "recommendations": recs,
                "decision_flow": decision_steps
            }

        else:
            # Fallback to standard recommendation with purpose-specific policy.
            if scenario == ScenarioType.HOUSEKEEPING_DEFRAG:
                container.task_purpose = "HOUSEKEEPING"
            elif scenario == ScenarioType.REEFER_STORAGE:
                container.task_purpose = "REEFER_STORAGE"
            elif scenario == ScenarioType.HAZMAT_STORAGE:
                container.task_purpose = "HAZMAT_STORAGE"
            recs = self.recommend_parking_slot(container, origin_coord=origin, top_k=top_k, target_bay=target_bay)
            return {
                "scenario": scenario.value,
                "status": "SUCCESS" if recs else "NO_FEASIBLE_LOCATION",
                "container_number": container.container_number,
                "recommendations": recs,
                "decision_flow": decision_steps
            }
