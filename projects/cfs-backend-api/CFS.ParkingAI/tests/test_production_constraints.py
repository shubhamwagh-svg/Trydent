import unittest
from datetime import datetime, timedelta, timezone

from engine.hard_constraints import HardConstraintEvaluator
from engine.models import (
    CargoType, ContainerInfo, ContainerPlacement, ContainerSize, Coordinate, ParkingSpot
)


class TestProductionConstraints(unittest.TestCase):
    def _spot(self, **kwargs):
        base = dict(
            id="s1", name="B-1-A", bay="B", stack_number=1, row_code="A",
            max_tier=4, center=Coordinate(lat=18.9, lon=73.04),
        )
        base.update(kwargs)
        return ParkingSpot(**base)

    def _eval(self, container, spots):
        return HardConstraintEvaluator.evaluate_candidate(
            container=container, footprint_spots=spots, target_tier=1,
            occupied_cells=set(), active_placements={}, active_reservations=[]
        )

    def test_h11_oog_requires_approved_position(self):
        c = ContainerInfo(container_number="OOGU1", cargo_type=CargoType.OOG, is_oog=True)
        ok, results, _ = self._eval(c, [self._spot(is_oog_approved=False)])
        self.assertFalse(ok)
        self.assertFalse(results["H11"])

    def test_h12_customs_exam_requires_exam_zone(self):
        c = ContainerInfo(container_number="CUSU1", task_purpose="CUSTOMS_EXAM")
        ok, results, _ = self._eval(c, [self._spot(is_customs_exam_zone=False)])
        self.assertFalse(ok)
        self.assertFalse(results["H12"])

    def test_h14_blocked_route_rejected(self):
        c = ContainerInfo(container_number="ROUT1")
        ok, results, _ = self._eval(c, [self._spot(route_accessible=False)])
        self.assertFalse(ok)
        self.assertFalse(results["H14"])

    def test_h16_offline_sensor_rejected(self):
        c = ContainerInfo(container_number="SNSR1")
        ok, results, _ = self._eval(c, [self._spot(sensor_online=False)])
        self.assertFalse(ok)
        self.assertFalse(results["H16"])

    def test_h17_weight_limit_rejected(self):
        c = ContainerInfo(container_number="WGHT1", weight_kg=32000)
        ok, results, _ = self._eval(c, [self._spot(max_container_weight_kg=30000)])
        self.assertFalse(ok)
        self.assertFalse(results["H17"])

    def test_h21_stale_position_state_rejected(self):
        c = ContainerInfo(container_number="STAL1")
        old = datetime.now(timezone.utc) - timedelta(hours=1)
        ok, results, _ = self._eval(c, [self._spot(state_updated_at=old)])
        self.assertFalse(ok)
        self.assertFalse(results["H21"])

    def test_h08_unknown_support_weight_rejected_for_upper_tier(self):
        c = ContainerInfo(container_number="UPPER1", weight_kg=18000)
        spot = self._spot()
        below = ContainerPlacement(
            container_number="BELOW1", size=ContainerSize.FT20, bay="B", logical_stack=1,
            row_code="A", tier=1, parking_location="B-1-A-1", weight_kg=0,
        )
        ok, results, _ = HardConstraintEvaluator.evaluate_candidate(
            container=c, footprint_spots=[spot], target_tier=2,
            occupied_cells={(spot.id, 1)}, active_placements={(spot.id, 1): below},
            active_reservations=[],
        )
        self.assertFalse(ok)
        self.assertFalse(results["H08"])


    def test_h02_unknown_task_purpose_rejected(self):
        c = ContainerInfo(container_number="TASK1", task_purpose="UNAUTHORIZED_MOVE")
        ok, results, _ = self._eval(c, [self._spot()])
        self.assertFalse(ok)
        self.assertFalse(results["H02"])

    def test_h13_shipping_line_segregation_rejected(self):
        c = ContainerInfo(container_number="LINE1", line_operator="MAERSK")
        ok, results, _ = self._eval(c, [self._spot(allowed_line_operators=["MSC"])])
        self.assertFalse(ok)
        self.assertFalse(results["H13"])

    def test_h18_bad_ground_bearing_rejected(self):
        c = ContainerInfo(container_number="BRNG1")
        ok, results, _ = self._eval(c, [self._spot(ground_bearing_ok=False)])
        self.assertFalse(ok)
        self.assertFalse(results["H18"])

    def test_h19_fire_lane_conflict_rejected(self):
        c = ContainerInfo(container_number="FIRE1")
        ok, results, _ = self._eval(c, [self._spot(fire_lane_clear=False)])
        self.assertFalse(ok)
        self.assertFalse(results["H19"])

    def test_h20_operational_lockout_rejected(self):
        c = ContainerInfo(container_number="LOCK1")
        ok, results, _ = self._eval(c, [self._spot(is_blocked=True)])
        self.assertFalse(ok)
        self.assertFalse(results["H20"])

    def test_h22_duplicate_40ft_physical_cell_rejected(self):
        c = ContainerInfo(container_number="DUP40", size=ContainerSize.FT40)
        same = self._spot(id="same", stack_number=1)
        ok, results, _ = self._eval(c, [same, same])
        self.assertFalse(ok)
        self.assertFalse(results["H22"])

    def test_45ft_requires_explicit_45ft_pair(self):
        c = ContainerInfo(container_number="FORTY5", size=ContainerSize.FT45)
        s1 = self._spot(id="s1", stack_number=1, supports_45ft=False)
        s2 = self._spot(id="s2", name="B-3-A", stack_number=3, supports_45ft=False)
        ok, results, _ = self._eval(c, [s1, s2])
        self.assertFalse(ok)
        self.assertFalse(results["H06"])

        s1.supports_45ft = True
        s2.supports_45ft = True
        ok, results, _ = self._eval(c, [s1, s2])
        self.assertTrue(ok)
        self.assertTrue(results["H06"])


if __name__ == "__main__":
    unittest.main()
