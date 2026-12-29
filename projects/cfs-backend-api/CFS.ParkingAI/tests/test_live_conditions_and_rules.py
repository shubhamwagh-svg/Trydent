"""
Comprehensive test suite for CFS Parking AI live conditions, rules evaluation,
reach kinematics (H23), anti-burial, and API payload normalization.
"""
import unittest
from datetime import datetime, timezone, timedelta

from engine.models import (
    ParkingSpot, Coordinate, ContainerInfo, ContainerSize, CargoType,
    HoldType, ContainerPlacement, PlacementCell, ScenarioType
)
from engine.parking_agent import SmartYardAIParkingAgent
from engine.hard_constraints import HardConstraintEvaluator
from engine.rule_evaluator import TaskRuleModel, RuleEvaluator
from engine.reach_kinematics import ReachKinematics
from api.server import _normalize_raw_keys, RecommendRequest, UnifiedContainerMoveRequest, unified_container_move_planner
from unittest.mock import MagicMock, patch


class TestLiveConditionsAndRules(unittest.TestCase):
    def setUp(self):
        self.agent = SmartYardAIParkingAgent()

        # Set up a multi-row yard layout in Bay B:
        # Row A = Row 1 (depth 1, max 45T)
        # Row B = Row 2 (depth 2, max 31T)
        # Row C = Row 3 (depth 3, max 15T)
        self.spots = [
            # Row A: Stack 1, 3 (Logical 2)
            ParkingSpot(name="B-1-A", bay="B", stack_number=1, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9010, lon=73.0410), row_depth_index=1),
            ParkingSpot(name="B-3-A", bay="B", stack_number=3, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9012, lon=73.0412), row_depth_index=1),

            # Row B: Stack 1, 3 (Logical 2)
            ParkingSpot(name="B-1-B", bay="B", stack_number=1, row_code="B", max_tier=4,
                        center=Coordinate(lat=18.9020, lon=73.0420), row_depth_index=2),
            ParkingSpot(name="B-3-B", bay="B", stack_number=3, row_code="B", max_tier=4,
                        center=Coordinate(lat=18.9022, lon=73.0422), row_depth_index=2),

            # Row C: Stack 1, 3 (Logical 2)
            ParkingSpot(name="B-1-C", bay="B", stack_number=1, row_code="C", max_tier=4,
                        center=Coordinate(lat=18.9030, lon=73.0430), row_depth_index=3),
            ParkingSpot(name="B-3-C", bay="B", stack_number=3, row_code="C", max_tier=4,
                        center=Coordinate(lat=18.9032, lon=73.0432), row_depth_index=3),

            # Dedicated Examination Bay E: Stack 1, 3 (Logical 2)
            ParkingSpot(name="E-1-A", bay="E", stack_number=1, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9050, lon=73.0450), row_depth_index=1),
            ParkingSpot(name="E-3-A", bay="E", stack_number=3, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9052, lon=73.0452), row_depth_index=1),
        ]
        self.agent.load_spots(self.spots)
        self.origin = Coordinate(lat=18.9000, lon=73.0400)

    def test_payload_normalization_for_spaced_and_underscored_keys(self):
        """Validates normalization of keys like 'container _type', 'movement _category'."""
        raw = {
            "container_number": "TLLU4866221",
            "size": 40,
            "source_location": "B-2-B-G",
            "weight_kg": 24500,
            "container _type": "High Cube",
            "movement _category": "Import Loaded",
            "special _handling": "Customs Examination",
            "task _type": "Pickup"
        }
        normalized = _normalize_raw_keys(raw)
        self.assertEqual(normalized["container_type"], "High Cube")
        self.assertEqual(normalized["movement_category"], "Import Loaded")
        self.assertEqual(normalized["special_handling"], "Customs Examination")
        self.assertEqual(normalized["task_type"], "Pickup")

        # Pydantic model validator test
        req = UnifiedContainerMoveRequest(**raw)
        self.assertEqual(req.container_type, "High Cube")
        self.assertEqual(req.movement_category, "Import Loaded")
        self.assertEqual(req.special_handling, "Customs Examination")
        self.assertEqual(req.task_type, "Pickup")

    def test_reach_kinematics_capacity_by_row_depth(self):
        """Verifies Kalmar/Konecranes 45T lifting limit by row depth."""
        # Row 1 (depth 1): up to 45T allowed
        allowed, reason, max_w = ReachKinematics.check_reach_capacity(42000, row_depth=1)
        self.assertTrue(allowed)
        self.assertEqual(max_w, 45000)

        # Row 2 (depth 2): 24.5T allowed (limit 31T)
        allowed, reason, max_w = ReachKinematics.check_reach_capacity(24500, row_depth=2)
        self.assertTrue(allowed)
        self.assertEqual(max_w, 31000)

        # Row 3 (depth 3): 24.5T MUST BE REJECTED (limit 15T)
        allowed, reason, max_w = ReachKinematics.check_reach_capacity(24500, row_depth=3)
        self.assertFalse(allowed)
        self.assertIn("exceeds safe Reach Stacker lifting capacity", reason)

        # Row 3 (depth 3): 14T container allowed
        allowed, reason, max_w = ReachKinematics.check_reach_capacity(14000, row_depth=3)
        self.assertTrue(allowed)

    def test_hard_constraint_h23_enforces_reach_kinematics(self):
        """Verifies H23 hard constraint rejects overweight container for Row 3."""
        # 24.5T 40FT container
        heavy_c = ContainerInfo(
            container_number="HEAVY40",
            size=ContainerSize.FT40,
            weight=24500.0,
            cargo_type=CargoType.DRY
        )
        recs = self.agent.recommend_parking_slot(heavy_c, origin_coord=self.origin, top_k=10)
        # None of the recommendations should be in Row C (Row 3, limit 15T)!
        row_c_recs = [r for r in recs if r.parking_location.startswith("B-2-C")]
        self.assertEqual(len(row_c_recs), 0, "Overweight container (24.5T) must not be placed in Row 3 (Row C)")

    def test_rule_evaluator_matching_and_priority(self):
        """Tests TaskRuleModel and RuleEvaluator matching logic."""
        rule_exam = TaskRuleModel(
            id="rule-exam-01",
            rule_name="Customs Examination Dedicated Area",
            priority="Critical",
            container_types=["High Cube", "Standard Dry"],
            movement_categories=["Import Loaded"],
            special_handling=["Customs Examination"],
            blocks=["E"],
            slots=[],
            parking_locations=["E-2-A-G"]
        )

        rule_reefer = TaskRuleModel(
            id="rule-reefer-01",
            rule_name="Reefer Area",
            priority="High",
            container_types=["Reefer"],
            movement_categories=[],
            special_handling=[],
            blocks=["R"],
            slots=[],
            parking_locations=[]
        )

        # Match examination container
        matched = RuleEvaluator.match_rules(
            [rule_exam, rule_reefer],
            container_size=40,
            container_type="High Cube",
            movement_category="Import Loaded",
            special_handling="Customs Examination",
            is_reefer=False
        )
        self.assertEqual(len(matched), 1)
        self.assertEqual(matched[0].id, "rule-exam-01")

        # Non-matching container
        matched_none = RuleEvaluator.match_rules(
            [rule_exam, rule_reefer],
            container_size=20,
            container_type="Tank",
            movement_category="Export",
            special_handling="None",
            is_reefer=False
        )
        self.assertEqual(len(matched_none), 0)

    def test_rule_allocation_prioritizes_rule_designated_parking_spot(self):
        """Verifies that rule-designated spots rank #1 with rule metadata attached."""
        rule_exam = TaskRuleModel(
            id="rule-exam-01",
            rule_name="Customs Examination Area",
            priority="Critical",
            container_types=["High Cube"],
            movement_categories=["Import Loaded"],
            special_handling=["Customs Examination"],
            blocks=["E"],
            slots=[],
            parking_locations=["E-2-A-G"]
        )
        self.agent.load_task_rules([rule_exam])

        c_info = ContainerInfo(
            container_number="TLLU4866221",
            size=ContainerSize.FT40,
            weight=24500.0,
            cargo_type=CargoType.DRY,
            container_type="High Cube",
            movement_category="Import Loaded",
            special_handling="Customs Examination"
        )

        recs = self.agent.recommend_parking_slot(c_info, origin_coord=self.origin, top_k=5)
        self.assertTrue(len(recs) > 0)
        best = recs[0]
        # Best recommendation MUST be the rule-designated spot in Bay E!
        self.assertEqual(best.parking_location, "E-2-A-G")
        self.assertEqual(best.matched_rule_id, "rule-exam-01")
        self.assertEqual(best.matched_rule_name, "Customs Examination Area")
        self.assertEqual(best.matched_rule_priority, "Critical")
        self.assertIn("Priority Rule Match", best.explanation)

    def test_vertical_anti_burial_and_cascading(self):
        """Verifies that retrieval from yard slot identifies blockers and provides cascading steps."""
        # Stack ground container at B-21-A-G
        p_ground = ContainerPlacement(
            container_number="GROUND_TARGET",
            size=ContainerSize.FT20,
            bay="B", logical_stack=1, row_code="A", tier=1, parking_location="B-1-A-G",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.spots[0].id, tier=1)]
        )
        # Stack blocking container on Tier 1 (Level 2)
        p_blocker = ContainerPlacement(
            container_number="BLOCKER_TOP",
            size=ContainerSize.FT20,
            bay="B", logical_stack=1, row_code="A", tier=2, parking_location="B-1-A-1",
            cells=[PlacementCell(placement_id="", parking_spot_id=self.spots[0].id, tier=2)]
        )
        self.agent.load_placements([p_ground, p_blocker])

        pick_res = self.agent.pick_container("GROUND_TARGET")
        self.assertTrue(pick_res.is_blocked)
        self.assertFalse(pick_res.can_pick_immediately)
        self.assertEqual(pick_res.total_blockers, 1)
        self.assertEqual(len(pick_res.cascading_steps), 1)
        self.assertEqual(pick_res.cascading_steps[0].blocker_container_number, "BLOCKER_TOP")

    def test_api_unified_container_move_planner_end_to_end(self):
        """End-to-end integration test of unified_container_move_planner with live conditions."""
        import api.server as srv

        srv.agent.load_spots(self.spots)

        payload = {
            "container_number": "TLLU4866221",
            "size": 40,
            "source_location": "GATE",
            "weight_kg": 24500,
            "cargo_type": "DRY",
            "is_reefer": False,
            "requires_power": False,
            "hold_type": "NONE",
            "top_k": 3,
            "task_type": "Pickup",
            "container _type": "High Cube",
            "movement _category": "Import Loaded",
            "special _handling": "Customs Examination"
        }

        # Add rule for customs examination
        rule = TaskRuleModel(
            id="rule-exam-99",
            rule_name="Customs Examination Bay",
            priority="High",
            container_types=["High Cube"],
            movement_categories=["Import Loaded"],
            special_handling=["Customs Examination"],
            blocks=["E"],
            slots=[],
            parking_locations=["E-2-A-G"]
        )
        srv.agent.load_task_rules([rule])

        req = UnifiedContainerMoveRequest(**payload)
        mock_req = MagicMock()
        mock_req.state.correlation_id = "test-corr-1"
        claims = {"sub": "test-planner", "roles": ["Planner"]}

        with patch("api.server._ensure_fresh_state"):
            resp = unified_container_move_planner(req, mock_req, claims)

        self.assertEqual(resp.mode, "ALLOCATION")
        self.assertEqual(resp.container_number, "TLLU4866221")
        self.assertEqual(resp.size, 40)
        self.assertIsNotNone(resp.recommended_slot)
        self.assertEqual(resp.recommended_slot.parking_location, "E-2-A-G")
        self.assertEqual(resp.matched_rule_id, "rule-exam-99")
        self.assertEqual(resp.matched_rule_name, "Customs Examination Bay")
        self.assertTrue(len(resp.candidates) > 0)

    def test_removed_container_from_g_tier_suggests_tier_g_not_tier_1(self):
        """
        User Issue: Container was placed earlier at Tier G and later removed.
        Latest parking spot status reports active_containers == 0.
        For a new container, AI MUST suggest Tier G (not Tier 1!).
        """
        spot = ParkingSpot(
            id="B-1-A",
            name="B-1-A",
            bay="B",
            stack_number=1,
            row_code="A",
            max_tier=4,
            active_containers=0,  # Physically empty in live yard master!
            center=Coordinate(lat=18.9010, lon=73.0410),
            row_depth_index=1
        )
        self.agent.load_spots([spot])

        # Even if a ghost placement existed in some cache
        ghost = ContainerPlacement(
            container_number="OLD_GHOST_CONT",
            size=ContainerSize.FT20,
            bay="B", logical_stack=1, row_code="A", tier=1, parking_location="B-1-A-G",
            cells=[PlacementCell(placement_id="", parking_spot_id="B-1-A", tier=1)]
        )
        self.agent.load_placements([ghost])

        # Because spot.active_containers == 0, ghost placement is evicted
        self.assertEqual(len(self.agent.active_placements), 0)

        # Incoming new 20FT container
        new_cont = ContainerInfo(container_number="NEW_20FT", size=ContainerSize.FT20)
        recs = self.agent.recommend_parking_slot(new_cont, origin_coord=self.origin, top_k=3)

        self.assertGreater(len(recs), 0)
        best = recs[0]
        # Must recommend Tier G (Ground / Level 1), NOT Tier 1!
        self.assertEqual(best.tier, 1)
        self.assertEqual(best.tier_code, "G")
        self.assertEqual(best.parking_location, "B-1-A-G")

    def test_40ft_removed_from_tier_g_suggests_tier_g_not_tier_1(self):
        """
        User Issue: 40FT container placed at B-2-B-G and later removed.
        Latest parking spot status reports active_containers == 0 for both physical spots.
        For a new 40FT container, AI MUST suggest Tier G (B-2-B-G), NOT Tier 1 (B-2-B-1)!
        """
        s1 = ParkingSpot(
            id="B-1-B", name="B-1-B", bay="B", stack_number=1, row_code="B", max_tier=4,
            active_containers=0, center=Coordinate(lat=18.9020, lon=73.0420), row_depth_index=2
        )
        s2 = ParkingSpot(
            id="B-3-B", name="B-3-B", bay="B", stack_number=3, row_code="B", max_tier=4,
            active_containers=0, center=Coordinate(lat=18.9022, lon=73.0422), row_depth_index=2
        )
        self.agent.load_spots([s1, s2])

        # Incoming 40FT container
        new_40 = ContainerInfo(container_number="INCOMING_40FT", size=ContainerSize.FT40)
        recs = self.agent.recommend_parking_slot(new_40, origin_coord=self.origin, top_k=3)

        self.assertGreater(len(recs), 0)
        best = recs[0]
        # Must recommend Tier G, NOT Tier 1!
        self.assertEqual(best.tier, 1)
        self.assertEqual(best.tier_code, "G")
        self.assertEqual(best.parking_location, "B-2-B-G")

    def test_sync_drop_locations_with_pickup_task_vacates_spot(self):
        """
        Verifies that sync_drop_locations recognizes a container whose latest task
        is PICKUP, so it does not resurrect the container from an earlier DROP task.
        """
        from engine.external_sync import SmartYardExternalSynchronizer

        sync = SmartYardExternalSynchronizer()
        records = [
            # Newer task: Container was picked up from B-1-A-G
            {
                "id": "task-2",
                "type": "PICKUP",
                "status": "COMPLETED",
                "containerNo": "C1001",
                "source": "B-1-A-G",
                "destination": "GATE"
            },
            # Older task: Container was dropped earlier at B-1-A-G
            {
                "id": "task-1",
                "type": "DROP",
                "status": "COMPLETED",
                "containerNo": "C1001",
                "destination": "B-1-A-G"
            }
        ]

        with patch.object(sync, "fetch_authenticated_json", return_value={"data": records}):
            ok, placements, msg = sync.sync_drop_locations()

        self.assertTrue(ok)
        # C1001 was picked up, so placements must be 0!
        self.assertEqual(len(placements), 0)

    def test_spot_with_active_containers_0_in_sync_drop_locations_skips_ghost_drop(self):
        """
        Verifies that when a parking spot's latest status reports active_containers == 0,
        sync_drop_locations skips creating a placement for it even if an old DROP task exists.
        """
        from engine.external_sync import SmartYardExternalSynchronizer

        sync = SmartYardExternalSynchronizer()
        records = [
            {
                "id": "task-old-drop",
                "type": "DROP",
                "status": "COMPLETED",
                "containerNo": "C2002",
                "destination": "B-1-A-G"
            }
        ]

        # Live spot master reports active_containers == 0
        spot = ParkingSpot(
            id="spot-B-1-A", name="B-1-A", bay="B", stack_number=1, row_code="A",
            active_containers=0, center=Coordinate(lat=18.9010, lon=73.0410)
        )
        nomenclature = {"B-1-A": spot}

        with patch.object(sync, "fetch_authenticated_json", return_value={"data": records}):
            ok, placements, msg = sync.sync_drop_locations(existing_spots=nomenclature)

        self.assertTrue(ok)
        # Spot is empty (active_containers == 0), so no ghost placement created!
        self.assertEqual(len(placements), 0)

    def test_state_coordinator_evicts_placements_on_vacant_spots(self):
        """
        Verifies that StateCoordinator.refresh() evicts placements from merged_placements
        if the physical spot reports active_containers == 0.
        """
        from services.state import StateCoordinator

        mock_repo = MagicMock()
        mock_sync = MagicMock()

        s = ParkingSpot(
            id="spot-vacant-1",
            name="B-1-A",
            bay="B",
            stack_number=1,
            row_code="A",
            max_tier=4,
            active_containers=0,  # Physically vacant!
            center=Coordinate(lat=18.901, lon=73.041)
        )
        mock_repo.load_parking_spots_from_postgres.return_value = [s]

        # DB or tasks API returns an old placement on this spot
        stale_placement = ContainerPlacement(
            container_number="GHOST_CONTAINER",
            size=ContainerSize.FT20,
            bay="B",
            logical_stack=1,
            row_code="A",
            tier=1,
            parking_location="B-1-A-G",
            cells=[PlacementCell(placement_id="", parking_spot_id="spot-vacant-1", tier=1)]
        )
        mock_repo.load_active_inventory_from_postgres.return_value = [stale_placement]
        mock_sync.sync_drop_locations.return_value = (True, [], "ok")
        mock_repo.load_reach_stackers_from_postgres.return_value = []
        mock_repo.load_active_task_rules_from_postgres.return_value = []

        coord = StateCoordinator(self.agent, mock_repo, mock_sync)
        status = coord.refresh(force=True)

        # Ghost placement was evicted!
        self.assertEqual(len(self.agent.placements_by_number), 0)
        self.assertEqual(len(self.agent.active_placements), 0)

    def test_cleared_tasks_database_clears_inventory_and_recommends_tier_g_not_tier_1(self):
        """
        User Requirement:
        If data is cleared from the tasks database (0 tasks returned),
        G tier data is NOT present (ground is empty).
        AI must clear any cached placements and suggest Tier G (e.g. B-1-A-G),
        NEVER Tier 1 (B-1-A-1).
        """
        from services.state import StateCoordinator

        s = ParkingSpot(
            id="spot-1",
            name="B-1-A",
            bay="B",
            stack_number=1,
            row_code="A",
            max_tier=4,
            active_containers=None,
            center=Coordinate(lat=18.901, lon=73.041),
            row_depth_index=1
        )

        # Pre-populate agent with an old cached placement at Tier G
        old_p = ContainerPlacement(
            container_number="OLD_G_CONT",
            size=ContainerSize.FT20,
            bay="B",
            logical_stack=1,
            row_code="A",
            tier=1,
            parking_location="B-1-A-G",
            cells=[PlacementCell(placement_id="", parking_spot_id="spot-1", tier=1)]
        )
        self.agent.load_spots([s])
        self.agent.load_placements([old_p])
        self.assertIn("OLD_G_CONT", self.agent.placements_by_number)

        mock_repo = MagicMock()
        mock_sync = MagicMock()
        mock_repo.load_parking_spots_from_postgres.return_value = [s]
        # Database and API return 0 tasks / 0 records (tasks were cleared from DB)
        mock_repo.load_active_inventory_from_postgres.return_value = []
        mock_sync.sync_drop_locations.return_value = (True, [], "0 tasks")
        mock_sync.sync_inventory_containers_records.return_value = (True, [], "0 records")
        mock_repo.load_reach_stackers_from_postgres.return_value = []
        mock_repo.load_active_task_rules_from_postgres.return_value = []

        coord = StateCoordinator(self.agent, mock_repo, mock_sync)
        coord.refresh(force=True)

        # Agent placements must be empty!
        self.assertEqual(len(self.agent.placements_by_number), 0)
        self.assertEqual(len(self.agent.active_placements), 0)

        # Recommendation for new container must suggest Tier G (not Tier 1)
        new_c = ContainerInfo(container_number="NEW_CONT_20", size=ContainerSize.FT20, weight_kg=15000.0)
        recs = self.agent.recommend_parking_slot(new_c, origin_coord=Coordinate(lat=18.901, lon=73.041), top_k=3)
        self.assertGreater(len(recs), 0)
        self.assertEqual(recs[0].parking_location, "B-1-A-G")
        self.assertEqual(recs[0].tier_code, "G")
        self.assertEqual(recs[0].tier, 1)

    def test_rehandle_task_in_yard_suggests_rule_designated_slot_for_hlhu8426339(self):
        """
        Verifies yard rehandle / relocation task:
        Container HLHU8426339 (40FT, source: B-2-B-2, type: IMPORT, movement: LOADED OUT, special: HEAVY LIFT (> 25 MT), task_type: Rehandle)
        Rule RL-101 (M1, category: Container Types, containerTypes: ['Import'], containerSizes: ['40 FT'], blocks: ['D'],
                     slots: {'D': ['D-1-A', 'D-11-A', 'D-13-A', 'D-15-A', 'D-17-A', 'D-19-A', 'D-21-A', 'D-3-A', 'D-5-A', 'D-7-A', 'D-9-A']})
        1. unified_container_move_planner returns recommended_slot in Block D Row A matching Rule RL-101.
        2. Top candidates are all in Block D Row A.
        3. Excludes current source spot (B-2-B-2 / B-1-B & B-3-B).
        """
        import api.server as srv
        from api.server import UnifiedContainerMoveRequest

        rule_data = {
            "id": "RL-101",
            "name": "M1",
            "category": "Container Types",
            "description": "Test 1",
            "containerTypes": ["Import"],
            "containerSizes": ["40 FT"],
            "movementCategories": [],
            "specialHandling": [],
            "blocks": ["D"],
            "slots": {
                "D": [
                    "D-1-A", "D-11-A", "D-13-A", "D-15-A", "D-17-A", "D-19-A",
                    "D-21-A", "D-3-A", "D-5-A", "D-7-A", "D-9-A"
                ]
            },
            "parkingLocations": [
                "D-1-A", "D-11-A", "D-13-A", "D-15-A", "D-17-A", "D-19-A",
                "D-21-A", "D-3-A", "D-5-A", "D-7-A", "D-9-A"
            ],
            "priority": "Medium",
            "active": True
        }
        # Add spots in Block D Row A for Rule RL-101
        test_spots = list(self.spots) + [
            ParkingSpot(name="D-1-A", bay="D", stack_number=1, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
            ParkingSpot(name="D-3-A", bay="D", stack_number=3, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
            ParkingSpot(name="D-5-A", bay="D", stack_number=5, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
            ParkingSpot(name="D-7-A", bay="D", stack_number=7, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
            ParkingSpot(name="D-9-A", bay="D", stack_number=9, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
            ParkingSpot(name="D-11-A", bay="D", stack_number=11, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
        ]
        srv.agent.load_spots(test_spots)

        rule = TaskRuleModel.from_api_dict(rule_data)
        srv.agent.load_task_rules([rule])

        # Place container HLHU8426339 at B-2-B-2
        sp_b1 = srv.agent.spots_by_nomenclature.get(("B", "B", 1))
        sp_b3 = srv.agent.spots_by_nomenclature.get(("B", "B", 3))
        if sp_b1 and sp_b3:
            srv.agent.active_placements[(sp_b1.id, 2)] = ContainerPlacement(
                container_number="HLHU8426339",
                size=ContainerSize.FT40,
                bay="B", logical_stack=2, row_code="B", tier=2,
                parking_location="B-2-B-2",
                cells=[
                    PlacementCell(placement_id="", parking_spot_id=sp_b1.id, tier=2),
                    PlacementCell(placement_id="", parking_spot_id=sp_b3.id, tier=2)
                ]
            )
            srv.agent.placements_by_number["HLHU8426339"] = srv.agent.active_placements[(sp_b1.id, 2)]

        req = UnifiedContainerMoveRequest(
            container_number="HLHU8426339",
            size=40,
            source_location="B-2-B-2",
            weight_kg=24500,
            cargo_type="DRY",
            is_reefer=False,
            requires_power=False,
            hold_type="NONE",
            top_k=3,
            task_type="Rehandle",
            container_type="IMPORT",
            movement_category="LOADED OUT",
            special_handling="HEAVY LIFT (> 25 MT)"
        )

        with patch("api.server._ensure_fresh_state"):
            resp = srv.unified_container_move_planner(req, {"sub": "test"})

        self.assertEqual(resp.status, "SUCCESS")
        self.assertIsNotNone(resp.recommended_slot)
        # Recommendation must be in Block D, Row A
        self.assertEqual(resp.recommended_slot.bay, "D")
        self.assertEqual(resp.recommended_slot.row_code, "A")
        self.assertEqual(resp.matched_rule_id, "RL-101")
        self.assertEqual(resp.matched_rule_name, "M1")
        self.assertIn("Priority Rule Match", resp.recommended_slot.explanation)

        # Ensure top candidates are all in Block D Row A
        self.assertTrue(len(resp.candidates) >= 3)
        for cand in resp.candidates[:3]:
            self.assertEqual(cand.bay, "D")
            self.assertEqual(cand.row_code, "A")
            self.assertEqual(cand.matched_rule_id, "RL-101")

        # Exclude source spot B-2-B-2
        candidate_locs = [c.parking_location for c in resp.candidates]
        self.assertNotIn("B-2-B-2", candidate_locs)
        self.assertNotIn("B-2-B-G", candidate_locs)

    def test_pickup_task_from_yard_with_zero_blockers_gives_gate_out_and_no_slot_suggestion(self):
        """
        User Requirement:
        If task_type is pick_up and source_location is a yard parking location:
        - Selected container gets NO AI parking suggestion (recommended_slot=None, candidates=[])
        - Selected container target_location is 'GATE OUT'
        - If 0 blockers on upper tiers, ready for immediate pick to GATE OUT
        """
        import api.server as srv
        from api.server import UnifiedContainerMoveRequest

        # Clear any placements on B-2-B
        sp_b1 = srv.agent.spots_by_nomenclature.get(("B", "B", 1))
        sp_b3 = srv.agent.spots_by_nomenclature.get(("B", "B", 3))
        if sp_b1 and sp_b3:
            srv.agent.active_placements[(sp_b1.id, 2)] = ContainerPlacement(
                container_number="HLHU8426339",
                size=ContainerSize.FT40,
                bay="B", logical_stack=2, row_code="B", tier=2,
                parking_location="B-2-B-2",
                cells=[
                    PlacementCell(placement_id="", parking_spot_id=sp_b1.id, tier=2),
                    PlacementCell(placement_id="", parking_spot_id=sp_b3.id, tier=2)
                ]
            )
            srv.agent.placements_by_number["HLHU8426339"] = srv.agent.active_placements[(sp_b1.id, 2)]

        req = UnifiedContainerMoveRequest(
            container_number="HLHU8426339",
            size=40,
            source_location="B-2-B-2",
            weight_kg=24500,
            cargo_type="DRY",
            is_reefer=False,
            requires_power=False,
            hold_type="NONE",
            top_k=3,
            task_type="pick_up",
            container_type="IMPORT",
            movement_category="LOADED OUT",
            special_handling="HEAVY LIFT (> 25 MT)"
        )

        with patch("api.server._ensure_fresh_state"):
            resp = srv.unified_container_move_planner(req, {"sub": "test"})

        self.assertEqual(resp.status, "SUCCESS")
        self.assertEqual(resp.mode, "PICKUP")
        self.assertEqual(resp.target_location, "GATE OUT")
        self.assertIsNone(resp.recommended_slot)
        self.assertIsNone(resp.nearest_slot)
        self.assertEqual(len(resp.candidates), 0)
        self.assertIsNone(resp.target_tier)
        self.assertIsNone(resp.target_tier_code)
        self.assertTrue(resp.can_pick_immediately)
        self.assertEqual(resp.total_blockers, 0)
        self.assertEqual(len(resp.cascading_steps), 0)
        self.assertIn("Ready for immediate pick and dispatch to GATE OUT", resp.ai_rationale)

    def test_pickup_task_from_yard_with_tier_blocker_gives_blocker_yard_suggestions_and_selected_shows_gate_out(self):
        """
        User Requirement:
        If task_type is pick_up and source_location is a yard parking location:
        - Selected container gets NO AI yard suggestion and shows target_location 'GATE OUT'
        - If there are container(s) on upper tiers of that parking location:
          Each upper tier blocker gets AI yard parking suggestion (in cascading_steps),
          while selected container continues to show GATE OUT.
        """
        import api.server as srv
        from api.server import UnifiedContainerMoveRequest

        srv.agent.load_spots(self.spots)
        srv.agent.active_placements.clear()
        srv.agent.placements_by_number.clear()

        # Set up a 20FT stack:
        # Tier G (level 1): Target container TARGET_PICK20
        # Tier 1 (level 2): Blocking container BLOCKER_TIER1
        sp_b1 = srv.agent.spots_by_nomenclature.get(("B", "A", 1))
        self.assertIsNotNone(sp_b1)

        target_c = ContainerPlacement(
            container_number="TARGET_PICK20",
            size=ContainerSize.FT20,
            bay="B", logical_stack=1, row_code="A", tier=1,
            parking_location="B-1-A-G",
            weight_kg=15000.0,
            cells=[PlacementCell(placement_id="", parking_spot_id=sp_b1.id, tier=1)]
        )
        blocker_c = ContainerPlacement(
            container_number="BLOCKER_TIER1",
            size=ContainerSize.FT20,
            bay="B", logical_stack=1, row_code="A", tier=2,
            parking_location="B-1-A-1",
            weight_kg=14000.0,
            cells=[PlacementCell(placement_id="", parking_spot_id=sp_b1.id, tier=2)]
        )
        srv.agent.active_placements[(sp_b1.id, 1)] = target_c
        srv.agent.active_placements[(sp_b1.id, 2)] = blocker_c
        srv.agent.placements_by_number["TARGET_PICK20"] = target_c
        srv.agent.placements_by_number["BLOCKER_TIER1"] = blocker_c

        req = UnifiedContainerMoveRequest(
            container_number="TARGET_PICK20",
            size=20,
            source_location="B-1-A-G",
            weight_kg=15000,
            cargo_type="DRY",
            is_reefer=False,
            requires_power=False,
            hold_type="NONE",
            top_k=3,
            task_type="pick_up"
        )

        with patch("api.server._ensure_fresh_state"):
            resp = srv.unified_container_move_planner(req, {"sub": "test"})

        self.assertEqual(resp.status, "SUCCESS")
        self.assertEqual(resp.mode, "PICKUP")
        # Selected container MUST show GATE OUT and NO yard slot recommendation
        self.assertEqual(resp.target_location, "GATE OUT")
        self.assertIsNone(resp.recommended_slot)
        self.assertIsNone(resp.nearest_slot)
        self.assertEqual(len(resp.candidates), 0)
        self.assertIsNone(resp.target_tier)
        self.assertIsNone(resp.target_tier_code)

        # Upper blocker detection
        self.assertFalse(resp.can_pick_immediately)
        self.assertEqual(resp.total_blockers, 1)
        self.assertEqual(len(resp.cascading_steps), 1)

        # Blocker on Tier 1 MUST have AI yard parking suggestions
        step1 = resp.cascading_steps[0]
        self.assertEqual(step1.blocker_container_number, "BLOCKER_TIER1")
        self.assertEqual(step1.current_location, "B-1-A-1")
        self.assertEqual(step1.current_tier, 2)
        self.assertIsNotNone(step1.recommended_buffer_slot)
        self.assertTrue(len(step1.suggested_buffer_slots) > 0)
        self.assertIn("Unstack blocker BLOCKER_TIER1", step1.instruction)

        # Selected container destination is GATE OUT in rationale
        self.assertIn("Selected container TARGET_PICK20 destination is GATE OUT", resp.ai_rationale)

    def test_pickup_task_variants_case_insensitive(self):
        """
        Verifies that 'Pick Up', 'PICKUP', 'pick-up', 'GATE_OUT' all route to pick up logic.
        """
        import api.server as srv
        from api.server import UnifiedContainerMoveRequest

        srv.agent.load_spots(self.spots)
        srv.agent.active_placements.clear()
        srv.agent.placements_by_number.clear()

        sp_b1 = srv.agent.spots_by_nomenclature.get(("B", "A", 3))
        self.assertIsNotNone(sp_b1)

        c = ContainerPlacement(
            container_number="VAR_PICK20",
            size=ContainerSize.FT20,
            bay="B", logical_stack=3, row_code="A", tier=1,
            parking_location="B-3-A-G",
            cells=[PlacementCell(placement_id="", parking_spot_id=sp_b1.id, tier=1)]
        )
        srv.agent.active_placements[(sp_b1.id, 1)] = c
        srv.agent.placements_by_number["VAR_PICK20"] = c

        variants = ["Export", "EXPORT", "export", "Pick Up", "PICKUP", "pick_up", "pick-up", "PICK", "GATE_OUT", "GATE OUT"]
        for variant in variants:
            req = UnifiedContainerMoveRequest(
                container_number="VAR_PICK20",
                size=20,
                source_location="B-3-A-G",
                task_type=variant,
                top_k=3
            )
            with patch("api.server._ensure_fresh_state"):
                resp = srv.unified_container_move_planner(req, {"sub": "test"})
            self.assertEqual(resp.status, "SUCCESS", f"Failed for variant {variant}")
            self.assertEqual(resp.target_location, "GATE OUT", f"Failed for variant {variant}")
            self.assertIsNone(resp.recommended_slot, f"Failed for variant {variant}")
            self.assertEqual(len(resp.candidates), 0, f"Failed for variant {variant}")
            self.assertTrue(resp.can_pick_immediately, f"Failed for variant {variant}")

    def test_export_task_from_yard_with_tier_blocker_gives_blocker_yard_suggestions_and_selected_shows_gate_out(self):
        """
        User Requirement:
        If task_type is Export and source_location is a yard parking location:
        - If there are containers above that container tier (e.g. MSMU7425425 at B-2-A-G with blockers):
          Only suggestions are given to the containers above it (cascading moves).
        - The container to create the task for shows its destination as GATE OUT.
        """
        import api.server as srv
        from api.server import UnifiedContainerMoveRequest

        srv.agent.load_spots(self.spots)
        srv.agent.active_placements.clear()
        srv.agent.placements_by_number.clear()

        # Set up 40FT container MSMU7425425 at B-2-A-G (Ground tier, logical stack 2)
        sp_b1 = srv.agent.spots_by_nomenclature.get(("B", "A", 1))
        sp_b3 = srv.agent.spots_by_nomenclature.get(("B", "A", 3))
        self.assertIsNotNone(sp_b1)
        self.assertIsNotNone(sp_b3)

        target_c = ContainerPlacement(
            container_number="MSMU7425425",
            size=ContainerSize.FT40,
            bay="B", logical_stack=2, row_code="A", tier=1,
            parking_location="B-2-A-G",
            weight_kg=24500.0,
            cells=[
                PlacementCell(placement_id="", parking_spot_id=sp_b1.id, tier=1),
                PlacementCell(placement_id="", parking_spot_id=sp_b3.id, tier=1)
            ]
        )
        blocker_c = ContainerPlacement(
            container_number="SEGU5046699",
            size=ContainerSize.FT40,
            bay="B", logical_stack=2, row_code="A", tier=2,
            parking_location="B-2-A-1",
            weight_kg=22000.0,
            cells=[
                PlacementCell(placement_id="", parking_spot_id=sp_b1.id, tier=2),
                PlacementCell(placement_id="", parking_spot_id=sp_b3.id, tier=2)
            ]
        )
        srv.agent.active_placements[(sp_b1.id, 1)] = target_c
        srv.agent.active_placements[(sp_b1.id, 2)] = blocker_c
        srv.agent.placements_by_number["MSMU7425425"] = target_c
        srv.agent.placements_by_number["SEGU5046699"] = blocker_c

        req = UnifiedContainerMoveRequest(
            container_number="MSMU7425425",
            size=40,
            source_location="B-2-A-G",
            task_type="Export",
            top_k=3
        )

        with patch("api.server._ensure_fresh_state"):
            resp = srv.unified_container_move_planner(req, {"sub": "test"})

        self.assertEqual(resp.status, "SUCCESS")
        self.assertEqual(resp.mode, "EXPORT")
        self.assertEqual(resp.target_location, "GATE OUT")
        self.assertIsNone(resp.recommended_slot)
        self.assertEqual(len(resp.candidates), 0)
        self.assertFalse(resp.can_pick_immediately)
        self.assertEqual(resp.total_blockers, 1)
        self.assertEqual(len(resp.cascading_steps), 1)

        # Blocker step has buffer suggestions in the yard
        step1 = resp.cascading_steps[0]
        self.assertEqual(step1.blocker_container_number, "SEGU5046699")
        self.assertEqual(step1.current_location, "B-2-A-1")
        self.assertIsNotNone(step1.recommended_buffer_slot)
        self.assertTrue(len(step1.suggested_buffer_slots) > 0)

        # Selected container destination is GATE OUT
        self.assertIn("Selected container MSMU7425425 destination is GATE OUT", resp.ai_rationale)
        self.assertIn("Export task for container MSMU7425425", resp.ai_rationale)

    def test_drop_task_gate_source_with_parking_locations_by_block(self):
        """Verifies Drop task from GATE matches rule RL-101 using parkingLocationsByBlock and suggests D-2-A-G."""
        import api.server as srv

        test_spots = list(self.spots) + [
            ParkingSpot(name="D-1-A", bay="D", stack_number=1, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
            ParkingSpot(name="D-3-A", bay="D", stack_number=3, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
            ParkingSpot(name="D-5-A", bay="D", stack_number=5, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
            ParkingSpot(name="D-7-A", bay="D", stack_number=7, row_code="A", max_tier=4,
                        center=Coordinate(lat=18.9036, lon=73.0462), row_depth_index=1),
        ]
        srv.agent.load_spots(test_spots)

        rule_data = {
            "id": "RL-101",
            "name": "M1",
            "category": "Container Types",
            "containerTypes": ["Import"],
            "containerSizes": ["40 FT"],
            "movementCategories": [],
            "specialHandling": [],
            "parkingLocationsByBlock": {
                "D": ["D-1-A", "D-3-A", "D-5-A", "D-7-A"]
            },
            "priority": "Medium",
            "active": True
        }
        rule = TaskRuleModel.from_api_dict(rule_data)
        srv.agent.load_task_rules([rule])

        req = UnifiedContainerMoveRequest(
            container_number="HLHU8426339",
            size=40,
            source_location="GATE",
            weight_kg=24500,
            cargo_type="DRY",
            is_reefer=False,
            requires_power=False,
            hold_type="NONE",
            top_k=3,
            task_type="Drop",
            container_type="IMPORT",
            movement_category="LOADED OUT",
            special_handling="HEAVY LIFT (> 25 MT)"
        )

        with patch("api.server._ensure_fresh_state"):
            resp = srv.unified_container_move_planner(req, {"sub": "test"})

        self.assertEqual(resp.status, "SUCCESS")
        self.assertIsNotNone(resp.recommended_slot)
        self.assertEqual(resp.recommended_slot.bay, "D")
        self.assertEqual(resp.recommended_slot.row_code, "A")
        self.assertEqual(resp.recommended_slot.tier, 1)
        self.assertEqual(resp.recommended_slot.tier_code, "G")
        self.assertEqual(resp.recommended_slot.parking_location, "D-2-A-G")
        self.assertEqual(resp.matched_rule_id, "RL-101")
        self.assertIn("Priority Rule Match", resp.recommended_slot.explanation)

    def test_rule_specificity_prefers_multi_criteria_match(self):
        """Verifies that a specific rule matching container_type + movement_category + special_handling
        ranks higher than a generic rule matching only container_type."""
        rule_generic = TaskRuleModel.from_api_dict({
            "id": "RL-GENERIC",
            "name": "Generic Import",
            "category": "Container Types",
            "containerTypes": ["Import"],
            "containerSizes": ["40 FT"],
            "priority": "Medium",
            "active": True,
            "parkingLocationsByBlock": {"A": ["A-1-A", "A-3-A"]}
        })

        rule_specific = TaskRuleModel.from_api_dict({
            "id": "RL-SPECIFIC",
            "name": "Heavy Import Loaded Out",
            "category": "Special Handling",
            "containerTypes": ["Import"],
            "containerSizes": ["40 FT"],
            "movementCategories": ["LOADED OUT"],
            "specialHandling": ["HEAVY LIFT (> 25 MT)"],
            "priority": "Medium",
            "active": True,
            "parkingLocationsByBlock": {"D": ["D-1-A", "D-3-A"]}
        })

        matched = RuleEvaluator.match_rules(
            [rule_generic, rule_specific],
            container_type="IMPORT",
            movement_category="LOADED OUT",
            special_handling="HEAVY LIFT (> 25 MT)",
            container_size=40,
            weight_kg=24500
        )
        self.assertEqual(len(matched), 2)
        # Specific rule must rank FIRST due to higher specificity score
        self.assertEqual(matched[0].id, "RL-SPECIFIC")
        self.assertEqual(matched[1].id, "RL-GENERIC")

    def test_20ft_import_without_matching_rule_suggests_nearest_blank_slot_towards_gate(self):
        """Verifies that an incoming 20FT container from GATE with no matching rule selects the nearest blank ground slot
        towards the gate (e.g. B-1-A-G) rather than faraway stacks like F-9."""
        c_info = ContainerInfo(
            container_number="TEST20FT_GATE",
            size=ContainerSize.FT20,
            weight_kg=18000.0,
            cargo_type=CargoType.DRY,
            container_type="Import",
            movement_category="",
            special_handling=""
        )

        self.agent.load_task_rules([])
        recs = self.agent.recommend_parking_slot(c_info, origin_coord=self.origin, top_k=3)

        self.assertTrue(len(recs) > 0)
        best = recs[0]
        # Must recommend nearest ground slot towards origin in Bay B (Stack 1)
        self.assertEqual(best.bay, "B")
        self.assertEqual(best.logical_stack, 1)
        self.assertEqual(best.tier, 1)
        self.assertEqual(best.tier_code, "G")
        self.assertEqual(best.parking_location, "B-1-A-G")
        self.assertNotIn("F-9", best.parking_location)

    def test_occupied_g_tier_suggests_tier_1_not_tier_g_for_20ft(self):
        """
        User Issue: Spot already has a container in G tier (active_containers == 1).
        AI MUST suggest Tier 1 (level 2 / '1' suffix, e.g. B-1-A-1), NEVER Tier G!
        """
        spot = ParkingSpot(
            id="B-1-A",
            name="B-1-A",
            bay="B",
            stack_number=1,
            row_code="A",
            max_tier=4,
            active_containers=1,  # Ground Tier G is OCCUPIED!
            center=Coordinate(lat=18.9010, lon=73.0410),
            row_depth_index=1
        )
        self.agent.load_spots([spot])
        self.agent.load_task_rules([])

        new_cont = ContainerInfo(container_number="NEW_20FT_ABOVE_G", size=ContainerSize.FT20, weight_kg=15000.0)
        recs = self.agent.recommend_parking_slot(new_cont, origin_coord=self.origin, top_k=3)

        self.assertGreater(len(recs), 0)
        best = recs[0]
        # Must recommend Tier 1 (Level 2 / tier_code '1'), NOT Tier G!
        self.assertEqual(best.tier, 2)
        self.assertEqual(best.tier_code, "1")
        self.assertEqual(best.parking_location, "B-1-A-1")
        self.assertIn("Priority Vertical Completion", best.explanation)

    def test_occupied_g_tier_suggests_tier_1_not_tier_g_for_40ft(self):
        """
        User Issue: 40FT pair already has a container in G tier (active_containers == 1 on both physical spots).
        AI MUST suggest Tier 1 (level 2 / '1' suffix, e.g. B-2-B-1), NEVER Tier G (B-2-B-G)!
        """
        s1 = ParkingSpot(
            id="B-1-B", name="B-1-B", bay="B", stack_number=1, row_code="B", max_tier=4,
            active_containers=1, center=Coordinate(lat=18.9020, lon=73.0420), row_depth_index=2
        )
        s2 = ParkingSpot(
            id="B-3-B", name="B-3-B", bay="B", stack_number=3, row_code="B", max_tier=4,
            active_containers=1, center=Coordinate(lat=18.9022, lon=73.0422), row_depth_index=2
        )
        self.agent.load_spots([s1, s2])
        self.agent.load_task_rules([])

        new_40 = ContainerInfo(container_number="NEW_40FT_ABOVE_G", size=ContainerSize.FT40, weight_kg=22000.0)
        recs = self.agent.recommend_parking_slot(new_40, origin_coord=self.origin, top_k=3)

        self.assertGreater(len(recs), 0)
        best = recs[0]
        # Must recommend Tier 1 (Level 2 / tier_code '1'), NOT Tier G!
        self.assertEqual(best.tier, 2)
        self.assertEqual(best.tier_code, "1")
        self.assertEqual(best.parking_location, "B-2-B-1")
        self.assertIn("Priority Vertical Completion", best.explanation)

    def test_vertical_completion_prioritizes_tier_1_over_opening_new_ground_slot(self):
        """
        Operational Rule: Complete started stack (Tier 1 on occupied spot)
        before opening brand new ground slot on vacant spot.
        """
        s_occupied = ParkingSpot(
            id="B-1-A", name="B-1-A", bay="B", stack_number=1, row_code="A", max_tier=4,
            active_containers=1, center=Coordinate(lat=18.9010, lon=73.0410), row_depth_index=1
        )
        s_vacant = ParkingSpot(
            id="B-3-A", name="B-3-A", bay="B", stack_number=3, row_code="A", max_tier=4,
            active_containers=0, center=Coordinate(lat=18.9012, lon=73.0412), row_depth_index=1
        )
        self.agent.load_spots([s_occupied, s_vacant])
        self.agent.load_task_rules([])

        c_info = ContainerInfo(container_number="CONT_VERTICAL_TEST", size=ContainerSize.FT20, weight_kg=16000.0)
        recs = self.agent.recommend_parking_slot(c_info, origin_coord=self.origin, top_k=3)

        self.assertGreater(len(recs), 0)
        best = recs[0]
        # Best recommendation MUST be Tier 1 on the occupied stack (B-1-A-1)
        self.assertEqual(best.parking_location, "B-1-A-1")
        self.assertEqual(best.tier, 2)
        self.assertEqual(best.tier_code, "1")
        self.assertIn("Priority Vertical Completion", best.explanation)

    def test_no_rule_strictly_enforces_h03_hold_and_driveway_gap(self):
        """
        When no rule matches, pure AI must strictly enforce Hard Constraints (H01-H22)
        and live yard geometry rules (gap exclusions).
        """
        # H03 test: active hold
        c_hold = ContainerInfo(
            container_number="HOLD_CONT",
            size=ContainerSize.FT20,
            hold_type=HoldType.CUSTOMS,
            weight_kg=15000.0
        )
        spot = ParkingSpot(
            id="B-1-A", name="B-1-A", bay="B", stack_number=1, row_code="A", max_tier=4,
            active_containers=0, center=Coordinate(lat=18.9010, lon=73.0410)
        )
        self.agent.load_spots([spot])
        recs = self.agent.recommend_parking_slot(c_hold, origin_coord=self.origin, top_k=3)
        # Regular stack must reject container with CUSTOMS hold (H03)
        self.assertEqual(len(recs), 0)

    def test_canonical_container_types_matching(self):
        """Validates that all 8 business canonical container types match rules correctly."""
        from engine.rule_evaluator import (
            CANONICAL_CONTAINER_TYPES, canonicalize_container_type, TaskRuleModel, RuleEvaluator,
        )
        expected_types = [
            "Import", "Export", "Bond", "Domestic", "Empty", "Buffer", "Transhipment", "Auction"
        ]
        self.assertEqual(CANONICAL_CONTAINER_TYPES, expected_types)

        for c_type in expected_types:
            # Test direct, lower case, upper case canonicalization
            self.assertEqual(canonicalize_container_type(c_type), c_type)
            self.assertEqual(canonicalize_container_type(c_type.lower()), c_type)
            self.assertEqual(canonicalize_container_type(c_type.upper()), c_type)

            # Test rule matching
            rule = TaskRuleModel(
                id=f"RULE-{c_type}",
                name=f"{c_type} Zone",
                container_types=[c_type],
                active=True,
                blocks=["D"]
            )
            matched = RuleEvaluator.match_rules([rule], container_type=c_type.lower())
            self.assertEqual(len(matched), 1, f"Failed matching container type {c_type}")
            self.assertEqual(matched[0].id, f"RULE-{c_type}")

    def test_canonical_movement_categories_matching(self):
        """Validates that all 13 business canonical movement categories match rules correctly."""
        from engine.rule_evaluator import (
            CANONICAL_MOVEMENT_CATEGORIES, canonicalize_movement_category, TaskRuleModel, RuleEvaluator,
        )
        expected_categories = [
            'Loaded In', 'Loaded Out', 'Empty In', 'Empty Out', 'CFS Movement', 'Party Movement',
            'Port Movement', 'Factory Stuffing', 'Dock Stuffing', 'Factory Destuffing', 'CFS Destuffing',
            'Rail Movement', 'Internal Shifting'
        ]
        self.assertEqual(CANONICAL_MOVEMENT_CATEGORIES, expected_categories)

        for m_cat in expected_categories:
            # Test direct, lower case, uppercase
            self.assertEqual(canonicalize_movement_category(m_cat), m_cat)
            self.assertEqual(canonicalize_movement_category(m_cat.lower()), m_cat)
            self.assertEqual(canonicalize_movement_category(m_cat.upper()), m_cat)

            # Test rule matching
            rule = TaskRuleModel(
                id=f"RULE-{m_cat}",
                name=f"{m_cat} Area",
                movement_categories=[m_cat],
                active=True,
                blocks=["B"]
            )
            matched = RuleEvaluator.match_rules([rule], movement_category=m_cat.lower())
            self.assertEqual(len(matched), 1, f"Failed matching movement category {m_cat}")
            self.assertEqual(matched[0].id, f"RULE-{m_cat}")

    def test_canonical_special_handling_matching(self):
        """Validates that all 12 business canonical special handling types match rules correctly."""
        from engine.rule_evaluator import (
            CANONICAL_SPECIAL_HANDLING, canonicalize_special_handling, TaskRuleModel, RuleEvaluator,
        )
        expected_handling = [
            'Reefer Plug-In & Monitoring', 'Pre-Trip Inspection (PTI)', 'Over-Dimensional Cargo (ODC)',
            'Heavy Lift (> 25 MT)', 'Lashing, Choking & Securing', 'Tarpaulin Covering & Lashing',
            'Fumigation & De-Fumigation', 'Seal Cutting / Resealing', 'Weighment & VGM Certification',
            'Joint Customs/Insurance Survey', 'Container Washing & Cleaning', 'Scrap Radiation Scanning'
        ]
        self.assertEqual(CANONICAL_SPECIAL_HANDLING, expected_handling)

        for s_hand in expected_handling:
            # Test direct, lower case, uppercase
            self.assertEqual(canonicalize_special_handling(s_hand), s_hand)
            self.assertEqual(canonicalize_special_handling(s_hand.lower()), s_hand)
            self.assertEqual(canonicalize_special_handling(s_hand.upper()), s_hand)

            # Test rule matching
            rule = TaskRuleModel(
                id=f"RULE-{s_hand[:10]}",
                name=f"{s_hand} Zone",
                special_handling=[s_hand],
                active=True,
                blocks=["D"]
            )
            matched = RuleEvaluator.match_rules([rule], special_handling=s_hand.lower())
            self.assertEqual(len(matched), 1, f"Failed matching special handling {s_hand}")

    def test_end_to_end_canonical_rules_allocation(self):
        """End-to-end allocation test using canonical values for HLHU8426339 container."""
        from engine.rule_evaluator import TaskRuleModel
        d1 = ParkingSpot(name="D-1-A", bay="D", stack_number=1, row_code="A", max_tier=4,
                         center=Coordinate(lat=18.9030, lon=73.0460), row_depth_index=1)
        d3 = ParkingSpot(name="D-3-A", bay="D", stack_number=3, row_code="A", max_tier=4,
                         center=Coordinate(lat=18.9032, lon=73.0460), row_depth_index=1)
        self.agent.load_spots(self.spots + [d1, d3])

        rule = TaskRuleModel.from_api_dict({
            "id": "RL-101",
            "name": "Heavy Import Loaded Out",
            "category": "Container Types",
            "containerTypes": ["Import"],
            "containerSizes": ["40 FT"],
            "movementCategories": ["Loaded Out"],
            "specialHandling": ["Heavy Lift (> 25 MT)"],
            "blocks": ["D"],
            "parkingLocations": ["D-1-A", "D-3-A"],
            "parkingLocationsByBlock": {"D": ["D-1-A", "D-3-A"]},
            "priority": "High",
            "active": True
        })
        self.agent.load_task_rules([rule])

        # Incoming container with upper-case input
        c_info = ContainerInfo(
            container_number="HLHU8426339",
            size=ContainerSize.FT40,
            weight_kg=26000.0,
            cargo_type=CargoType.DRY,
            container_type="IMPORT",
            movement_category="LOADED OUT",
            special_handling="HEAVY LIFT (> 25 MT)"
        )
        recs = self.agent.recommend_parking_slot(c_info, origin_coord=self.origin, top_k=3)
        self.assertGreater(len(recs), 0)
        best = recs[0]
        # Must match rule RL-101 and designate D-2-A-G (spanning odd physical spots D-1-A and D-3-A)
        self.assertEqual(best.bay, "D")
        self.assertEqual(best.matched_rule_id, "RL-101")
        self.assertEqual(best.parking_location, "D-2-A-G")
        self.assertIn("Priority Rule Match", best.explanation)


    def test_rule_for_another_type_does_not_match_import_container(self):
        """
        User Issue: Rule is set for Block D with containerTypes: ['Export'].
        Incoming container has container_type: 'Import'.
        The rule MUST NOT match, Block D must NOT get rule bonuses, and allocation
        must dynamically choose the optimal location based on the cost model.
        """
        from engine.rule_evaluator import TaskRuleModel
        d1 = ParkingSpot(name="D-1-A", bay="D", stack_number=1, row_code="A", max_tier=4,
                         center=Coordinate(lat=18.9030, lon=73.0460), row_depth_index=1)
        d3 = ParkingSpot(name="D-3-A", bay="D", stack_number=3, row_code="A", max_tier=4,
                         center=Coordinate(lat=18.9032, lon=73.0460), row_depth_index=1)
        self.agent.load_spots(self.spots + [d1, d3])

        export_rule = TaskRuleModel.from_api_dict({
            "id": "RL-EXPORT-D",
            "name": "Export Only Block D",
            "category": "Container Types",
            "containerTypes": ["Export"],
            "blocks": ["D"],
            "parkingLocations": ["D-1-A", "D-3-A"],
            "priority": "High",
            "active": True
        })
        self.agent.load_task_rules([export_rule])

        # Test RuleEvaluator directly
        matched = RuleEvaluator.match_rules([export_rule], container_type="Import", movement_category="Loaded Out")
        self.assertEqual(len(matched), 0, "Export rule must NOT match Import container!")

        # Test Allocation: Import container must NOT be forced into Block D by rule
        c_import = ContainerInfo(
            container_number="IMPORT_CONT_1",
            size=ContainerSize.FT20,
            weight_kg=18000.0,
            container_type="Import",
            movement_category="Loaded Out"
        )
        recs = self.agent.recommend_parking_slot(c_import, origin_coord=self.origin, top_k=3)
        self.assertGreater(len(recs), 0)
        best = recs[0]
        # Best recommendation must NOT carry the export rule
        self.assertIsNone(best.matched_rule_id)
        # Should allocate dynamically to Bay B (which is nearest to origin)
        self.assertEqual(best.bay, "B")

    def test_movement_category_mismatch_disqualifies_rule(self):
        """
        Rule specifies movementCategories: ['Factory Stuffing'].
        Container has movement_category: 'Loaded Out'.
        Rule must be disqualified.
        """
        from engine.rule_evaluator import TaskRuleModel
        rule = TaskRuleModel.from_api_dict({
            "id": "RL-STUFFING",
            "name": "Factory Stuffing Zone",
            "category": "Movement Categories",
            "movementCategories": ["Factory Stuffing"],
            "blocks": ["D"],
            "active": True
        })
        matched = RuleEvaluator.match_rules([rule], container_type="Import", movement_category="Loaded Out")
        self.assertEqual(len(matched), 0)

    def test_special_handling_mismatch_disqualifies_rule(self):
        """
        Rule specifies specialHandling: ['Reefer Plug-In & Monitoring'].
        Container is DRY with special_handling: 'Heavy Lift (> 25 MT)'.
        Rule must be disqualified.
        """
        from engine.rule_evaluator import TaskRuleModel
        rule = TaskRuleModel.from_api_dict({
            "id": "RL-REEFER",
            "name": "Reefer Zone",
            "category": "Special Handling",
            "specialHandling": ["Reefer Plug-In & Monitoring"],
            "blocks": ["H"],
            "active": True
        })
        matched = RuleEvaluator.match_rules(
            [rule],
            container_type="Import",
            special_handling="Heavy Lift (> 25 MT)",
            is_reefer=False,
            cargo_type="DRY"
        )
        self.assertEqual(len(matched), 0)

    def test_state_coordinator_clears_rules_cache_when_api_returns_empty_rules(self):
        """
        Verifies that when YardOps API returns empty rules list [],
        StateCoordinator clears the agent's task_rules so stale rules do not persist.
        """
        from engine.rule_evaluator import TaskRuleModel
        from services.state import StateCoordinator
        from unittest.mock import MagicMock

        # Preload agent with an old rule
        old_rule = TaskRuleModel(id="OLD-1", name="Old Rule", blocks=["D"], active=True)
        self.agent.load_task_rules([old_rule])
        self.assertEqual(len(self.agent.task_rules), 1)

        mock_repo = MagicMock()
        mock_repo.load_parking_spots_from_postgres.return_value = self.spots
        mock_repo.load_active_inventory_from_postgres.return_value = []
        mock_repo.load_reach_stackers_from_postgres.return_value = []
        mock_repo.load_active_task_rules_from_postgres.side_effect = Exception("DB unavailable")

        mock_sync = MagicMock()
        # API returns ok=True, but empty rules []
        mock_sync.sync_task_rules.return_value = (True, [], "No active rules")

        coordinator = StateCoordinator(self.agent, mock_repo, mock_sync)
        coordinator.refresh(force=True)

        # Agent task rules must now be cleared!
        self.assertEqual(len(self.agent.task_rules), 0)

    def test_inbound_from_gate_allocates_nearest_bay_b_not_far_block_d_when_no_rules_match(self):
        """
        User Requirement: When no rule is set for Import container,
        allocation MUST consider the source location (GATE) and give the best,
        nearest parking location from the source location (e.g. Bay B, < 25m),
        and MUST NOT default to Block D (which is > 70m away).
        """
        # Create surveyed spots: Bay B near gate (~18m), Block D far away (~75m)
        b1 = ParkingSpot(name="B-1-B", bay="B", stack_number=1, row_code="B", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9038, lon=73.0467), row_depth_index=1)
        b3 = ParkingSpot(name="B-3-B", bay="B", stack_number=3, row_code="B", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9037, lon=73.0467), row_depth_index=1)
        d13 = ParkingSpot(name="D-13-J", bay="D", stack_number=13, row_code="J", max_tier=4,
                          active_containers=1, center=Coordinate(lat=18.9033, lon=73.0465), row_depth_index=2)
        d15 = ParkingSpot(name="D-15-J", bay="D", stack_number=15, row_code="J", max_tier=4,
                          active_containers=1, center=Coordinate(lat=18.9032, lon=73.0465), row_depth_index=2)
        self.agent.load_spots([b1, b3, d13, d15])
        self.agent.load_task_rules([])

        gate_coord = Coordinate(lat=18.903941, lon=73.046647)
        c_40 = ContainerInfo(
            container_number="HLHU8426339",
            size=ContainerSize.FT40,
            weight_kg=24500.0,
            container_type="Import",
            movement_category="Loaded Out",
            source_location="GATE"
        )
        recs = self.agent.recommend_parking_slot(c_40, origin_coord=gate_coord, top_k=3)
        self.assertGreater(len(recs), 0)
        best = recs[0]
        # Must recommend Bay B (18m from Gate), NOT Block D (75m from Gate)!
        self.assertEqual(best.bay, "B")
        self.assertEqual(best.parking_location, "B-2-B-G")
        self.assertLess(best.distance_meters, 25.0)

    def test_unassigned_task_destination_is_not_suggested_for_20ft(self):
        """
        User Requirement: Do not suggest task of destination whose status is UNASSIGNED.
        When a drop task targeting B-1-A-G has status UNASSIGNED, AI must NOT suggest B-1-A-G
        for a new container move, even though active_containers == 0.
        """
        from engine.external_sync import SmartYardExternalSynchronizer
        from services.state import StateCoordinator

        sync = SmartYardExternalSynchronizer()
        records = [
            {
                "id": "TSK-001004",
                "type": "DROP",
                "status": "UNASSIGNED",
                "containerNo": "TLLU8233200",
                "destination": "B-1-A-G",
                "containerSize": "20 FT"
            }
        ]

        b1 = ParkingSpot(id="spot-B-1-A", name="B-1-A", bay="B", stack_number=1, row_code="A", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9010, lon=73.0410))
        b3 = ParkingSpot(id="spot-B-3-A", name="B-3-A", bay="B", stack_number=3, row_code="A", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9012, lon=73.0412))
        nomenclature = {"B-1-A": b1, "B-3-A": b3}

        mock_repo = MagicMock()
        mock_repo.load_parking_spots_from_postgres.return_value = [b1, b3]
        mock_repo.load_active_inventory_from_postgres.return_value = []
        mock_repo.load_reach_stackers_from_postgres.return_value = []
        mock_repo.load_active_task_rules_from_postgres.return_value = []

        coord = StateCoordinator(self.agent, mock_repo, sync)
        with patch.object(sync, "fetch_authenticated_json", return_value={"data": records}):
            ok, placements, msg = sync.sync_drop_locations(existing_spots=nomenclature)
            self.assertTrue(ok)
            # Unassigned task must NOT be skipped
            self.assertEqual(len(placements), 1)
            self.assertTrue(placements[0].is_reservation)
            self.assertEqual(placements[0].task_status, "UNASSIGNED")
            self.assertEqual(len(sync.last_reservations), 1)
            coord.refresh(force=True)

        # The reservation must be active in the agent
        self.assertEqual(len(self.agent.reservations), 1)
        self.assertEqual(self.agent.reservations[0].parking_location, "B-1-A-G")

        # Now evaluate recommendation for a new 20FT container
        new_c = ContainerInfo(
            container_number="NEW20FT",
            size=ContainerSize.FT20,
            weight_kg=18000.0,
            container_type="Import",
            source_location="GATE"
        )
        recs = self.agent.recommend_parking_slot(new_c, origin_coord=self.origin, top_k=3, target_bay="B")
        self.assertGreater(len(recs), 0)
        # B-1-A-G must NOT be suggested anywhere in candidates!
        rec_locs = [r.parking_location for r in recs]
        self.assertNotIn("B-1-A-G", rec_locs)
        # It must suggest the other vacant spot B-3-A-G
        self.assertEqual(recs[0].parking_location, "B-3-A-G")

    def test_unassigned_task_destination_is_not_suggested_for_40ft(self):
        """
        User Requirement: Do not suggest task of destination whose status is UNASSIGNED.
        When a 40FT task has destination B-2-A-G (spans B-1-A and B-3-A) and status UNASSIGNED,
        AI must NOT suggest B-2-A-G for a new 40FT container.
        """
        from engine.external_sync import SmartYardExternalSynchronizer
        from services.state import StateCoordinator

        sync = SmartYardExternalSynchronizer()
        records = [
            {
                "id": "TSK-001005",
                "type": "DROP",
                "status": "UNASSIGNED",
                "containerNo": "MRKU6378141",
                "destination": "B-2-A-G",
                "containerSize": "40 FT"
            }
        ]

        b1 = ParkingSpot(id="spot-B-1-A", name="B-1-A", bay="B", stack_number=1, row_code="A", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9010, lon=73.0410))
        b3 = ParkingSpot(id="spot-B-3-A", name="B-3-A", bay="B", stack_number=3, row_code="A", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9012, lon=73.0412))
        b5 = ParkingSpot(id="spot-B-5-A", name="B-5-A", bay="B", stack_number=5, row_code="A", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9014, lon=73.0414))
        b7 = ParkingSpot(id="spot-B-7-A", name="B-7-A", bay="B", stack_number=7, row_code="A", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9016, lon=73.0416))
        nomenclature = {"B-1-A": b1, "B-3-A": b3, "B-5-A": b5, "B-7-A": b7}

        mock_repo = MagicMock()
        mock_repo.load_parking_spots_from_postgres.return_value = [b1, b3, b5, b7]
        mock_repo.load_active_inventory_from_postgres.return_value = []
        mock_repo.load_reach_stackers_from_postgres.return_value = []
        mock_repo.load_active_task_rules_from_postgres.return_value = []

        coord = StateCoordinator(self.agent, mock_repo, sync)
        with patch.object(sync, "fetch_authenticated_json", return_value={"data": records}):
            ok, placements, msg = sync.sync_drop_locations(existing_spots=nomenclature)
            self.assertTrue(ok)
            self.assertEqual(len(placements), 1)
            self.assertEqual(len(sync.last_reservations), 1)
            coord.refresh(force=True)

        new_40 = ContainerInfo(
            container_number="NEW40FT",
            size=ContainerSize.FT40,
            weight_kg=24000.0,
            container_type="Import",
            source_location="GATE"
        )
        recs = self.agent.recommend_parking_slot(new_40, origin_coord=self.origin, top_k=3, target_bay="B")
        self.assertGreater(len(recs), 0)
        rec_locs = [r.parking_location for r in recs]
        # B-2-A-G must NOT be suggested!
        self.assertNotIn("B-2-A-G", rec_locs)
        # B-6-A-G (spans B-5-A and B-7-A) is suggested instead!
        self.assertEqual(recs[0].parking_location, "B-6-A-G")

        # Also verify 20FT container cannot take either B-1-A or B-3-A
        c20 = ContainerInfo(container_number="C20", size=ContainerSize.FT20, weight_kg=18000.0, source_location="GATE")
        recs_20 = self.agent.recommend_parking_slot(c20, origin_coord=self.origin, top_k=5, target_bay="B")
        rec_locs_20 = [r.parking_location for r in recs_20]
        self.assertNotIn("B-1-A-G", rec_locs_20)
        self.assertNotIn("B-3-A-G", rec_locs_20)

    def test_unassigned_task_on_upper_tier_is_not_suggested(self):
        """
        When an unassigned task is planned for Tier 1 / Tier 2 on an occupied ground spot,
        that target tier must not be suggested to another container move.
        """
        from engine.models import SlotReservation

        b1 = ParkingSpot(id="spot-B-1-A", name="B-1-A", bay="B", stack_number=1, row_code="A", max_tier=4,
                         active_containers=1, center=Coordinate(lat=18.9010, lon=73.0410))
        b3 = ParkingSpot(id="spot-B-3-A", name="B-3-A", bay="B", stack_number=3, row_code="A", max_tier=4,
                         active_containers=1, center=Coordinate(lat=18.9012, lon=73.0412))
        self.agent.load_spots([b1, b3])

        # Underlying containers at Tier G (tier 1)
        p1 = ContainerPlacement(container_number="G1", size=ContainerSize.FT20, bay="B", logical_stack=1,
                                row_code="A", tier=1, parking_location="B-1-A-G",
                                cells=[PlacementCell(placement_id="", parking_spot_id=b1.id, tier=1)])
        p2 = ContainerPlacement(container_number="G2", size=ContainerSize.FT20, bay="B", logical_stack=3,
                                row_code="A", tier=1, parking_location="B-3-A-G",
                                cells=[PlacementCell(placement_id="", parking_spot_id=b3.id, tier=1)])
        self.agent.load_placements([p1, p2])

        # An unassigned task is planned for B-2-A-1 (which is internal tier 2)
        res = SlotReservation(
            reservation_id="task-MRKU6378141-2",
            recommendation_id="TSK-001005",
            parking_location="B-2-A-1",
            tier=2,
            physical_spot_ids=[b1.id, b3.id],
            container_number="MRKU6378141",
            size=ContainerSize.FT40,
            expires_at=datetime.now(timezone.utc) + timedelta(days=7)
        )
        self.agent.load_reservations([res])

        new_40 = ContainerInfo(container_number="INCOMING40", size=ContainerSize.FT40, weight_kg=22000.0, source_location="GATE")
        recs = self.agent.recommend_parking_slot(new_40, origin_coord=self.origin, top_k=3, target_bay="B")
        # B-2-A-1 is reserved for the unassigned task, so it must not be suggested!
        rec_locs = [r.parking_location for r in recs]
        self.assertNotIn("B-2-A-1", rec_locs)

    def test_sync_inventory_containers_records_populates_placements_and_blocks_suggestions(self):
        """
        Verifies that Gate inventory containers records from:
        https://api.smartyard.prosperinfotech.com/gate/api/v1/inventory/containers/records?page=1&pageSize=100&status=All&yardStatus=In%20Yard&includeNullYardLocation=false&sort=date_desc
        are recognized as occupied physical locations and are NEVER suggested by AI.
        """
        from engine.external_sync import SmartYardExternalSynchronizer
        from services.state import StateCoordinator

        sync = SmartYardExternalSynchronizer()
        inv_records = [
            {
                "id": "1",
                "containerNo": "SEGU5046699",
                "sizeType": "40",
                "cargoType": "Import",
                "status": "Import",
                "currentLocation": "B-2-A-1",
                "yardSlot": {"block": "B", "row": "2", "bay": "A", "tier": "1"},
                "yardStatus": "In Yard",
                "grossWeightKg": 24500
            },
            {
                "id": "2",
                "containerNo": "MSMU7425425",
                "sizeType": "40",
                "cargoType": "Import",
                "status": "Import",
                "currentLocation": "B-2-A-G",
                "yardSlot": {"block": "B", "row": "2", "bay": "A", "tier": "G"},
                "yardStatus": "In Yard",
                "grossWeightKg": 24500
            },
            {
                "id": "2b",
                "containerNo": "MRKU6378141",
                "sizeType": "40",
                "cargoType": "Import",
                "status": "Import",
                "currentLocation": "B-2-A-2",
                "yardSlot": {"block": "B", "row": "2", "bay": "A", "tier": "2"},
                "yardStatus": "In Yard",
                "grossWeightKg": 24500
            },
            {
                "id": "3",
                "containerNo": "TLLU8233200",
                "sizeType": "20",
                "cargoType": "Import",
                "status": "Import",
                "currentLocation": "B-1-B-G",
                "yardSlot": {"block": "B", "row": "1", "bay": "B", "tier": "G"},
                "yardStatus": "In Yard",
                "grossWeightKg": 24500
            }
        ]

        b1 = ParkingSpot(id="spot-B-1-A", name="B-1-A", bay="B", stack_number=1, row_code="A", max_tier=3,
                         active_containers=2, center=Coordinate(lat=18.9010, lon=73.0410))
        b3 = ParkingSpot(id="spot-B-3-A", name="B-3-A", bay="B", stack_number=3, row_code="A", max_tier=3,
                         active_containers=2, center=Coordinate(lat=18.9012, lon=73.0412))
        b1_b = ParkingSpot(id="spot-B-1-B", name="B-1-B", bay="B", stack_number=1, row_code="B", max_tier=4,
                           active_containers=1, center=Coordinate(lat=18.9020, lon=73.0420))
        b3_b = ParkingSpot(id="spot-B-3-B", name="B-3-B", bay="B", stack_number=3, row_code="B", max_tier=4,
                           active_containers=0, center=Coordinate(lat=18.9022, lon=73.0422))
        b5 = ParkingSpot(id="spot-B-5-A", name="B-5-A", bay="B", stack_number=5, row_code="A", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9014, lon=73.0414))
        b7 = ParkingSpot(id="spot-B-7-A", name="B-7-A", bay="B", stack_number=7, row_code="A", max_tier=4,
                         active_containers=0, center=Coordinate(lat=18.9016, lon=73.0416))
        nomenclature = {"B-1-A": b1, "B-3-A": b3, "B-1-B": b1_b, "B-3-B": b3_b, "B-5-A": b5, "B-7-A": b7}

        mock_repo = MagicMock()
        mock_repo.load_parking_spots_from_postgres.return_value = [b1, b3, b1_b, b3_b, b5, b7]
        mock_repo.load_active_inventory_from_postgres.return_value = []
        mock_repo.load_reach_stackers_from_postgres.return_value = []
        mock_repo.load_active_task_rules_from_postgres.return_value = []

        coord = StateCoordinator(self.agent, mock_repo, sync)

        def mock_fetch(url, *args, **kwargs):
            if "inventory/containers/records" in url:
                return {"items": inv_records, "total": len(inv_records)}
            elif "tasks" in url:
                return {"items": [], "total": 0}
            return {"items": [], "total": 0}

        with patch.object(sync, "fetch_authenticated_json", side_effect=mock_fetch):
            ok_inv, placements, msg = sync.sync_inventory_containers_records(existing_spots=nomenclature)
            self.assertTrue(ok_inv)
            self.assertEqual(len(placements), 4)
            coord.refresh(force=True)

        # Inventory must be loaded in agent
        self.assertIn("SEGU5046699", self.agent.placements_by_number)
        self.assertIn("MSMU7425425", self.agent.placements_by_number)
        self.assertIn("MRKU6378141", self.agent.placements_by_number)
        self.assertIn("TLLU8233200", self.agent.placements_by_number)

        # 40FT recommendation must NOT suggest B-2-A-G, B-2-A-1, or B-2-A-2
        new_40 = ContainerInfo(container_number="INCOMING40", size=ContainerSize.FT40, weight_kg=24000.0, source_location="GATE")
        recs_40 = self.agent.recommend_parking_slot(new_40, origin_coord=self.origin, top_k=5, target_bay="B")
        self.assertGreater(len(recs_40), 0)
        rec_40_locs = [r.parking_location for r in recs_40]
        self.assertNotIn("B-2-A-G", rec_40_locs)
        self.assertNotIn("B-2-A-1", rec_40_locs)
        self.assertNotIn("B-2-A-2", rec_40_locs)
        # B-6-A-G (spans B-5-A and B-7-A) must be suggested instead
        self.assertEqual(recs_40[0].parking_location, "B-6-A-G")

        # 20FT recommendation must NOT suggest B-1-B-G
        new_20 = ContainerInfo(container_number="INCOMING20", size=ContainerSize.FT20, weight_kg=18000.0, source_location="GATE")
        recs_20 = self.agent.recommend_parking_slot(new_20, origin_coord=self.origin, top_k=5, target_bay="B")
        self.assertGreater(len(recs_20), 0)
        rec_20_locs = [r.parking_location for r in recs_20]
        self.assertNotIn("B-1-B-G", rec_20_locs)
        self.assertNotIn("B-3-B-G", rec_20_locs)

    def test_h14_pocketed_ground_slot_disqualified_when_front_row_occupied(self):
        """H14 must disqualify B-3-B-G when front row B-2-A (Row A) has ground container."""
        b1_a = ParkingSpot(id="spot-B-1-A", name="B-1-A", bay="B", stack_number=1, row_code="A", max_tier=4,
                           active_containers=1, center=Coordinate(lat=18.9010, lon=73.0410))
        b3_a = ParkingSpot(id="spot-B-3-A", name="B-3-A", bay="B", stack_number=3, row_code="A", max_tier=4,
                           active_containers=1, center=Coordinate(lat=18.9012, lon=73.0412))
        b3_b = ParkingSpot(id="spot-B-3-B", name="B-3-B", bay="B", stack_number=3, row_code="B", max_tier=4,
                           active_containers=0, center=Coordinate(lat=18.9022, lon=73.0422))
        spots_dict = {
            ("B", "A", 1): b1_a,
            ("B", "A", 3): b3_a,
            ("B", "B", 3): b3_b,
        }
        # Place container in B-2-A-G (spans B-1-A and B-3-A at tier 0)
        p_front = ContainerPlacement(
            container_number="FRONT40",
            size=ContainerSize.FT40,
            bay="B",
            logical_stack=2,
            row_code="A",
            tier=0,
            parking_location="B-2-A-G",
            cells=[
                PlacementCell(placement_id="", parking_spot_id=b1_a.id, tier=0),
                PlacementCell(placement_id="", parking_spot_id=b3_a.id, tier=0),
            ],
            weight_kg=22000.0
        )
        c_new = ContainerInfo(container_number="NEW20", size=ContainerSize.FT20, weight_kg=15000.0)
        is_valid, results, failures = HardConstraintEvaluator.evaluate_candidate(
            container=c_new,
            footprint_spots=[b3_b],
            target_tier=0,
            occupied_cells={(b1_a.id, 0), (b3_a.id, 0)},
            active_placements={(b1_a.id, 0): p_front, (b3_a.id, 0): p_front},
            active_reservations=[],
            spots_by_nomenclature=spots_dict
        )
        self.assertFalse(is_valid)
        self.assertFalse(results["H14"])
        self.assertTrue(any("H14" in f and "obstructed" in f for f in failures))


if __name__ == "__main__":
    unittest.main()
