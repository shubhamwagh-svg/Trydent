import unittest

from db.gate_repository import GateReadRepository
from engine.models import CargoType, HoldType, ContainerSize


class TestGateRepositoryMapping(unittest.TestCase):
    def test_extended_gate_view_preserves_reefer_and_line_with_hazmat(self):
        row = {
            "container_number": "mscu1234567",
            "size_ft": 40,
            "gross_weight_kg": 28750,
            "cargo_type": "HAZMAT",
            "hold_type": "NONE",
            "imo_class": None,
            "etd_timestamp": None,
            "is_reefer": True,
            "is_oog": False,
            "line_operator": "MSC",
        }
        c = GateReadRepository._to_container(
            row,
            size_col="size_ft",
            weight_col="gross_weight_kg",
            cargo_col="cargo_type",
            hold_col="hold_type",
            imo_col="imo_class",
            etd_col="etd_timestamp",
            reefer_col="is_reefer",
            oog_col="is_oog",
            line_col="line_operator",
        )
        self.assertEqual(c.container_number, "MSCU1234567")
        self.assertEqual(c.size, ContainerSize.FT40)
        self.assertEqual(c.cargo_type, CargoType.HAZMAT)
        self.assertEqual(c.hold_type, HoldType.NONE)
        self.assertTrue(c.is_reefer)
        self.assertFalse(c.is_oog)
        self.assertEqual(c.line_operator, "MSC")
        self.assertTrue(c.weight_verified)
        self.assertTrue(c.cargo_verified)
        self.assertTrue(c.hold_verified)

    def test_extended_gate_view_preserves_oog(self):
        row = {
            "container_number": "abcd1234567",
            "size_ft": 45,
            "gross_weight_kg": 32000,
            "cargo_type": "OOG",
            "hold_type": "CUSTOMS",
            "imo_class": None,
            "etd_timestamp": None,
            "is_reefer": False,
            "is_oog": True,
            "line_operator": "CMA CGM",
        }
        c = GateReadRepository._to_container(
            row,
            size_col="size_ft",
            weight_col="gross_weight_kg",
            cargo_col="cargo_type",
            hold_col="hold_type",
            imo_col="imo_class",
            etd_col="etd_timestamp",
            reefer_col="is_reefer",
            oog_col="is_oog",
            line_col="line_operator",
        )
        self.assertEqual(c.size, ContainerSize.FT45)
        self.assertEqual(c.cargo_type, CargoType.OOG)
        self.assertTrue(c.is_oog)
        self.assertEqual(c.hold_type, HoldType.CUSTOMS)


if __name__ == "__main__":
    unittest.main()
