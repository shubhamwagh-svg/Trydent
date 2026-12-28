"""
Unit & Integration Tests for User Handwritten Blueprint & Operational Conditions:
- Bay B: Dedicated 20FT (Stacks 1, 3, 5, 7, Rows A, B, C)
- Bay A: Dedicated 40FT (Stacks 2, 6, 10, Rows A, B, C)
- Bay C: Mixed Hybrid (Stack 1 20ft, Stack 4 40ft, Stack 8 40ft, Row A)
- Stacking Tiers 0, 1, 2, 3 limit
- Reach Stacker selection (free status, spreader size compatibility, proximity to In-Gate)
- Condition 1: Inbound Gate-to-Yard allocation
- Condition 2: Outbound Yard-to-Trailer retrieval with blocker cascading unstacking
"""
import unittest
from datetime import datetime, timezone, timedelta

from engine.models import (
    Coordinate, ContainerInfo, ContainerSize, CargoType, HoldType,
    ParkingSpot, ContainerPlacement, PlacementCell, ReachStacker, EquipmentStatus
)
from engine.parking_agent import SmartYardAIParkingAgent

class TestUserSketchScenarios(unittest.TestCase):
    def setUp(self):
        self.agent = SmartYardAIParkingAgent()

        # In-Gate coordinates at southwest corner
        self.in_gate = Coordinate(lat=18.90300, lon=73.04600)

        # 1. Bay B (Dedicated 20FT Bay: Stacks 1, 3, 5, 7; Rows A, B, C)
        # Closer to In-Gate
        self.spots_bay_b = []
        for stack in [1, 3, 5, 7]:
            for row in ["A", "B", "C"]:
                s = ParkingSpot(
                    name=f"B-{stack}-{row}",
                    bay="B",
                    stack_number=stack,
                    row_code=row,
                    max_tier=3,  # Max Tier 3 as per user rule (0, 1, 2, 3)
                    center=Coordinate(lat=18.90310 + (stack * 0.0001), lon=73.04620 + (ord(row) - 65) * 0.0001)
                )
                self.spots_bay_b.append(s)

        # 2. Bay A (Dedicated 40FT Bay: Stacks 2, 6, 10; Rows A, B, C)
        # Each 40FT stack spans two 20ft units:
        # Stack 2 spans 1 & 3; Stack 6 spans 5 & 7; Stack 10 spans 9 & 11
        self.spots_bay_a = []
        for pair_stacks in [(1, 3), (5, 7), (9, 11)]:
            for p_stack in pair_stacks:
                for row in ["A", "B", "C"]:
                    s = ParkingSpot(
                        name=f"A-{p_stack}-{row}",
                        bay="A",
                        stack_number=p_stack,
                        row_code=row,
                        max_tier=3,
                        center=Coordinate(lat=18.90350 + (p_stack * 0.0001), lon=73.04700 + (ord(row) - 65) * 0.0001)
                    )
                    self.spots_bay_a.append(s)

        # 3. Bay C (Mixed Hybrid: Stack 1 20ft, Stack 4 40ft, Stack 8 40ft; Row A)
        # 40ft stack 4 spans (3, 5), stack 8 spans (7, 9)
        self.spots_bay_c = []
        for stack in [1, 3, 5, 7, 9]:
            s = ParkingSpot(
                name=f"C-{stack}-A",
                bay="C",
                stack_number=stack,
                row_code="A",
                max_tier=3,
                center=Coordinate(lat=18.90400 + (stack * 0.0001), lon=73.04800)
            )
            self.spots_bay_c.append(s)

        # Load all surveyed ground spots
        all_spots = self.spots_bay_b + self.spots_bay_a + self.spots_bay_c
        self.agent.load_spots(all_spots)

        # 4. Fleet of Reach Stackers
        self.rs1 = ReachStacker(
            equipment_id="RS-01",
            name="Reach Stacker #1 (Bay B)",
            status=EquipmentStatus.FREE,
            spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
            current_spreader_mode=ContainerSize.FT20,
            current_coordinate=Coordinate(lat=18.90315, lon=73.04625),
            assigned_bay="B"
        )
        self.rs2 = ReachStacker(
            equipment_id="RS-02",
            name="Reach Stacker #2 (Gate Area)",
            status=EquipmentStatus.FREE,
            spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
            current_spreader_mode=ContainerSize.FT40,
            current_coordinate=Coordinate(lat=18.90305, lon=73.04605),  # 7m from In-Gate
            assigned_bay="GATE"
        )
        self.rs3 = ReachStacker(
            equipment_id="RS-03",
            name="Reach Stacker #3 (Bay A - Busy)",
            status=EquipmentStatus.BUSY,  # Currently occupied
            spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
            current_spreader_mode=ContainerSize.FT40,
            current_coordinate=Coordinate(lat=18.90360, lon=73.04710),
            assigned_bay="A"
        )
        self.agent.load_reach_stackers([self.rs1, self.rs2, self.rs3])

    def test_reach_stacker_selection_nearest_free_for_container_size(self):
        """AI must select the free Reach Stacker nearest to In-Gate capable of container size."""
        # 40FT container at In-Gate: RS-02 is free, nearest (7m), and spreader mode is 40FT
        best_rs, dist = self.agent.find_best_reach_stacker(ContainerSize.FT40, self.in_gate)
        self.assertIsNotNone(best_rs)
        self.assertEqual(best_rs.equipment_id, "RS-02")
        self.assertLess(dist, 15.0)

        # If RS-02 becomes BUSY, AI must seamlessly fall back to RS-01
        self.rs2.status = EquipmentStatus.BUSY
        fallback_rs, f_dist = self.agent.find_best_reach_stacker(ContainerSize.FT40, self.in_gate)
        self.assertIsNotNone(fallback_rs)
        self.assertEqual(fallback_rs.equipment_id, "RS-01")

    def test_condition_1_inbound_40ft_allocation_to_bay_a(self):
        """Inbound 40FT container: assigned nearest free stacker and allocated to Bay A."""
        c40 = ContainerInfo(container_number="MSCU4001", size=ContainerSize.FT40, weight_kg=22000.0)
        recs = self.agent.recommend_parking_slot(c40, origin_coord=self.in_gate, top_k=3, target_bay="A")

        self.assertTrue(len(recs) > 0)
        best = recs[0]
        # In Bay A, 40ft stacks must be 2, 6, or 10
        self.assertEqual(best.bay, "A")
        self.assertIn(best.logical_stack, [2, 6, 10])
        self.assertEqual(best.tier, 1)  # Tier 1 ground level
        self.assertIn(best.parking_location, ["A-2-A-G", "A-2-B-G", "A-2-C-G", "A-6-A-G", "A-10-A-G"])
        self.assertEqual(len(best.physical_spot_names), 2)
        # Assigned Reach Stacker should be RS-02
        self.assertIsNotNone(best.assigned_stacker)
        self.assertEqual(best.assigned_stacker.equipment_id, "RS-02")

    def test_condition_1_inbound_20ft_allocation_to_bay_b(self):
        """Inbound 20FT container: allocated to Bay B (odd stacks 1, 3, 5, 7)."""
        c20 = ContainerInfo(container_number="MSCU2001", size=ContainerSize.FT20, weight_kg=14000.0)
        recs = self.agent.recommend_parking_slot(c20, origin_coord=self.in_gate, top_k=3, target_bay="B")

        self.assertTrue(len(recs) > 0)
        best = recs[0]
        self.assertEqual(best.bay, "B")
        self.assertIn(best.logical_stack, [1, 3, 5, 7])
        self.assertEqual(best.tier, 1)
        self.assertEqual(len(best.physical_spot_names), 1)
        self.assertEqual(best.parking_location, "B-1-A-G")

    def test_condition_2_outbound_pick_with_cascading_unstacking(self):
        """
        Condition 2: Outbound trailer arrives to pick up container at B-1-A-1.
        It is buried under Tier 2 and Tier 3 containers.
        AI detects blockers, finds optimal buffer slots, and returns unstacking instructions.
        """
        # Ground container (the target)
        s_b1a = next(s for s in self.spots_bay_b if s.name == "B-1-A")
        p_target = ContainerPlacement(
            container_number="TARGET20",
            size=ContainerSize.FT20,
            bay="B",
            logical_stack=1,
            row_code="A",
            tier=1,
            parking_location="B-1-A-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=s_b1a.id, tier=1)]
        )
        # Blocker on Tier 2
        p_mid = ContainerPlacement(
            container_number="MID_BLOCKER",
            size=ContainerSize.FT20,
            bay="B",
            logical_stack=1,
            row_code="A",
            tier=2,
            parking_location="B-1-A-2",
            weight_kg=14000.0, weight_verified=True, cargo_verified=True, hold_verified=True,
            cells=[PlacementCell(placement_id="", parking_spot_id=s_b1a.id, tier=2)]
        )
        # Blocker on Tier 3
        p_top = ContainerPlacement(
            container_number="TOP_BLOCKER",
            size=ContainerSize.FT20,
            bay="B",
            logical_stack=1,
            row_code="A",
            tier=3,
            parking_location="B-1-A-3",
            weight_kg=12000.0, weight_verified=True, cargo_verified=True, hold_verified=True,
            cells=[PlacementCell(placement_id="", parking_spot_id=s_b1a.id, tier=3)]
        )
        self.agent.load_placements([p_target, p_mid, p_top])

        # Execute Outbound Pick Validation
        pick_result = self.agent.pick_container("TARGET20")

        self.assertTrue(pick_result.is_blocked)
        self.assertEqual(pick_result.cascade_moves_required, 2)
        # Top-down order: TOP_BLOCKER (Tier 3) first, then MID_BLOCKER (Tier 2)
        self.assertEqual(pick_result.blocking_containers[0].container_number, "TOP_BLOCKER")
        self.assertEqual(pick_result.blocking_containers[1].container_number, "MID_BLOCKER")

        # Cascading steps generated
        self.assertEqual(len(pick_result.cascading_steps), 2)
        step1 = pick_result.cascading_steps[0]
        self.assertEqual(step1.step_number, 1)
        self.assertEqual(step1.blocker_container_number, "TOP_BLOCKER")
        self.assertEqual(step1.current_tier, 3)
        # Check that AI recommended an optimal buffer slot for step 1
        self.assertIsNotNone(step1.recommended_buffer_slot)
        # Buffer slot should not be B-1-A (must be an adjacent free slot)
        self.assertNotIn("B-1-A", step1.recommended_buffer_slot)
        step2 = pick_result.cascading_steps[1]
        self.assertIsNotNone(step2.recommended_buffer_slot)
        # Each blocker must receive a non-overlapping physical buffer footprint.
        first_cells = set(step1.suggested_buffer_slots[0].physical_spot_ids)
        second_cells = set(step2.suggested_buffer_slots[0].physical_spot_ids)
        self.assertTrue(first_cells.isdisjoint(second_cells))

        # Verify clear instructions
        self.assertTrue(any("TOP_BLOCKER" in inst for inst in pick_result.instructions))
        self.assertTrue(any("TARGET20 is now clear" in inst for inst in pick_result.instructions))

    def test_max_tier_3_limit_enforced(self):
        """User rule: Tiers are 0, 1, 2, 3 only. Tier 4 is rejected."""
        s_b1a = next(s for s in self.spots_bay_b if s.name == "B-1-A")
        # Ground, Tier 2, Tier 3 all occupied
        p1 = ContainerPlacement(
            container_number="C1", size=ContainerSize.FT20, bay="B", logical_stack=1, row_code="A", tier=1,
            parking_location="B-1-A-1", cells=[PlacementCell(placement_id="", parking_spot_id=s_b1a.id, tier=1)]
        )
        p2 = ContainerPlacement(
            container_number="C2", size=ContainerSize.FT20, bay="B", logical_stack=1, row_code="A", tier=2,
            parking_location="B-1-A-2", cells=[PlacementCell(placement_id="", parking_spot_id=s_b1a.id, tier=2)]
        )
        p3 = ContainerPlacement(
            container_number="C3", size=ContainerSize.FT20, bay="B", logical_stack=1, row_code="A", tier=3,
            parking_location="B-1-A-3", cells=[PlacementCell(placement_id="", parking_spot_id=s_b1a.id, tier=3)]
        )
        self.agent.load_placements([p1, p2, p3])

        c_new = ContainerInfo(container_number="C_NEW", size=ContainerSize.FT20)
        recs = self.agent.recommend_parking_slot(c_new, origin_coord=self.in_gate, top_k=10, target_bay="B")

        # B-1-A at Tier 4 should NEVER appear
        b1a_tiers = [r.tier for r in recs if r.parking_location.startswith("B-1-A-")]
        self.assertNotIn(4, b1a_tiers)

    def test_dynamic_unfixed_bay_40ft_spans_two_20ft_spots(self):
        """
        Dynamic yard map test:
        The database only has 20FT surveyed spots (B-1-A, B-3-A, etc.).
        No bay is fixed to 40ft only.
        When a 40FT container arrives, the AI dynamically pairs adjacent 20ft spots B-1-A and B-3-A,
        updating the location name to B-2-A-1 and spanning both physical spots!
        """
        c40 = ContainerInfo(container_number="DYNAMIC40", size=ContainerSize.FT40, weight_kg=24000.0)
        # No target_bay constraint -> searches all bays dynamically
        recs = self.agent.recommend_parking_slot(c40, origin_coord=self.in_gate, top_k=5)

        self.assertTrue(len(recs) > 0)
        best = recs[0]
        # Because Bay B is closest to In-Gate, AI pairs 20ft spots (1, 3) in Bay B into 40ft logical stack 2!
        self.assertEqual(best.bay, "B")
        self.assertEqual(best.parking_location, "B-2-A-G")
        self.assertEqual(best.tier, 1)
        self.assertEqual(sorted(best.physical_spot_names), ["B-1-A", "B-3-A"])

    def test_dynamic_mix_20ft_and_40ft_in_same_bay(self):
        """
        Mixed yard test:
        Bay B dynamically holds both 40ft and 20ft containers simultaneously:
        - 40FT at B-2-A-1 (spans 1 and 3)
        - 20FT at B-5-A-1
        - 20FT at B-7-A-1
        The parking names update dynamically according to container size and footprint.
        """
        s_b1a = next(s for s in self.spots_bay_b if s.name == "B-1-A")
        s_b3a = next(s for s in self.spots_bay_b if s.name == "B-3-A")
        s_b5a = next(s for s in self.spots_bay_b if s.name == "B-5-A")

        # Place 40FT container spanning B-1-A and B-3-A
        p_40ft = ContainerPlacement(
            container_number="BOX40", size=ContainerSize.FT40, bay="B", logical_stack=2, row_code="A", tier=1,
            parking_location="B-2-A-1",
            cells=[
                PlacementCell(placement_id="", parking_spot_id=s_b1a.id, tier=1),
                PlacementCell(placement_id="", parking_spot_id=s_b3a.id, tier=1)
            ]
        )
        # Place 20FT container at B-5-A-G
        p_20ft_g = ContainerPlacement(
            container_number="BOX20_G", size=ContainerSize.FT20, bay="B", logical_stack=5, row_code="A", tier=1,
            parking_location="B-5-A-G",
            cells=[PlacementCell(placement_id="", parking_spot_id=s_b5a.id, tier=1)]
        )
        self.agent.load_placements([p_40ft, p_20ft_g])

        # 1. Operational rule: When stack B-5-A has ground filled, incoming 20FT completes stack vertically (Tier 1)
        c_new20 = ContainerInfo(container_number="BOX20_NEW", size=ContainerSize.FT20)
        recs = self.agent.recommend_parking_slot(c_new20, origin_coord=self.in_gate, top_k=3, target_bay="B")
        self.assertTrue(len(recs) > 0)
        self.assertEqual(recs[0].parking_location, "B-5-A-1")
        self.assertIn("Priority Vertical Completion", recs[0].explanation)

        # 2. Complete stack B-5-A all the way up to max tier (tiers 1, 2, 3)
        p_20ft_t1 = ContainerPlacement(
            container_number="BOX20_T1", size=ContainerSize.FT20, bay="B", logical_stack=5, row_code="A", tier=2,
            parking_location="B-5-A-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=s_b5a.id, tier=2)]
        )
        p_20ft_t2 = ContainerPlacement(
            container_number="BOX20_T2", size=ContainerSize.FT20, bay="B", logical_stack=5, row_code="A", tier=3,
            parking_location="B-5-A-2",
            cells=[PlacementCell(placement_id="", parking_spot_id=s_b5a.id, tier=3)]
        )
        self.agent.load_placements([p_40ft, p_20ft_g, p_20ft_t1, p_20ft_t2])

        # Now that stack 5 is fully complete up to max tier, next 20FT moves to next spot along wall: B-7-A-G
        recs2 = self.agent.recommend_parking_slot(c_new20, origin_coord=self.in_gate, top_k=3, target_bay="B")
        self.assertTrue(len(recs2) > 0)
        self.assertEqual(recs2[0].parking_location, "B-7-A-G")

    def test_vertical_stacking_size_affinity_20_on_20_and_40_on_40(self):
        """
        User rule: Mainly suggestions will try 20ft above 20ft, and 40ft above 40ft.
        In exception cases, 40ft above 2x20ft is permitted as valid fallback.
        """
        s_b1a = next(s for s in self.spots_bay_b if s.name == "B-1-A")
        s_b3a = next(s for s in self.spots_bay_b if s.name == "B-3-A")
        s_a1a = next(s for s in self.spots_bay_a if s.name == "A-1-A")
        s_a3a = next(s for s in self.spots_bay_a if s.name == "A-3-A")

        # Column 1 (Bay B): Two 20FT containers on ground (spots B-1-A and B-3-A)
        p_20_1 = ContainerPlacement(
            container_number="G20_1", size=ContainerSize.FT20, bay="B", logical_stack=1, row_code="A", tier=1,
            parking_location="B-1-A-G", cells=[PlacementCell(placement_id="", parking_spot_id=s_b1a.id, tier=1)]
        )
        p_20_2 = ContainerPlacement(
            container_number="G20_2", size=ContainerSize.FT20, bay="B", logical_stack=3, row_code="A", tier=1,
            parking_location="B-3-A-G", cells=[PlacementCell(placement_id="", parking_spot_id=s_b3a.id, tier=1)]
        )

        # Column 2 (Bay A): One 40FT container on ground (spanning A-1-A and A-3-A -> A-2-A-G)
        p_40_1 = ContainerPlacement(
            container_number="G40_1", size=ContainerSize.FT40, bay="A", logical_stack=2, row_code="A", tier=1,
            parking_location="A-2-A-G", cells=[
                PlacementCell(placement_id="", parking_spot_id=s_a1a.id, tier=1),
                PlacementCell(placement_id="", parking_spot_id=s_a3a.id, tier=1)
            ]
        )
        self.agent.load_placements([p_20_1, p_20_2, p_40_1])

        # Test A: Incoming 20FT container at Tier 2 (named B-1-A-1)
        # Should prefer stacking on top of 20FT ground container B-1-A-G (giving B-1-A-1)
        c20 = ContainerInfo(container_number="NEW20", size=ContainerSize.FT20)
        recs_20 = self.agent.recommend_parking_slot(c20, origin_coord=self.in_gate, top_k=5)
        tier2_recs_20 = [r for r in recs_20 if r.tier == 2]
        if tier2_recs_20:
            self.assertIn(tier2_recs_20[0].parking_location, ["B-1-A-1", "B-3-A-1"])

        # Test B: Incoming 40FT container at Tier 2 (named A-2-A-1)
        c40 = ContainerInfo(container_number="NEW40", size=ContainerSize.FT40)
        recs_40 = self.agent.recommend_parking_slot(c40, origin_coord=self.in_gate, top_k=30)
        cand_a2 = next((r for r in recs_40 if r.parking_location == "A-2-A-1"), None)
        cand_b2 = next((r for r in recs_40 if r.parking_location == "B-2-A-1"), None)

        self.assertIsNotNone(cand_a2)
        self.assertIsNotNone(cand_b2)
        # 40 on 40 (cand_a2) has lower rehandle cost than 40 on 2x20 (cand_b2)
        self.assertLess(cand_a2.score.rehandle_cost, cand_b2.score.rehandle_cost)

if __name__ == "__main__":
    unittest.main()


