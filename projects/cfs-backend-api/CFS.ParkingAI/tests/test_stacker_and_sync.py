"""
Unit tests for Gate-In Survey Coordinates, 4 Reach Stackers Fleet, and External Sync Services.
"""
import unittest
from datetime import datetime, timezone

from engine.models import (
    Coordinate, ContainerSize, EquipmentStatus, ReachStacker, CargoType, HoldType
)
from engine.parking_agent import SmartYardAIParkingAgent
from engine.external_sync import SmartYardExternalSynchronizer
from config import config

class TestStackerAndSync(unittest.TestCase):
    def setUp(self):
        self.agent = SmartYardAIParkingAgent()

    def test_gate_in_survey_coordinates(self):
        """Verifies that the surveyed Gate-In coordinates match user specifications."""
        self.assertAlmostEqual(config.gate_in.centroid_lat, 18.90394102, places=6)
        self.assertAlmostEqual(config.gate_in.centroid_lon, 73.04664697, places=6)
        self.assertEqual(len(config.gate_in.boundary_polygon), 4)

    def test_four_reach_stackers_seeded(self):
        """Verifies that 4 Reach Stackers are created with distinct GPS and modes."""
        stackers = [
            ReachStacker(
                equipment_id="RS-01",
                name="Kalmar Gloria RS #1 (Gate Inbound Buffer)",
                status=EquipmentStatus.FREE,
                spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
                current_spreader_mode=ContainerSize.FT40,
                current_coordinate=Coordinate(lat=18.90385, lon=73.04670),
                assigned_bay="GATE"
            ),
            ReachStacker(
                equipment_id="RS-02",
                name="Sany SRSC45H RS #2 (Central Bay B)",
                status=EquipmentStatus.FREE,
                spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
                current_spreader_mode=ContainerSize.FT20,
                current_coordinate=Coordinate(lat=18.90315, lon=73.04690),
                assigned_bay="BAY-B"
            ),
            ReachStacker(
                equipment_id="RS-03",
                name="Konecranes SMV 4531 RS #3 (North Bay A)",
                status=EquipmentStatus.FREE,
                spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
                current_spreader_mode=ContainerSize.FT40,
                current_coordinate=Coordinate(lat=18.90350, lon=73.04720),
                assigned_bay="BAY-A"
            ),
            ReachStacker(
                equipment_id="RS-04",
                name="Linde Heavy H45 RS #4 (West Rail & Housekeeping)",
                status=EquipmentStatus.BUSY,
                spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
                current_spreader_mode=ContainerSize.FT20,
                current_coordinate=Coordinate(lat=18.90280, lon=73.04635),
                assigned_bay="BAY-E"
            )
        ]
        self.agent.load_reach_stackers(stackers)
        self.assertEqual(len(self.agent.reach_stackers), 4)

        # In-Gate centroid
        gate_in = Coordinate(lat=config.gate_in.centroid_lat, lon=config.gate_in.centroid_lon)

        # Nearest FREE stacker for 40FT: RS-01 is right at the Gate Inbound Buffer (lat 18.90385, lon 73.04670)
        best_rs, dist = self.agent.find_best_reach_stacker(ContainerSize.FT40, gate_in)
        self.assertIsNotNone(best_rs)
        self.assertEqual(best_rs.equipment_id, "RS-01")

        # RS-04 is BUSY, so it should not be selected even if it exists
        busy_rs = self.agent.reach_stackers["RS-04"]
        self.assertEqual(busy_rs.status, EquipmentStatus.BUSY)

    def test_incapable_free_stacker_is_never_auto_assigned(self):
        """A free 20FT-only machine must not be assigned to a 40FT/45FT move."""
        self.agent.load_reach_stackers([
            ReachStacker(
                equipment_id="RS-20-ONLY",
                name="20FT only",
                status=EquipmentStatus.FREE,
                spreader_capabilities=[ContainerSize.FT20],
                current_spreader_mode=ContainerSize.FT20,
                current_coordinate=Coordinate(lat=18.9039, lon=73.0467),
            )
        ])
        rs, distance = self.agent.find_best_reach_stacker(
            ContainerSize.FT40,
            Coordinate(lat=18.9039, lon=73.0467),
        )
        self.assertIsNone(rs)
        self.assertIsNone(distance)

    def test_sync_service_endpoints_configured(self):
        """Verifies external API URLs for drop-locations and parking-spots."""
        sync = SmartYardExternalSynchronizer()
        self.assertTrue(
            sync.drop_locations_url.startswith("https://api.smartyard.prosperinfotech.com/yardops/api/tasks")
        )
        self.assertEqual(
            sync.parking_spots_url,
            "https://api.smartyard.prosperinfotech.com/yardops/api/parking-spots"
        )

    def test_repository_load_seed_reach_stackers(self):
        """Verifies that YardOpsRepository loads the 4 seed Reach Stackers correctly."""
        from db.repository import YardOpsRepository
        repo = YardOpsRepository()
        stackers = repo.load_seed_reach_stackers()
        self.assertEqual(len(stackers), 4)
        eq_ids = {s.equipment_id for s in stackers}
        self.assertEqual(eq_ids, {"RS-01", "RS-02", "RS-03", "RS-04"})

if __name__ == "__main__":
    unittest.main()
