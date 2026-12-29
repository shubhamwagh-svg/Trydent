"""
Reach stacker kinematics, row depth access, and lifting capacity model.
Evaluates physical accessibility from working lanes and validates equipment load charts:
- Row 1 (Lane-facing): up to 45,000 kg
- Row 2 (2nd row): up to 31,000 kg
- Row 3 (3rd row): up to 15,000 kg
- Row 4+: Inaccessible from single working lane unless two-sided access is surveyed
"""
from __future__ import annotations
from typing import Tuple, Optional


class ReachKinematics:
    """Kalmar / Konecranes 45T Reach Stacker load curve and depth boundaries."""

    MAX_WEIGHT_BY_DEPTH_KG = {
        1: 45000.0,
        2: 31000.0,
        3: 15000.0,
    }

    @classmethod
    def get_row_depth_index(cls, row_code: str, bay: Optional[str] = None) -> int:
        """Derives depth index from row code: A=1, B=2, C=3, D=4, etc."""
        if not row_code:
            return 1
        clean = row_code.strip().upper()
        # Bays C and D are center bays with aisles on both sides; center rows are deepest
        if bay and bay.strip().upper() in ("C", "CX", "D"):
            # Distance from nearest edge row
            row_char = clean[0] if clean else 'A'
            idx = ord(row_char) - ord('A')
            # Assuming 6 rows A-F: rows A and F are depth 1; B and E are depth 2; C and D are depth 3
            if idx in (0, 5):
                return 1
            elif idx in (1, 4):
                return 2
            else:
                return 3
        # Single-sided bay: depth progresses linearly A -> B -> C -> ...
        first_char = clean[0]
        if 'A' <= first_char <= 'Z':
            return max(1, ord(first_char) - ord('A') + 1)
        return 1

    @classmethod
    def evaluate_reach_capacity(
        cls,
        row_depth: int,
        gross_weight_kg: float,
        is_wall_backed: bool = False,
        has_two_sided_access: bool = False
    ) -> Tuple[bool, str]:
        """
        Validates whether reach stacker can safely lift container at target depth.
        Returns: (is_safe, failure_message)
        """
        # If two-sided access, effective depth is capped at 3
        effective_depth = min(row_depth, 3) if has_two_sided_access else row_depth

        if effective_depth > 3:
            if is_wall_backed or not has_two_sided_access:
                return False, f"Row depth {row_depth} is beyond mechanical reach envelope from working lane."

        max_allowed = cls.MAX_WEIGHT_BY_DEPTH_KG.get(effective_depth, 15000.0)
        if gross_weight_kg > max_allowed:
            return False, (
                f"Container gross weight {gross_weight_kg:.0f}kg exceeds safe Reach Stacker lifting "
                f"capacity ({max_allowed:.0f}kg) at row depth {row_depth}."
            )

        return True, "OK"

    @classmethod
    def check_reach_capacity(cls, gross_weight_kg: float, row_depth: int) -> Tuple[bool, str, float]:
        """Convenience method returning (is_safe, message, max_allowed_weight)."""
        max_w = cls.MAX_WEIGHT_BY_DEPTH_KG.get(row_depth, 15000.0)
        ok, msg = cls.evaluate_reach_capacity(row_depth, gross_weight_kg)
        return ok, msg, max_w
