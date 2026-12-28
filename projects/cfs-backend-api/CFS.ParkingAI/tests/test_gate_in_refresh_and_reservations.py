from contextlib import contextmanager
from datetime import datetime, timedelta, timezone
import unittest
from unittest.mock import MagicMock, patch

from db.repository import YardOpsRepository
from engine.models import ContainerInfo, ContainerSize, Coordinate, ParkingSpot, SlotReservation
from engine.parking_agent import PENDING_TASK_STATUSES, SmartYardAIParkingAgent
from services.state import StateCoordinator
import api.server as api_server


class TestGateInRefreshAndReservations(unittest.TestCase):
    def setUp(self):
        self.spots = [
            ParkingSpot(
                id="spot-b-1-f", name="B-1-F", bay="B", stack_number=1, row_code="F",
                max_tier=4, center=Coordinate(lat=18.9030, lon=73.0468),
            ),
            ParkingSpot(
                id="spot-b-3-f", name="B-3-F", bay="B", stack_number=3, row_code="F",
                max_tier=4, center=Coordinate(lat=18.9030, lon=73.0469),
            ),
            ParkingSpot(
                id="spot-b-5-f", name="B-5-F", bay="B", stack_number=5, row_code="F",
                max_tier=4, center=Coordinate(lat=18.9031, lon=73.0470),
            ),
            ParkingSpot(
                id="spot-b-7-f", name="B-7-F", bay="B", stack_number=7, row_code="F",
                max_tier=4, center=Coordinate(lat=18.9031, lon=73.0471),
            ),
        ]

    def test_ensure_fresh_state_serves_ready_cache_without_blocking_refresh(self):
        fake_state = MagicMock()
        fake_state.ready.return_value = True

        with patch.object(api_server, "state_service", fake_state), \
             patch.object(api_server, "_sync_reservations") as mock_resync:
            api_server._ensure_fresh_state(force=False)
            fake_state.refresh.assert_not_called()
            mock_resync.assert_called_once()

            api_server._ensure_fresh_state(force=True)
            fake_state.refresh.assert_called_once_with(force=True)

    def test_state_coordinator_skips_gate_api_when_gate_db_enabled(self):
        agent = SmartYardAIParkingAgent()
        agent.load_spots(self.spots)
        mock_repo = MagicMock()
        mock_repo.load_parking_spots_from_postgres.return_value = self.spots
        mock_repo.load_active_inventory_from_postgres.return_value = []
        mock_repo.load_open_task_reservations_from_postgres.return_value = []
        mock_repo.load_reach_stackers_from_postgres.return_value = []
        mock_repo.load_active_task_rules_from_postgres.return_value = []

        mock_sync = MagicMock()
        with patch("services.state.config.gate_db") as mock_gate_db, \
             patch("services.state.config.external_api") as mock_ext_api:
            mock_gate_db.enabled = True
            mock_ext_api.enabled = True
            mock_ext_api.credentials_configured = True

            coord = StateCoordinator(agent, mock_repo, mock_sync)
            status = coord.refresh(force=True)

        mock_sync.sync_gate_visits.assert_not_called()
        self.assertEqual(status["sources"].get("gate"), "gate-db")

    def test_state_coordinator_merges_open_db_task_reservations_into_agent(self):
        agent = SmartYardAIParkingAgent()
        agent.load_spots(self.spots)
        mock_repo = MagicMock()
        mock_repo.load_parking_spots_from_postgres.return_value = self.spots
        mock_repo.load_active_inventory_from_postgres.return_value = []
        mock_repo.load_reach_stackers_from_postgres.return_value = []
        mock_repo.load_active_task_rules_from_postgres.return_value = []
        mock_repo.load_open_task_reservations_from_postgres.return_value = [
            SlotReservation(
                reservation_id="db-task-TSK-001",
                recommendation_id="CONT0000001",
                parking_location="B-2-F-G",
                tier=1,
                physical_spot_ids=["spot-b-1-f", "spot-b-3-f"],
                container_number="CONT0000001",
                size=ContainerSize.FT40,
                expires_at=datetime.now(timezone.utc) + timedelta(days=7),
            )
        ]

        mock_sync = MagicMock()
        coord = StateCoordinator(agent, mock_repo, mock_sync)
        coord.refresh(force=True)

        incoming = ContainerInfo(
            container_number="NEWC1234567",
            size=ContainerSize.FT40,
            weight_kg=24000.0,
        )
        recs = agent.recommend_parking_slot(
            incoming,
            origin_coord=Coordinate(lat=18.9029, lon=73.0467),
            top_k=10,
            target_bay="B",
        )
        rec_locs = [r.parking_location for r in recs]
        self.assertNotIn("B-2-F-G", rec_locs)
        self.assertIn("B-6-F-G", rec_locs)

    def test_repository_skips_unknown_inventory_and_loads_open_task_reservations(self):
        repo = YardOpsRepository()

        inv_rows = [
            (
                "AFUZ6523000", "40", "DRY", 24000.0, "NONE", None,
                "UNKNOWN", None, None, None, None, None,
            ),
            (
                "MSCU1111111", "20", "DRY", 18000.0, "NONE", None,
                "B-1-F-G", "B", 1, "F", 1, datetime.now(timezone.utc),
            ),
        ]
        task_rows_for_inv = []
        open_task_rows = [
            ("TSK-1001", "C40TEST0001", "40FT", "B-6-F-G", datetime.now(timezone.utc)),
            ("TSK-1002", "C20TEST0002", "20FT", "B-1-F-1", datetime.now(timezone.utc)),
        ]

        class _FakeCursor:
            def __init__(self):
                self._rows = []

            def __enter__(self):
                return self

            def __exit__(self, exc_type, exc, tb):
                return False

            def execute(self, sql, params=None):
                norm = " ".join(sql.split())
                if "FROM cfs_ai_inventory_source" in norm or "FROM yard_container_inventory" in norm:
                    self._rows = inv_rows
                elif "FROM yard_tasks" in norm and "NOT IN" in norm:
                    self._rows = open_task_rows
                elif "FROM yard_tasks" in norm:
                    self._rows = task_rows_for_inv
                else:
                    self._rows = []

            def fetchall(self):
                return self._rows

        class _FakeConn:
            def __enter__(self):
                return self

            def __exit__(self, exc_type, exc, tb):
                return False

            def cursor(self):
                return _FakeCursor()

        @contextmanager
        def fake_db_connect():
            yield _FakeConn()

        def fake_table_exists(cur, table_name):
            return table_name in {"cfs_ai_inventory_source", "yard_tasks"}

        def fake_columns(cur, table_name):
            return {"client_id", "site_id"}

        with patch.object(repo, "_db_connect", side_effect=fake_db_connect), \
             patch.object(repo, "_table_exists", side_effect=fake_table_exists), \
             patch.object(repo, "_columns", side_effect=fake_columns):
            placements = repo.load_active_inventory_from_postgres(self.spots)
            reservations = repo.load_open_task_reservations_from_postgres(self.spots)

        self.assertEqual([p.container_number for p in placements], ["MSCU1111111"])
        self.assertEqual(len(reservations), 2)
        self.assertEqual(reservations[0].container_number, "C40TEST0001")
        self.assertEqual(reservations[0].physical_spot_ids, ["spot-b-5-f", "spot-b-7-f"])
        self.assertEqual(reservations[0].tier, 1)
        self.assertEqual(reservations[1].container_number, "C20TEST0002")
        self.assertEqual(reservations[1].physical_spot_ids, ["spot-b-1-f"])
        self.assertEqual(reservations[1].tier, 2)

    def test_pending_task_statuses_include_in_review(self):
        self.assertIn("IN_REVIEW", PENDING_TASK_STATUSES)
        self.assertIn("IN-REVIEW", PENDING_TASK_STATUSES)

    def test_recommend_parking_slot_excludes_locations_and_physical_40ft_conflicts(self):
        agent = SmartYardAIParkingAgent()
        agent.load_spots(self.spots)

        c40 = ContainerInfo(container_number="CONT40EXCL1", size=ContainerSize.FT40, weight_kg=24000.0)
        # 20FT exclusion on B-1-F-G must physically block 40FT stack B-2-F-G
        recs_40 = agent.recommend_parking_slot(
            c40,
            origin_coord=Coordinate(lat=18.9029, lon=73.0467),
            top_k=10,
            target_bay="B",
            exclude_locations=["B-1-F-G"],
        )
        locs_40 = [r.parking_location for r in recs_40]
        self.assertNotIn("B-2-F-G", locs_40)
        self.assertIn("B-6-F-G", locs_40)

        c20 = ContainerInfo(container_number="CONT20EXCL1", size=ContainerSize.FT20, weight_kg=18000.0)
        # 40FT exclusion on B-2-F-G must physically block both 20FT halves B-1-F-G and B-3-F-G
        recs_20 = agent.recommend_parking_slot(
            c20,
            origin_coord=Coordinate(lat=18.9029, lon=73.0467),
            top_k=10,
            target_bay="B",
            exclude_locations=["B-2-F-G"],
        )
        locs_20 = [r.parking_location for r in recs_20]
        self.assertNotIn("B-1-F-G", locs_20)
        self.assertNotIn("B-3-F-G", locs_20)
        self.assertIn("B-5-F-G", locs_20)

    def test_recommend_request_normalizes_and_excludes_locations_in_core(self):
        req = api_server.RecommendRequest(
            container_number="CONT40API01",
            size=40,
            weight_kg=24000.0,
            cargo_type="DRY",
            hold_type="NONE",
            top_k=5,
            target_bay="B",
            excludeLocations=["B-2-F-G"],
        )
        self.assertEqual(req.exclude_locations, ["B-2-F-G"])

        agent = SmartYardAIParkingAgent()
        agent.load_spots(self.spots)
        fake_state = MagicMock()
        fake_state.lock = MagicMock()
        fake_state.lock.__enter__ = MagicMock(return_value=None)
        fake_state.lock.__exit__ = MagicMock(return_value=False)
        fake_state.status.return_value = {"sources": {"parking_spots": "test"}}

        fake_store = MagicMock()
        fake_store.enabled = False
        fake_request = MagicMock()
        fake_request.state.correlation_id = "test-corr"

        with patch.object(api_server, "agent", agent), \
             patch.object(api_server, "state_service", fake_state), \
             patch.object(api_server, "decision_store", fake_store):
            resp = api_server._recommend_parking_location_core(
                req,
                fake_request,
                {"sub": "tester"},
                ensure_fresh=False,
            )

        self.assertEqual(resp.status, "SUCCESS")
        self.assertIsNotNone(resp.recommended_slot)
        self.assertNotEqual(resp.recommended_slot.parking_location, "B-2-F-G")
        self.assertEqual(resp.recommended_slot.parking_location, "B-6-F-G")

    def test_external_sync_refreshes_on_401_and_paginates_fallback_tasks(self):
        import io
        import json
        import urllib.error
        from engine.external_sync import SmartYardExternalSynchronizer

        sync = SmartYardExternalSynchronizer()
        sync.access_token = "stale-token"
        sync.token_expires_at = datetime.now(timezone.utc) + timedelta(minutes=30)

        call_tokens = []

        class _OkResp:
            status = 200

            def __enter__(self):
                return self

            def __exit__(self, exc_type, exc, tb):
                return False

            def read(self):
                return json.dumps({"ok": True}).encode("utf-8")

        def fake_urlopen(req, timeout=10):
            call_tokens.append(req.headers.get("Authorization"))
            if len(call_tokens) == 1:
                raise urllib.error.HTTPError(
                    req.full_url, 401, "Unauthorized", {}, io.BytesIO(b"")
                )
            return _OkResp()

        with patch.object(sync, "get_auth_token", side_effect=["stale-token", "fresh-token"]), \
             patch("urllib.request.urlopen", side_effect=fake_urlopen):
            res = sync.fetch_authenticated_json("https://example.test/api")

        self.assertEqual(res, {"ok": True})
        self.assertEqual(call_tokens, ["Bearer stale-token", "Bearer fresh-token"])

        # Fallback pagination test: page 1 returns 1 empty-dest task (pageSize=1),
        # page 2 returns an active DROP task with destination B-6-F-G.
        nomenclature = {s.name.upper(): s for s in self.spots}
        sync2 = SmartYardExternalSynchronizer(
            drop_locations_url="https://api.smartyard.prosperinfotech.com/yardops/api/tasks?page=1&pageSize=1&view=latest&sort=-updatedAt"
        )
        pages = {
            1: {
                "totalCount": 2,
                "items": [{
                    "id": "t1",
                    "type": "DROP",
                    "status": "UNASSIGNED",
                    "containerNo": "EMPTYDEST01",
                    "containerSize": "40FT",
                    "destination": "",
                }],
            },
            2: {
                "totalCount": 2,
                "items": [{
                    "id": "t2",
                    "type": "DROP",
                    "status": "UNASSIGNED",
                    "containerNo": "PAGEDDROP02",
                    "containerSize": "40FT",
                    "destination": "B-6-F-G",
                }],
            },
        }

        def fake_fetch(url, custom_headers=None):
            if "page=1" in url:
                return pages[1]
            if "page=2" in url:
                return pages[2]
            return {"items": []}

        with patch.object(sync2, "fetch_authenticated_json", side_effect=fake_fetch):
            ok, placements, _ = sync2.sync_drop_locations(existing_spots=nomenclature)

        self.assertTrue(ok)
        self.assertEqual(len(placements), 1)
        self.assertEqual(placements[0].container_number, "PAGEDDROP02")
        self.assertEqual(placements[0].parking_location, "B-6-F-G")

    def test_gate_repository_columns_supports_real_dict_cursor(self):
        from db.gate_repository import GateReadRepository

        repo = GateReadRepository()
        fake_cur = MagicMock()
        fake_cur.fetchall.return_value = [
            {"column_name": "container_number"},
            {"column_name": "container_size"},
        ]
        cols = repo._columns(fake_cur, "visits")
        self.assertEqual(cols, {"container_number", "container_size"})


if __name__ == "__main__":
    unittest.main()
