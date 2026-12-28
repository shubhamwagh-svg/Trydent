"""
Unit tests for the Unified Container Move Decision API and advanced shuffling rules:
1. Unified API mode switching ('GATE' -> ALLOCATION, yard location -> CASCADING_PICK).
2. Canonical naming format: {bay}-{stack}-{row}-{tier_code} with G-1-2-3 scheme.
3. Companion 20FT side-fill rule: when 40FT on G has one 20FT on Tier 1, prioritize the empty side.
4. Shuffling Lockout: when 40FT on G has two 20FTs on Tier 1, Tier 2 is NOT AVAILABLE!
"""
import unittest
from datetime import datetime, timezone
from engine.models import (
    ParkingSpot, Coordinate, ContainerInfo, ContainerSize, CargoType,
    ContainerPlacement, PlacementCell
)
from engine.parking_agent import SmartYardAIParkingAgent
from engine.stack_rules import ParkingStackRules


class TestUnifiedPlanAndShuffling(unittest.TestCase):
    def setUp(self):
        self.agent = SmartYardAIParkingAgent()
        # Micro grid in Bay B Row F:
        # Spots: B-21-F, B-23-F (Pair: Logical Stack 22)
        # Spots: B-25-F, B-27-F (Pair: Logical Stack 26)
        self.s21 = ParkingSpot(name="B-21-F", bay="B", stack_number=21, row_code="F", max_tier=4, center=Coordinate(lat=18.9031, lon=73.0461))
        self.s23 = ParkingSpot(name="B-23-F", bay="B", stack_number=23, row_code="F", max_tier=4, center=Coordinate(lat=18.9032, lon=73.0462))
        self.s25 = ParkingSpot(name="B-25-F", bay="B", stack_number=25, row_code="F", max_tier=4, center=Coordinate(lat=18.9040, lon=73.0470))
        self.s27 = ParkingSpot(name="B-27-F", bay="B", stack_number=27, row_code="F", max_tier=4, center=Coordinate(lat=18.9041, lon=73.0471))
        self.agent.load_spots([self.s21, self.s23, self.s25, self.s27])
        self.origin = Coordinate(lat=18.9030, lon=73.0460)

    def test_g_1_2_3_tier_coding(self):
        """Verifies G-1-2-3 tier formatting matches CFS TOS specifications."""
        self.assertEqual(ParkingStackRules.format_tier_code(1), "G")
        self.assertEqual(ParkingStackRules.format_tier_code(2), "1")
        self.assertEqual(ParkingStackRules.format_tier_code(3), "2")
        self.assertEqual(ParkingStackRules.format_tier_code(4), "3")

        self.assertEqual(ParkingStackRules.parse_tier_code("G"), 1)
        self.assertEqual(ParkingStackRules.parse_tier_code("1"), 2)
        self.assertEqual(ParkingStackRules.parse_tier_code("2"), 3)
        self.assertEqual(ParkingStackRules.parse_tier_code("3"), 4)

    def test_companion_20ft_side_fill_prioritization(self):
        """
        User Rule: If G tier has 40FT container, and Tier 1 has one 20FT container,
        then the AI must prioritize suggesting the vacant companion side on Tier 1
        until that side is filled.
        """
        # Place 40FT container on Ground Tier G (Level 1) spanning s21 & s23 (Logical stack 22)
        p_40g = ContainerPlacement(
            container_number="GROUND40", size=ContainerSize.FT40,
            bay="B", logical_stack=22, row_code="F", tier=1, parking_location="B-22-F-G",
            cells=[
                PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=1),
                PlacementCell(placement_id="", parking_spot_id=self.s23.id, tier=1),
            ]
        )
        # Place ONE 20FT container on Tier 1 (Level 2) on s21 (leaving s23 empty at Tier 1!)
        p_20t1 = ContainerPlacement(
            container_number="TIER1_20_LEFT", size=ContainerSize.FT20,
            bay="B", logical_stack=21, row_code="F", tier=2, parking_location="B-21-F-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=2)]
        )
        self.agent.load_placements([p_40g, p_20t1])

        # Now an incoming 20FT container arrives at Gate
        incoming_20 = ContainerInfo(container_number="INCOMING20", size=ContainerSize.FT20)
        recs = self.agent.recommend_parking_slot(incoming_20, origin_coord=self.origin, top_k=5)

        self.assertTrue(len(recs) > 0)
        best = recs[0]
        # The AI MUST recommend the empty companion side B-23-F-1!
        self.assertEqual(best.parking_location, "B-23-F-1")
        self.assertEqual(best.tier, 2)
        self.assertEqual(best.tier_code, "1")
        self.assertIn("Fills companion side", best.explanation)

    def test_shuffling_lockout_when_g_has_40ft_and_tier_1_has_two_20fts(self):
        """
        User Rule: If G tier has 40FT and Tier 1 has two 20-20 FT containers,
        Tier 2 (Level 3) is NOT AVAILABLE!
        """
        # Ground Tier G has 40FT spanning s21 and s23
        p_40g = ContainerPlacement(
            container_number="GROUND40", size=ContainerSize.FT40,
            bay="B", logical_stack=22, row_code="F", tier=1, parking_location="B-22-F-G",
            cells=[
                PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=1),
                PlacementCell(placement_id="", parking_spot_id=self.s23.id, tier=1),
            ]
        )
        # Tier 1 has two separate 20FT containers (one on s21, one on s23)
        p_20_a = ContainerPlacement(
            container_number="TIER1_LEFT", size=ContainerSize.FT20,
            bay="B", logical_stack=21, row_code="F", tier=2, parking_location="B-21-F-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=2)]
        )
        p_20_b = ContainerPlacement(
            container_number="TIER1_RIGHT", size=ContainerSize.FT20,
            bay="B", logical_stack=23, row_code="F", tier=2, parking_location="B-23-F-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s23.id, tier=2)]
        )
        self.agent.load_placements([p_40g, p_20_a, p_20_b])

        # Test A: Try placing another 20FT container
        c_20 = ContainerInfo(container_number="TEST20", size=ContainerSize.FT20)
        recs_20 = self.agent.recommend_parking_slot(c_20, origin_coord=self.origin, top_k=10)
        # None of the recommendations should be on s21 or s23 at tier >= 3 (Level 3 / Tier 2)!
        tier2_or_higher_on_pair = [
            r for r in recs_20 if r.tier >= 3 and any(sid in (self.s21.id, self.s23.id) for sid in r.physical_spot_ids)
        ]
        self.assertEqual(len(tier2_or_higher_on_pair), 0, "Tier 2 MUST NOT be available above 40FT-G + 2x20FT-1")

        # Test B: Try placing a 40FT container
        c_40 = ContainerInfo(container_number="TEST40", size=ContainerSize.FT40)
        recs_40 = self.agent.recommend_parking_slot(c_40, origin_coord=self.origin, top_k=10)
        tier2_or_higher_on_40 = [
            r for r in recs_40 if r.tier >= 3 and r.logical_stack == 22
        ]
        self.assertEqual(len(tier2_or_higher_on_40), 0, "Tier 2 MUST NOT be available for 40FT above 40FT-G + 2x20FT-1")

    def test_40ft_on_g_tier_allows_40ft_or_20ft_on_tier_1(self):
        """
        User Rule: If 40FT container is kept on Tier G, then on Tier 1
        we can keep 2x 20FT containers OR 1x 40FT container.
        """
        # Ground Tier G has 40FT spanning s21 and s23 (Stack 22)
        p_40g = ContainerPlacement(
            container_number="GROUND40", size=ContainerSize.FT40,
            bay="B", logical_stack=22, row_code="F", tier=1, parking_location="B-22-F-G",
            cells=[
                PlacementCell(placement_id="", parking_spot_id=self.s21.id, tier=1),
                PlacementCell(placement_id="", parking_spot_id=self.s23.id, tier=1),
            ]
        )
        self.agent.load_placements([p_40g])

        # Test A: Suggesting a 40FT container on Tier 1
        c_40 = ContainerInfo(container_number="NEW40", size=ContainerSize.FT40)
        recs_40 = self.agent.recommend_parking_slot(c_40, origin_coord=self.origin, top_k=5)
        locs_40 = [r.parking_location for r in recs_40]
        # B-22-F-1 (Tier 1 above 40FT on G) MUST be among the valid suggestions!
        self.assertIn("B-22-F-1", locs_40)
        cand_40 = next(r for r in recs_40 if r.parking_location == "B-22-F-1")
        self.assertEqual(cand_40.tier_code, "1")
        self.assertEqual(cand_40.tier, 2)

        # Test B: Suggesting a 20FT container on Tier 1
        c_20 = ContainerInfo(container_number="NEW20", size=ContainerSize.FT20)
        recs_20 = self.agent.recommend_parking_slot(c_20, origin_coord=self.origin, top_k=5)
        locs_20 = [r.parking_location for r in recs_20]
        # B-21-F-1 or B-23-F-1 (Tier 1 20ft slots above 40FT on G) MUST be valid suggestions!
        self.assertTrue("B-21-F-1" in locs_20 or "B-23-F-1" in locs_20)

    def test_sync_drop_tasks_from_tasks_api_payload(self):
        """
        Verifies that sync_drop_locations parses the /yardops/api/tasks payload structure:
        - items array
        - type: DROP
        - status: COMPLETED
        - destination: B-22-F-G
        - containerSize: 40FT
        """
        from engine.external_sync import SmartYardExternalSynchronizer
        sync = SmartYardExternalSynchronizer()

        # Mock payload matching https://api.smartyard.prosperinfotech.com/yardops/api/tasks
        mock_tasks_payload = {
            "items": [
                {
                    "id": "TASK-001",
                    "type": "DROP",
                    "status": "COMPLETED",
                    "containerNo": "MSCU9999999",
                    "containerSize": "40FT",
                    "source": "GATE",
                    "destination": "B-22-F-G",
                    "cycle": "IMPORT"
                },
                {
                    "id": "TASK-002",
                    "type": "PICK",
                    "status": "IN_PROGRESS",
                    "containerNo": "IGNORE_PICK",
                    "destination": "GATE"
                },
                {
                    "id": "TASK-003",
                    "type": "DROP",
                    "status": "CANCELLED",
                    "containerNo": "IGNORE_CANCELLED",
                    "destination": "B-25-F-G"
                }
            ],
            "page": 1,
            "pageSize": 10,
            "totalCount": 3
        }

        sync.fetch_authenticated_json = lambda url, custom_headers=None: mock_tasks_payload
        nomenclature = {s.name.upper(): s for s in [self.s21, self.s23, self.s25, self.s27]}

        ok, placements, msg = sync.sync_drop_locations(existing_spots=nomenclature)
        self.assertTrue(ok)
        self.assertEqual(len(placements), 1)

        p = placements[0]
        self.assertEqual(p.container_number, "MSCU9999999")
        self.assertEqual(p.size, ContainerSize.FT40)
        self.assertEqual(p.parking_location, "B-22-F-G")
        self.assertEqual(p.tier, 1)  # Level 1 = Ground Tier G
        self.assertEqual(p.logical_stack, 22)
        self.assertEqual(len(p.cells), 2)  # Spans 2 physical spots 21 & 23

    def test_rehandle_and_inprogress_tasks_block_destination_from_ai_suggestions(self):
        """
        User Rule:
        For REHANDLE as well as DROP, any task having status COMPLETED or IN_PROGRESS
        must consider its destination location as a FILLED parking location,
        so that it is NOT suggested by AI!
        """
        from engine.external_sync import SmartYardExternalSynchronizer
        sync = SmartYardExternalSynchronizer()

        # Mock tasks payload:
        # 1. REHANDLE task, status COMPLETED -> destination B-21-F-G (20FT)
        # 2. REHANDLE task, status IN_PROGRESS -> destination B-23-F-G (20FT)
        # 3. DROP task, status IN_PROGRESS -> destination B-25-F-G (20FT)
        # 4. REHANDLE task, status CANCELLED -> destination B-27-F-G (should NOT fill)
        mock_tasks = {
            "items": [
                {
                    "id": "TASK-REHANDLE-COMPLETED",
                    "type": "REHANDLE",
                    "status": "COMPLETED",
                    "containerNo": "REH_COMP1",
                    "containerSize": "20FT",
                    "source": "A-1-A-1",
                    "destination": "B-21-F-G",
                },
                {
                    "id": "TASK-REHANDLE-INPROGRESS",
                    "type": "REHANDLE",
                    "status": "IN_PROGRESS",
                    "containerNo": "REH_INPROG1",
                    "containerSize": "20FT",
                    "source": "A-3-A-1",
                    "destination": "B-23-F-G",
                },
                {
                    "id": "TASK-DROP-INPROGRESS",
                    "type": "DROP",
                    "status": "IN_PROGRESS",
                    "containerNo": "DROP_INPROG1",
                    "containerSize": "20FT",
                    "source": "GATE",
                    "destination": "B-25-F-G",
                },
                {
                    "id": "TASK-REHANDLE-CANCELLED",
                    "type": "REHANDLE",
                    "status": "CANCELLED",
                    "containerNo": "REH_CANCELLED",
                    "containerSize": "20FT",
                    "source": "A-5-A-1",
                    "destination": "B-27-F-G",
                }
            ]
        }

        sync.fetch_authenticated_json = lambda url, custom_headers=None: mock_tasks
        nomenclature = {s.name.upper(): s for s in [self.s21, self.s23, self.s25, self.s27]}

        ok, placements, msg = sync.sync_drop_locations(existing_spots=nomenclature)
        self.assertTrue(ok)
        # Placements should contain exactly the 3 active/completed tasks (not the cancelled one)
        self.assertEqual(len(placements), 3)

        filled_locations = {p.parking_location for p in placements}
        self.assertIn("B-21-F-G", filled_locations)
        self.assertIn("B-23-F-G", filled_locations)
        self.assertIn("B-25-F-G", filled_locations)
        self.assertNotIn("B-27-F-G", filled_locations)

        # Load these placements into the AI agent
        self.agent.load_placements(placements)

        # Verify that B-21-F, B-23-F, B-25-F at Ground tier are in occupied_cells!
        occupied = self.agent.get_occupied_cells_set()
        self.assertIn((self.s21.id, 1), occupied)
        self.assertIn((self.s23.id, 1), occupied)
        self.assertIn((self.s25.id, 1), occupied)
        self.assertNotIn((self.s27.id, 1), occupied)

        # Now an incoming 20FT container asks for Ground tier recommendations
        incoming = ContainerInfo(container_number="NEW_GATE_20", size=ContainerSize.FT20)
        recs = self.agent.recommend_parking_slot(incoming, origin_coord=self.origin, top_k=10)

        # The AI MUST NOT suggest B-21-F-G, B-23-F-G, or B-25-F-G!
        suggested_locations = [r.parking_location for r in recs]
        self.assertNotIn("B-21-F-G", suggested_locations, "B-21-F-G (REHANDLE COMPLETED) MUST NOT be suggested by AI!")
        self.assertNotIn("B-23-F-G", suggested_locations, "B-23-F-G (REHANDLE IN_PROGRESS) MUST NOT be suggested by AI!")
        self.assertNotIn("B-25-F-G", suggested_locations, "B-25-F-G (DROP IN_PROGRESS) MUST NOT be suggested by AI!")

        # The only available Ground slot on these spots is B-27-F-G:
        ground_recs = [r for r in recs if r.tier == 1 and any(sid in (self.s21.id, self.s23.id, self.s25.id, self.s27.id) for sid in r.physical_spot_ids)]
        self.assertTrue(all(r.parking_location == "B-27-F-G" for r in ground_recs))

    def test_when_40ft_on_g_tier_new_40ft_suggests_tier_1_not_g(self):
        """
        User Bug Report:
        Ground Tier G already has a 40FT container at location B-1-B-G (spanning B-1-B and B-3-B).
        When assigning a new 40FT container, instead of showing G tier, it must suggest Tier 1
        (e.g. B-1-B-1 with tier_code='1') for that same location!
        """
        from engine.parking_agent import SmartYardAIParkingAgent
        p_40g = ContainerPlacement(
            container_number="TCKU6170290", size=ContainerSize.FT40,
            bay="B", logical_stack=2, row_code="B", tier=1, parking_location="B-1-B-G",
            cells=[
                PlacementCell(placement_id="", parking_spot_id="B-1-B", tier=1),
                PlacementCell(placement_id="", parking_spot_id="B-3-B", tier=1),
            ]
        )
        test_agent = SmartYardAIParkingAgent()
        spots = [
            ParkingSpot(id="B-1-B", name="B-1-B", bay="B", stack_number=1, row_code="B", max_tier=4, center=Coordinate(lat=18.903, lon=73.047)),
            ParkingSpot(id="B-3-B", name="B-3-B", bay="B", stack_number=3, row_code="B", max_tier=4, center=Coordinate(lat=18.9031, lon=73.0471)),
        ]
        test_agent.load_spots(spots)
        test_agent.load_placements([p_40g])

        # Verify Ground tier cells are occupied
        occupied = test_agent.get_occupied_cells_set()
        self.assertIn(("B-1-B", 1), occupied)
        self.assertIn(("B-3-B", 1), occupied)

        # Incoming 40FT container
        new_40 = ContainerInfo(container_number="NEW_40FT_CONT", size=ContainerSize.FT40)
        recs = test_agent.recommend_parking_slot(new_40, origin_coord=Coordinate(lat=18.903, lon=73.047), top_k=5)

        self.assertGreater(len(recs), 0)
        best = recs[0]

        # Best suggestion must be Tier 1 (Level 2), NOT Ground Tier G!
        self.assertEqual(best.tier, 2, f"Expected tier=2 (Tier 1), got tier={best.tier}")
        self.assertEqual(best.tier_code, "1", f"Expected tier_code='1', got '{best.tier_code}'")
        self.assertEqual(best.parking_location.split("-")[-1], "1", f"Parking location {best.parking_location} must end in -1")
        self.assertNotEqual(best.tier_code, "G", "Must NOT suggest Ground tier G when G is already occupied!")
        self.assertEqual(best.odd_parking_location, "B-1-B-1")

    def test_odd_stack_same_row_matching_prevents_crosspath(self):
        """
        User Requirement from Satellite & Map layout:
        - Bay A Stack 1 has rows A, B, C
        - Bay A Stack 3 has rows A, B, C
        - Bay A Stack 5 has rows A, B, C, D, E
        - Bay A Stack 7 has rows A, B, C, D, E

        For 40FT container:
        1. Stack 1 and Stack 3 can ONLY pair on matching rows A, B, C.
        2. If pairing odd stacks, never suggest a row that does not exist on the partner stack.
           Rows D and E on Stack 5 CANNOT pair with Stack 3 (preventing cross-path / hanging spots).
        3. Stack 5 and Stack 7 can pair on rows A, B, C, D, E.
        4. For all 40FT recommendations, odd_parking_location and paired_odd_location must be populated.
        """
        from engine.parking_agent import SmartYardAIParkingAgent
        test_agent = SmartYardAIParkingAgent()
        spots = []
        # Stack 1: rows A, B, C
        for r in ["A", "B", "C"]:
            spots.append(ParkingSpot(
                id=f"A-1-{r}", name=f"A-1-{r}", bay="A", stack_number=1, row_code=r,
                max_tier=4, center=Coordinate(lat=18.903, lon=73.047)
            ))
        # Stack 3: rows A, B, C
        for r in ["A", "B", "C"]:
            spots.append(ParkingSpot(
                id=f"A-3-{r}", name=f"A-3-{r}", bay="A", stack_number=3, row_code=r,
                max_tier=4, center=Coordinate(lat=18.9031, lon=73.0471)
            ))
        # Stack 5: rows A, B, C, D, E
        for r in ["A", "B", "C", "D", "E"]:
            spots.append(ParkingSpot(
                id=f"A-5-{r}", name=f"A-5-{r}", bay="A", stack_number=5, row_code=r,
                max_tier=4, center=Coordinate(lat=18.9032, lon=73.0472)
            ))
        # Stack 7: rows A, B, C, D, E
        for r in ["A", "B", "C", "D", "E"]:
            spots.append(ParkingSpot(
                id=f"A-7-{r}", name=f"A-7-{r}", bay="A", stack_number=7, row_code=r,
                max_tier=4, center=Coordinate(lat=18.9033, lon=73.0473)
            ))

        test_agent.load_spots(spots)

        c40 = ContainerInfo(container_number="TEST40", size=ContainerSize.FT40)
        recs = test_agent.recommend_parking_slot(c40, origin_coord=self.origin, top_k=20)

        self.assertGreater(len(recs), 0)

        for cand in recs:
            # Verify that the two odd stack physical spots have identical row codes
            self.assertEqual(len(cand.physical_spot_names), 2)
            spot1_name, spot2_name = cand.physical_spot_names
            b1, s1, r1 = spot1_name.split("-")
            b2, s2, r2 = spot2_name.split("-")
            self.assertEqual(r1, r2, f"Cross-row path detected! {spot1_name} and {spot2_name} do not share row")
            self.assertEqual(b1, b2, f"Cross-bay pairing detected! {spot1_name} and {spot2_name}")
            self.assertEqual(cand.row_code, r1)

            # Odd stack location must be present and formatted as {Bay}-{Stack}-{Row}-{Tier}
            self.assertIsNotNone(cand.odd_parking_location)
            self.assertIsNotNone(cand.paired_odd_location)
            self.assertTrue(cand.odd_parking_location.startswith(f"{b1}-{s1}-{r1}-"))
            self.assertTrue(cand.paired_odd_location.startswith(f"{b2}-{s2}-{r2}-"))

        # Verify that for logical stack 2 (Stack 1 & 3), only rows A, B, C exist
        stack2_rows = {r.row_code for r in recs if r.logical_stack == 2}
        self.assertEqual(stack2_rows, {"A", "B", "C"})
        self.assertNotIn("D", stack2_rows)
        self.assertNotIn("E", stack2_rows)

        # Verify that for logical stack 6 (Stack 5 & 7), rows A, B, C, D, E all exist
        stack6_rows = {r.row_code for r in recs if r.logical_stack == 6}
        self.assertEqual(stack6_rows, {"A", "B", "C", "D", "E"})

    def test_unified_api_response_odd_stack_fields(self):
        """
        Verifies that UnifiedContainerMoveResponse includes odd_stack_parking_location,
        paired_odd_stack_location, and logical_40ft_location for 40FT containers.
        """
        import api.server as srv
        from api.server import UnifiedContainerMoveRequest, unified_container_move_planner
        from unittest.mock import MagicMock, patch

        srv.agent.load_spots([self.s21, self.s23, self.s25, self.s27])

        req = UnifiedContainerMoveRequest(
            container_number="GATE40FT",
            source_location="GATE",
            size=40,
            top_k=3
        )
        mock_req = MagicMock()
        claims = {"sub": "test-user", "roles": ["Planner"]}

        with patch("api.server._ensure_fresh_state"):
            resp = unified_container_move_planner(req, mock_req, claims)
        self.assertEqual(resp.mode, "ALLOCATION")
        self.assertEqual(resp.size, 40)
        self.assertIsNotNone(resp.recommended_slot)
        # Target location for 40ft must match the canonical logical 40ft location
        self.assertIsNotNone(resp.odd_stack_parking_location)
        self.assertEqual(resp.target_location, resp.logical_40ft_location)
        self.assertIsNotNone(resp.paired_odd_stack_location)
        self.assertIsNotNone(resp.logical_40ft_location)
        self.assertIn("-G", resp.target_location)

    def test_rehandle_top_tier_container_shows_nearest_parking_slot(self):
        """
        User requirement: If task_type is Rehandle and source_location is a parking location
        (not GATE), even if cascading is not present and container is on top tier (0 blockers),
        AI container-move must still return nearest suggestion parking location.
        """
        import api.server as srv
        from api.server import UnifiedContainerMoveRequest, unified_container_move_planner
        from unittest.mock import MagicMock, patch

        srv.agent.load_spots([self.s21, self.s23, self.s25, self.s27])

        req = UnifiedContainerMoveRequest(
            container_number="REHANDLE20",
            source_location="B-21-F-G",
            task_type="Rehandle",
            size=20,
            top_k=3
        )
        mock_req = MagicMock()
        claims = {"sub": "test-user", "roles": ["Planner"]}

        with patch("api.server._ensure_fresh_state"):
            resp = unified_container_move_planner(req, mock_req, claims)
        self.assertEqual(resp.mode, "REHANDLE")
        self.assertEqual(resp.size, 20)
        self.assertIsNotNone(resp.recommended_slot)
        self.assertIsNotNone(resp.nearest_slot)
        self.assertGreater(len(resp.candidates), 0)
        self.assertEqual(resp.total_blockers, 0)
        self.assertTrue(resp.can_pick_immediately)
        # Recommended slot must NOT be the source spot
        self.assertNotEqual(resp.recommended_slot.parking_location, "B-21-F-G")



if __name__ == "__main__":
    unittest.main()
