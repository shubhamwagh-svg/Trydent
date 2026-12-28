"""
Unit tests for the 22 Hard Constraints (H01-H22) based on Rev3 Spec.
"""
import unittest
from engine.models import (
    ContainerInfo, ContainerSize, CargoType, HoldType,
    ParkingSpot, Coordinate, ContainerPlacement, PlacementCell
)
from engine.hard_constraints import HardConstraintEvaluator

class TestHardConstraints(unittest.TestCase):
    def setUp(self):
        self.s1 = ParkingSpot(
            name="B-25-F", bay="B", stack_number=25, row_code="F",
            max_tier=3, center=Coordinate(lat=18.903, lon=73.046)
        )
        self.s2 = ParkingSpot(
            name="B-27-F", bay="B", stack_number=27, row_code="F",
            max_tier=3, center=Coordinate(lat=18.903, lon=73.047)
        )

    def test_h03_hold_disqualifies_candidate(self):
        container = ContainerInfo(
            container_number="HOLD1234567",
            size=ContainerSize.FT20,
            hold_type=HoldType.CUSTOMS  # Active customs hold
        )
        is_eligible, results, failures = HardConstraintEvaluator.evaluate_candidate(
            container=container,
            footprint_spots=[self.s1],
            target_tier=1,
            occupied_cells=set(),
            active_placements={},
            active_reservations=[]
        )
        self.assertFalse(is_eligible)
        self.assertFalse(results["H03"])
        self.assertTrue(any("H03" in f for f in failures))

    def test_h06_40ft_requires_exact_adjacent_pair(self):
        container = ContainerInfo(container_number="CONT404040", size=ContainerSize.FT40)
        # Attempting 40FT on single spot -> rejected by H06
        is_eligible, results, failures = HardConstraintEvaluator.evaluate_candidate(
            container=container,
            footprint_spots=[self.s1],
            target_tier=1,
            occupied_cells=set(),
            active_placements={},
            active_reservations=[]
        )
        self.assertFalse(is_eligible)
        self.assertFalse(results["H06"])

        # Attempting 40FT on valid pair -> passes H06
        is_eligible_pair, results_pair, _ = HardConstraintEvaluator.evaluate_candidate(
            container=container,
            footprint_spots=[self.s1, self.s2],
            target_tier=1,
            occupied_cells=set(),
            active_placements={},
            active_reservations=[]
        )
        self.assertTrue(results_pair["H06"])

    def test_h07_exceeding_max_tier_rejected(self):
        container = ContainerInfo(container_number="CONT202020", size=ContainerSize.FT20)
        is_eligible, results, failures = HardConstraintEvaluator.evaluate_candidate(
            container=container,
            footprint_spots=[self.s1],
            target_tier=4,  # max_tier is 3
            occupied_cells=set(),
            active_placements={},
            active_reservations=[]
        )
        self.assertFalse(is_eligible)
        self.assertFalse(results["H07"])

    def test_h08_heavy_container_on_light_tier_rejected(self):
        # Heavy container (28,000 kg) on top of light container (10,000 kg)
        heavy_container = ContainerInfo(
            container_number="HEAVY9999",
            size=ContainerSize.FT20,
            weight_kg=28000.0
        )
        light_placement = ContainerPlacement(
            container_number="LIGHT1111",
            size=ContainerSize.FT20,
            bay="B", logical_stack=25, row_code="F", tier=1,
            parking_location="B-25-F-1",
            weight_kg=10000.0,
            cells=[PlacementCell(placement_id="", parking_spot_id=self.s1.id, tier=1)]
        )
        occupied = {(self.s1.id, 1)}
        active_placements = {(self.s1.id, 1): light_placement}

        is_eligible, results, failures = HardConstraintEvaluator.evaluate_candidate(
            container=heavy_container,
            footprint_spots=[self.s1],
            target_tier=2,
            occupied_cells=occupied,
            active_placements=active_placements,
            active_reservations=[]
        )
        self.assertFalse(is_eligible)
        self.assertFalse(results["H08"])
        self.assertTrue(any("Weight hierarchy violation" in f for f in failures))

    def test_h09_reefer_requires_equipped_spot(self):
        reefer_container = ContainerInfo(
            container_number="REEF5555",
            size=ContainerSize.FT20,
            is_reefer=True,
            cargo_type=CargoType.REEFER
        )
        # s1 is not reefer equipped
        self.s1.is_reefer_equipped = False
        is_eligible, results, failures = HardConstraintEvaluator.evaluate_candidate(
            container=reefer_container,
            footprint_spots=[self.s1],
            target_tier=1,
            occupied_cells=set(),
            active_placements={},
            active_reservations=[]
        )
        self.assertFalse(is_eligible)
        self.assertFalse(results["H09"])

        # Equipping spot allows it
        self.s1.is_reefer_equipped = True
        is_eligible_ok, results_ok, _ = HardConstraintEvaluator.evaluate_candidate(
            container=reefer_container,
            footprint_spots=[self.s1],
            target_tier=1,
            occupied_cells=set(),
            active_placements={},
            active_reservations=[]
        )
        self.assertTrue(results_ok["H09"])

if __name__ == "__main__":
    unittest.main()
