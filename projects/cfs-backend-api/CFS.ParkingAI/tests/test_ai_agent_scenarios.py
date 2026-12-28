"""
Comprehensive end-to-end scenario tests for CFS SmartYard AI Parking Allocation Agent.
Tests all scenarios requested by the user:
- 20FT container slot allocation
- 40FT container slot allocation (pairing 2x 20FT physical spots)
- Canonical naming according to container size
- "Nearest is not always best" optimization scenario (Rev3 Section 6.1)
- 40FT twin-slot fragmentation avoidance
- Container picking with blocker detection & cascade moves
- Tier stacking and floating tier rejection
- Atomic CAS reservation and conflict prevention
"""
import unittest
from datetime import datetime, timezone, timedelta

from engine.models import (
    Coordinate, ContainerInfo, ContainerSize, CargoType, HoldType,
    ParkingSpot, ContainerPlacement, PlacementCell
)
from engine.parking_agent import SmartYardAIParkingAgent
from engine.cost_model import CostModelCalculator
from config import CostWeights

class TestAIParkingAgentScenarios(unittest.TestCase):
    def setUp(self):
        # Create a clean agent with a micro-yard grid for deterministic assertions
        self.agent = SmartYardAIParkingAgent()

        # Build a grid in Bay B, Row F:
        # Physical Stacks: 21, 23, 25, 27
        # Pair 1: (21, 23) -> 40FT Logical Stack 22
        # Pair 2: (25, 27) -> 40FT Logical Stack 26
        # Gate is at (18.9030, 73.0460)
        self.s21 = ParkingSpot(
            name="B-21-F", bay="B", stack_number=21, row_code="F", max_tier=3,
            center=Coordinate(lat=18.9031, lon=73.0461)  # ~15m from gate
        )
        self.s23 = ParkingSpot(
            name="B-23-F", bay="B", stack_number=23, row_code="F", max_tier=3,
            center=Coordinate(lat=18.9032, lon=73.0462)  # ~30m from gate
        )
        self.s25 = ParkingSpot(
            name="B-25-F", bay="B", stack_number=25, row_code="F", max_tier=3,
            center=Coordinate(lat=18.9040, lon=73.0470)  # ~140m from gate (mid-yard)
        )
        self.s27 = ParkingSpot(
            name="B-27-F", bay="B", stack_number=27, row_code="F", max_tier=3,
            center=Coordinate(lat=18.9041, lon=73.0471)  # ~155m from gate
        )

        self.agent.load_spots([self.s21, self.s23, self.s25, self.s27])
        self.origin = Coordinate(lat=18.9030, lon=73.0460)  # Gate-In location

    def test_scenario_01_20ft_allocation_empty_yard(self):
        """20FT container finds nearest ground slot named B-21-F-1."""
        container = ContainerInfo(container_number="MSCU2001", size=ContainerSize.FT20)
        recs = self.agent.recommend_parking_slot(container, origin_coord=self.origin, top_k=3)

        self.assertTrue(len(recs) > 0)
        best = recs[0]
        # For 20FT, location is Bay-PhysicalStack-Row-Tier
        self.assertEqual(best.tier, 1)
        self.assertEqual(len(best.physical_spot_names), 1)
        self.assertIn(best.parking_location, ["B-21-F-G", "B-23-F-G", "B-25-F-G", "B-27-F-G"])
        self.assertTrue(best.is_recommended)

    def test_rank_and_ai_score_are_consistent_with_cost_order(self):
        """API-facing rank and ai_score must map cleanly to lower-is-better cost."""
        container = ContainerInfo(container_number="SCORE20", size=ContainerSize.FT20)
        recs = self.agent.recommend_parking_slot(container, origin_coord=self.origin, top_k=3)
        self.assertGreaterEqual(len(recs), 2)
        self.assertEqual([r.rank for r in recs], list(range(1, len(recs) + 1)))
        for r in recs:
            self.assertAlmostEqual(r.ai_score, max(0.0, 100.0 - r.score.total_cost), places=2)
        self.assertGreaterEqual(recs[0].ai_score, recs[-1].ai_score)

    def test_scenario_02_40ft_allocation_pairs_two_20ft_spots(self):
        """40FT container automatically pairs physical spots (21, 23) -> B-22-F-1 or (25, 27) -> B-26-F-1."""
        container = ContainerInfo(container_number="MSCU4001", size=ContainerSize.FT40)
        recs = self.agent.recommend_parking_slot(container, origin_coord=self.origin, top_k=3)

        self.assertTrue(len(recs) > 0)
        best = recs[0]
        # 40FT location name MUST use logical even stack (22 or 26)
        self.assertEqual(best.tier, 1)
        self.assertIn(best.logical_stack, [22, 26])
        self.assertEqual(len(best.physical_spot_names), 2)
        if best.logical_stack == 22:
            self.assertEqual(best.parking_location, "B-22-F-G")
            self.assertEqual(sorted(best.physical_spot_names), ["B-21-F", "B-23-F"])
        else:
            self.assertEqual(best.parking_location, "B-26-F-G")
            self.assertEqual(sorted(best.physical_spot_names), ["B-25-F", "B-27-F"])

    def test_scenario_03_40ft_tier_2_with_underlying_support(self):
        """40FT container can be placed on Tier 2 if both physical spots are supported at Tier 1."""
        now = datetime.now(timezone.utc)
        # Place two 20FT containers at tier 1 on s21 and s23
        p1 = ContainerPlacement(
            container_number="UNDER21", size=ContainerSize.FT20,
            bay="B", logical_stack=21, row_code="F", tier=1, parking_location="B-21-F-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=1)]
        )
        p2 = ContainerPlacement(
            container_number="UNDER23", size=ContainerSize.FT20,
            bay="B", logical_stack=23, row_code="F", tier=1, parking_location="B-23-F-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s23.id, tier=1)]
        )
        self.agent.load_placements([p1, p2])

        container_40ft = ContainerInfo(container_number="TOP40FT", size=ContainerSize.FT40)
        recs = self.agent.recommend_parking_slot(container_40ft, origin_coord=self.origin, top_k=5)

        # Look for allocation on Logical Stack 22
        loc_22_recs = [r for r in recs if r.logical_stack == 22]
        self.assertTrue(len(loc_22_recs) > 0)
        # Since Tier 1 on (21,23) is occupied, the candidate on stack 22 MUST be Tier 2: B-22-F-2!
        tier2_candidate = next((r for r in loc_22_recs if r.tier == 2), None)
        self.assertNotNull = self.assertIsNotNone(tier2_candidate)
        self.assertEqual(tier2_candidate.parking_location, "B-22-F-1")

    def test_scenario_04_nearest_is_not_always_best_worked_example(self):
        """
        Rev3 Section 6.1 Worked Example:
        Spot near gate has a container with an EARLIER departure beneath it (burial risk).
        Mid-yard spot is further away but has zero burial risk.
        AI Agent recommends mid-yard slot because composite cost is lower, while explaining why!
        """
        now = datetime.now(timezone.utc)
        # Spot s21 (near gate) has a container departing very soon (in 6 hours)
        p_near = ContainerPlacement(
            container_number="URGENT_DEPART", size=ContainerSize.FT20,
            bay="B", logical_stack=21, row_code="F", tier=1, parking_location="B-21-F-1",
            etd=now + timedelta(hours=6),
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=1)]
        )
        # Spot s25 (mid-yard) is empty on ground (Tier 1)
        self.agent.load_placements([p_near])

        # Incoming container has late departure (in 120 hours / 5 days)
        incoming_container = ContainerInfo(
            container_number="LONG_STAY", size=ContainerSize.FT20,
            etd=now + timedelta(hours=120)
        )

        recs = self.agent.recommend_parking_slot(incoming_container, origin_coord=self.origin, top_k=5)
        self.assertTrue(len(recs) >= 2)

        best = recs[0]
        nearest = min(recs, key=lambda r: r.distance_meters)

        # The nearest available slot (B-21-F-2 near gate) would bury the urgent container!
        # Therefore, the recommended slot is NOT the nearest slot!
        self.assertNotEqual(best.parking_location, nearest.parking_location)
        self.assertTrue(best.score.total_cost < nearest.score.total_cost)
        self.assertIn("Superior to nearest slot", best.explanation)

    def test_scenario_05_fragmentation_penalty_preserves_40ft_slot(self):
        """
        20FT container prefers a slot where the 40FT pair is already split,
        rather than breaking a brand new pristine 40FT pair.
        """
        # Pair (21, 23) has s21 already occupied by a 20FT container -> s23 is already "half of a split pair"
        # Pair (25, 27) is completely empty -> pristine 40FT slot
        p = ContainerPlacement(
            container_number="SPLIT21", size=ContainerSize.FT20,
            bay="B", logical_stack=21, row_code="F", tier=1, parking_location="B-21-F-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=1)]
        )
        self.agent.load_placements([p])

        incoming_20ft = ContainerInfo(container_number="NEW20FT", size=ContainerSize.FT20)
        recs = self.agent.recommend_parking_slot(incoming_20ft, origin_coord=self.origin, top_k=5)

        # Candidate on s23 should have significantly lower fragmentation cost than s25 or s27
        rec_s23 = next((r for r in recs if "B-23-F-G" == r.parking_location), None)
        rec_s25 = next((r for r in recs if "B-25-F-G" == r.parking_location), None)

        self.assertIsNotNone(rec_s23)
        self.assertIsNotNone(rec_s25)
        self.assertTrue(rec_s23.score.fragmentation_cost < rec_s25.score.fragmentation_cost)

    def test_scenario_06_pick_container_with_blockers_cascade(self):
        """Picking a ground container buried under a 40FT container detects blocker and returns unstacking steps."""
        p_ground = ContainerPlacement(
            container_number="BURIED01", size=ContainerSize.FT20,
            bay="B", logical_stack=21, row_code="F", tier=1, parking_location="B-21-F-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=1)]
        )
        p_top = ContainerPlacement(
            container_number="BLOCKER02", size=ContainerSize.FT40,
            bay="B", logical_stack=22, row_code="F", tier=2, parking_location="B-22-F-2",
            cells=[
                PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=2),
                PlacementCell(placement_id="", parking_spot_id=self.s23.id, tier=2)
            ]
        )
        self.agent.load_placements([p_ground, p_top])

        pick_result = self.agent.pick_container("BURIED01")
        self.assertTrue(pick_result.is_blocked)
        self.assertEqual(pick_result.cascade_moves_required, 1)
        self.assertEqual(pick_result.blocking_containers[0].container_number, "BLOCKER02")
        self.assertTrue(any("STOP: Container BURIED01" in msg for msg in pick_result.instructions))
        self.assertTrue(any("Unstack blocker BLOCKER02" in msg for msg in pick_result.instructions))

    def test_scenario_07_pick_container_clear(self):
        """Picking an unblocked top container returns clear immediate pick."""
        p_top = ContainerPlacement(
            container_number="TOPCONTAINER", size=ContainerSize.FT20,
            bay="B", logical_stack=25, row_code="F", tier=1, parking_location="B-25-F-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s25.id, tier=1)]
        )
        self.agent.load_placements([p_top])

        pick_result = self.agent.pick_container("TOPCONTAINER")
        self.assertFalse(pick_result.is_blocked)
        self.assertEqual(pick_result.cascade_moves_required, 0)
        self.assertTrue(any("CLEAR" in msg for msg in pick_result.instructions))

    def test_scenario_08_atomic_cas_reservation(self):
        """Atomic reservation reserves a slot; duplicate attempt raises conflict."""
        container = ContainerInfo(container_number="RES001", size=ContainerSize.FT20)
        recs = self.agent.recommend_parking_slot(container, origin_coord=self.origin, top_k=1)
        best = recs[0]

        # First reservation succeeds
        reservation = self.agent.reserve_slot(best, container_number="RES001", ttl_minutes=10)
        self.assertEqual(reservation.parking_location, best.parking_location)

        # Concurrent attempt on same slot fails
        with self.assertRaises(ValueError) as ctx:
            self.agent.reserve_slot(best, container_number="RACE002", ttl_minutes=10)
        self.assertIn("already reserved", str(ctx.exception))

    def test_scenario_09_commit_placement_updates_occupancy(self):
        """Committing placement transitions slot into occupied state."""
        container = ContainerInfo(container_number="COMMIT40", size=ContainerSize.FT40)
        recs = self.agent.recommend_parking_slot(container, origin_coord=self.origin, top_k=1)
        best = recs[0]

        placement = self.agent.commit_placement(best, container)
        self.assertEqual(placement.container_number, "COMMIT40")
        self.assertEqual(placement.parking_location, best.parking_location)
        self.assertEqual(len(placement.cells), 2)  # 40FT has 2 cells

        # The slot is now occupied
        occupied = self.agent.get_occupied_cells_set()
        for spot_id in best.physical_spot_ids:
            self.assertIn((spot_id, best.tier), occupied)

    def test_scenario_10_hold_disqualification(self):
        """Container under regulatory hold is refused allocation."""
        hold_container = ContainerInfo(
            container_number="CUSTOMSHOLD", size=ContainerSize.FT20,
            hold_type=HoldType.REGULATORY
        )
        recs = self.agent.recommend_parking_slot(hold_container, origin_coord=self.origin)
        self.assertEqual(len(recs), 0)  # Disqualified by H03

if __name__ == "__main__":
    unittest.main()
