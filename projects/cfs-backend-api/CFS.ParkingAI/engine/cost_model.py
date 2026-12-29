"""
Multi-factor Cost Model for SmartYard Parking Allocation.
Calculates normalized costs [0,1] across:
1. Travel Distance / Time
2. Expected Rehandles (burial risk based on ETD)
3. Departure Outbound Access
4. Block Congestion Density
5. 40FT Twin-Slot Fragmentation
6. Equipment Lifting & Travel Energy
"""
import math
from dataclasses import dataclass
from typing import List, Dict, Tuple, Optional
from datetime import datetime, timezone
from .models import (
    Coordinate, ContainerInfo, ContainerSize, ParkingSpot,
    ContainerPlacement, CandidateScoreBreakdown
)
from .stack_rules import ParkingStackRules
try:
    from config import CostWeights
except ImportError:
    from ..config import CostWeights

@dataclass(frozen=True)
class YardScoringContext:
    bay_capacity: Dict[str, int]
    bay_occupied: Dict[str, int]
    row_spots: Dict[Tuple[str, str], List[ParkingSpot]]
    spots_by_bay_row_stack: Dict[Tuple[str, str, int], ParkingSpot]


class CostModelCalculator:
    def __init__(self, weights: Optional[CostWeights] = None):
        self.weights = weights or CostWeights()

    @staticmethod
    def build_scoring_context(
        all_spots: List[ParkingSpot],
        active_placements: Dict[Tuple[str, int], ContainerPlacement],
    ) -> YardScoringContext:
        spot_bay_by_id: Dict[str, str] = {}
        bay_capacity: Dict[str, int] = {}
        row_spots: Dict[Tuple[str, str], List[ParkingSpot]] = {}
        spots_by_bay_row_stack: Dict[Tuple[str, str, int], ParkingSpot] = {}

        for spot in all_spots:
            spot_bay_by_id[spot.id] = spot.bay
            bay_capacity[spot.bay] = bay_capacity.get(spot.bay, 0) + (spot.max_tier or 0)
            row_spots.setdefault((spot.bay, spot.row_code), []).append(spot)
            spots_by_bay_row_stack[(spot.bay, spot.row_code, spot.stack_number)] = spot

        bay_occupied: Dict[str, int] = {}
        for spot_id, _ in active_placements.keys():
            bay = spot_bay_by_id.get(spot_id)
            if bay is not None:
                bay_occupied[bay] = bay_occupied.get(bay, 0) + 1

        return YardScoringContext(
            bay_capacity=bay_capacity,
            bay_occupied=bay_occupied,
            row_spots=row_spots,
            spots_by_bay_row_stack=spots_by_bay_row_stack,
        )

    @staticmethod
    def haversine_distance(c1: Coordinate, c2: Coordinate) -> float:
        """Computes geodesic distance in meters between two coordinates."""
        R = 6371000.0  # Earth radius in meters
        phi1 = math.radians(c1.lat)
        phi2 = math.radians(c2.lat)
        delta_phi = math.radians(c2.lat - c1.lat)
        delta_lambda = math.radians(c2.lon - c1.lon)

        a = math.sin(delta_phi / 2.0) ** 2 + \
            math.cos(phi1) * math.cos(phi2) * math.sin(delta_lambda / 2.0) ** 2
        c = 2.0 * math.atan2(math.sqrt(a), math.sqrt(1.0 - a))
        return R * c

    def compute_candidate_score(
        self,
        container: ContainerInfo,
        origin_coord: Coordinate,
        candidate_center: Coordinate,
        footprint_spots: List[ParkingSpot],
        target_tier: int,
        active_placements: Dict[Tuple[str, int], ContainerPlacement],
        all_spots: List[ParkingSpot],
        outbound_gate_coord: Optional[Coordinate] = None,
        max_yard_distance_m: float = 600.0,
        scoring_ctx: Optional[YardScoringContext] = None,
    ) -> Tuple[CandidateScoreBreakdown, float]:
        """
        Calculates normalized cost components and total weighted cost (0-100).
        Lower cost is superior.
        """
        # 1. Travel Distance Cost
        dist_m = self.haversine_distance(origin_coord, candidate_center)
        norm_travel = min(1.0, max(0.0, dist_m / max_yard_distance_m))

        # 2. Expected Rehandles & Vertical Compatibility Cost
        # In CFS yard operations, vertical stack completion (building G -> 1 -> 2 -> 3)
        # maximizes yard capacity and prevents wasteful ground sprawl.
        norm_rehandles = 0.02
        if target_tier > 1:
            under_placements = [
                active_placements.get((spot.id, target_tier - 1))
                for spot in footprint_spots
            ]
            under_placements = [p for p in under_placements if p is not None]

            # Primary Rule: 20ft over 20ft, 40ft over 40ft
            # If 40ft container is placed over two 20ft containers (allowed exception),
            # apply a small mix penalty (0.20) to prefer uniform stacks (40ft over 40ft) when available.
            for up in under_placements:
                if container.size == ContainerSize.FT40 and up.size == ContainerSize.FT20:
                    norm_rehandles = min(1.0, norm_rehandles + 0.15)
                elif container.size == ContainerSize.FT20 and up.size in (ContainerSize.FT40, ContainerSize.FT45):
                    norm_rehandles = min(1.0, norm_rehandles + 0.35)
                elif container.size == up.size:
                    # Ideal match: 20ft over 20ft, or 40ft over 40ft
                    norm_rehandles = 0.01

            # Check departure alignment if ETDs are available
            for under_placement in under_placements:
                if under_placement.etd and container.etd:
                    if under_placement.etd < container.etd:
                        # Serious burial hazard: lower container departs before this container!
                        norm_rehandles = min(1.0, norm_rehandles + 0.65)
                    else:
                        # Good stacking order: top container departs first
                        norm_rehandles = 0.01

        # 3. Departure Access Cost
        # For containers departing within 24 hours, proximity to outbound gate is important
        norm_departure = 0.30
        if outbound_gate_coord:
            gate_dist = self.haversine_distance(candidate_center, outbound_gate_coord)
            norm_departure = min(1.0, gate_dist / max_yard_distance_m)
            # If container departs soon, make departure proximity weight more significant
            if container.etd:
                now = datetime.now(timezone.utc)
                hours_to_etd = (container.etd - now).total_seconds() / 3600.0
                if hours_to_etd < 24:
                    norm_departure = min(1.0, norm_departure * 1.3)

        if scoring_ctx is None:
            scoring_ctx = self.build_scoring_context(all_spots, active_placements)

        # 4. Congestion Exposure
        # Calculate current density in this candidate's bay using O(1) precomputed bay counts
        bay = footprint_spots[0].bay
        total_bay_capacity = scoring_ctx.bay_capacity.get(bay, 0) or 1
        bay_occupied = scoring_ctx.bay_occupied.get(bay, 0)
        norm_congestion = min(1.0, bay_occupied / total_bay_capacity)

        # 5. Fragmentation Cost
        # Placing a 20FT container into a pristine 40FT pair fragments contiguous capacity!
        norm_fragmentation = 0.05
        if container.size == ContainerSize.FT20:
            spot = footprint_spots[0]
            twin_spot = None
            try:
                # 1. First search physical twin in the same bay and row (stack +- 2 within 7.8m)
                row_spots = scoring_ctx.row_spots.get((spot.bay, spot.row_code), ())
                for s_cand in row_spots:
                    if s_cand.stack_number in (spot.stack_number - 2, spot.stack_number + 2):
                        # Verify no known roadway gap in Bay B
                        is_gap = spot.bay.upper() == "B" and (
                            (min(spot.stack_number, s_cand.stack_number) == 7 and max(spot.stack_number, s_cand.stack_number) == 9) or
                            (min(spot.stack_number, s_cand.stack_number) == 13 and max(spot.stack_number, s_cand.stack_number) == 15) or
                            (min(spot.stack_number, s_cand.stack_number) == 17 and max(spot.stack_number, s_cand.stack_number) == 19)
                        )
                        if is_gap:
                            continue
                        dlat = (s_cand.center.lat - spot.center.lat) * 111320.0
                        dlon = (s_cand.center.lon - spot.center.lon) * 105280.0
                        dist_between = (dlat**2 + dlon**2)**0.5
                        if dist_between <= 7.8:
                            twin_spot = s_cand
                            break

                # 2. Fallback to logical stack rules if physical coordinates not yet populated
                if not twin_spot:
                    logical_40ft = ParkingStackRules.get_40ft_logical_stack(spot.stack_number, bay=spot.bay)
                    p1, p2 = ParkingStackRules.get_40ft_physical_stacks(logical_40ft)
                    twin_stack = p2 if spot.stack_number == p1 else p1
                    twin_spot = scoring_ctx.spots_by_bay_row_stack.get((spot.bay, spot.row_code, twin_stack))

                if twin_spot:
                    twin_occupied = ((twin_spot.active_containers or 0) > 0) or any(
                        (twin_spot.id, t) in active_placements for t in range(1, twin_spot.max_tier + 1)
                    )
                    this_occupied = ((spot.active_containers or 0) > 0) or any(
                        (spot.id, t) in active_placements for t in range(1, spot.max_tier + 1)
                    )
                    if twin_occupied and not this_occupied:
                        # Twin is already occupied by a 20FT container, so using this slot completes/heals the 40FT pair!
                        norm_fragmentation = 0.05
                    elif not twin_occupied and not this_occupied:
                        # Both are empty: mild preference (0.35) to keep intact, but never overrides physical proximity to gate!
                        norm_fragmentation = 0.35
                    else:
                        norm_fragmentation = 0.10
                else:
                    # Isolated 20FT spot (cannot accommodate a 40FT pair anyway)
                    norm_fragmentation = 0.05
            except Exception:
                norm_fragmentation = 0.15
        elif container.size in (ContainerSize.FT40, ContainerSize.FT45):
            # 40FT container efficiently uses both slots
            norm_fragmentation = 0.05

        # 6. Equipment Energy Cost
        # Lifts to higher tiers and distance consume fuel/hydraulics
        norm_energy = min(1.0, (norm_travel * 0.7) + 0.05)

        # Weighted Total Cost (0 to 100)
        total_cost = 100.0 * (
            self.weights.travel * norm_travel +
            self.weights.rehandles * norm_rehandles +
            self.weights.departure * norm_departure +
            self.weights.congestion * norm_congestion +
            self.weights.fragmentation * norm_fragmentation +
            self.weights.energy * norm_energy
        )

        breakdown = CandidateScoreBreakdown(
            travel_cost=round(norm_travel, 3),
            rehandle_cost=round(norm_rehandles, 3),
            departure_cost=round(norm_departure, 3),
            congestion_cost=round(norm_congestion, 3),
            fragmentation_cost=round(norm_fragmentation, 3),
            energy_cost=round(norm_energy, 3),
            total_cost=round(total_cost, 2)
        )

        return (breakdown, dist_m)
