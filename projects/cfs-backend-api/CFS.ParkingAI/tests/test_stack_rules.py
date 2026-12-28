"""
Unit tests for 20FT and 40FT stack rules, pairing logic, and location naming.
"""
import unittest
from engine.stack_rules import ParkingStackRules, StackRulesError
from engine.models import ParkingSpot, Coordinate

class TestStackRules(unittest.TestCase):
    def test_physical_odd_stacks(self):
        self.assertTrue(ParkingStackRules.is_valid_physical_20ft_stack(1))
        self.assertTrue(ParkingStackRules.is_valid_physical_20ft_stack(3))
        self.assertTrue(ParkingStackRules.is_valid_physical_20ft_stack(25))
        self.assertFalse(ParkingStackRules.is_valid_physical_20ft_stack(2))
        self.assertFalse(ParkingStackRules.is_valid_physical_20ft_stack(0))
        self.assertFalse(ParkingStackRules.is_valid_physical_20ft_stack(-1))

    def test_logical_40ft_stacks(self):
        self.assertTrue(ParkingStackRules.is_valid_40ft_logical_stack(2))
        self.assertTrue(ParkingStackRules.is_valid_40ft_logical_stack(6))
        self.assertTrue(ParkingStackRules.is_valid_40ft_logical_stack(10))
        self.assertTrue(ParkingStackRules.is_valid_40ft_logical_stack(26))
        self.assertFalse(ParkingStackRules.is_valid_40ft_logical_stack(1))
        self.assertFalse(ParkingStackRules.is_valid_40ft_logical_stack(4))
        self.assertFalse(ParkingStackRules.is_valid_40ft_logical_stack(8))

    def test_physical_to_logical_mapping(self):
        self.assertEqual(ParkingStackRules.get_40ft_logical_stack(1), 2)
        self.assertEqual(ParkingStackRules.get_40ft_logical_stack(3), 2)
        self.assertEqual(ParkingStackRules.get_40ft_logical_stack(5), 6)
        self.assertEqual(ParkingStackRules.get_40ft_logical_stack(7), 6)
        self.assertEqual(ParkingStackRules.get_40ft_logical_stack(25), 26)
        self.assertEqual(ParkingStackRules.get_40ft_logical_stack(27), 26)

    def test_logical_to_physical_pair(self):
        self.assertEqual(ParkingStackRules.get_40ft_physical_stacks(2), (1, 3))
        self.assertEqual(ParkingStackRules.get_40ft_physical_stacks(6), (5, 7))
        self.assertEqual(ParkingStackRules.get_40ft_physical_stacks(10), (9, 11))
        self.assertEqual(ParkingStackRules.get_40ft_physical_stacks(26), (25, 27))

    def test_canonical_location_naming(self):
        # 20FT naming with G-1-2-3 scheme
        self.assertEqual(ParkingStackRules.create_location_name("B", 25, "F", 1), "B-25-F-G")
        self.assertEqual(ParkingStackRules.create_location_name("a", 1, "a", 2), "A-1-A-1")
        # 40FT naming with G-1-2-3 scheme
        self.assertEqual(ParkingStackRules.create_location_name("B", 26, "F", 1), "B-26-F-G")
        self.assertEqual(ParkingStackRules.create_location_name("B", 26, "F", 2), "B-26-F-1")
        # Raw integer fallback
        self.assertEqual(ParkingStackRules.create_location_name("B", 25, "F", 1, use_tier_code=False), "B-25-F-1")

    def test_can_place_at_tier_20ft(self):
        spot = ParkingSpot(
            name="B-25-F", bay="B", stack_number=25, row_code="F",
            center=Coordinate(lat=18.9, lon=73.0)
        )
        occupied = set()

        # Tier 1 empty -> can place
        self.assertTrue(ParkingStackRules.can_place_at_tier(1, [spot], occupied))

        # Tier 2 without tier 1 support -> CANNOT place
        self.assertFalse(ParkingStackRules.can_place_at_tier(2, [spot], occupied))

        # Add tier 1 support
        occupied.add((spot.id, 1))
        self.assertTrue(ParkingStackRules.can_place_at_tier(2, [spot], occupied))

        # Tier 2 already occupied -> CANNOT place
        occupied.add((spot.id, 2))
        self.assertFalse(ParkingStackRules.can_place_at_tier(2, [spot], occupied))

    def test_can_place_at_tier_40ft_both_supports_required(self):
        s1 = ParkingSpot(name="B-25-F", bay="B", stack_number=25, row_code="F", center=Coordinate(lat=18.9, lon=73.0))
        s2 = ParkingSpot(name="B-27-F", bay="B", stack_number=27, row_code="F", center=Coordinate(lat=18.9, lon=73.0))
        footprint = [s1, s2]
        occupied = set()

        # Tier 1 empty -> OK
        self.assertTrue(ParkingStackRules.can_place_at_tier(1, footprint, occupied))

        # Only ONE half supported at tier 1 -> CANNOT place 40ft on Tier 2 (floating half!)
        occupied.add((s1.id, 1))
        self.assertFalse(ParkingStackRules.can_place_at_tier(2, footprint, occupied))

        # Both halves supported at tier 1 -> OK!
        occupied.add((s2.id, 1))
        self.assertTrue(ParkingStackRules.can_place_at_tier(2, footprint, occupied))

if __name__ == "__main__":
    unittest.main()
