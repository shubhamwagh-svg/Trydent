"""
Core business rules for 20FT and 40FT container footprints, logical stacking,
canonical naming, tier support, and picking integrity.
Matches CFS.YardOps database rules and Rev3 specifications.
"""
from typing import Tuple, List, Set, Optional, Dict
from .models import ContainerSize, ParkingSpot, ContainerPlacement

class StackRulesError(Exception):
    pass

class ParkingStackRules:
    @staticmethod
    def is_valid_physical_20ft_stack(stack_number: int) -> bool:
        """Physical 20FT stacks must be positive odd integers: 1, 3, 5, 7, ..."""
        return stack_number > 0 and stack_number % 2 == 1

    @staticmethod
    def is_valid_40ft_logical_stack(stack_number: int) -> bool:
        """40FT logical stacks are even integers corresponding to physically contiguous 20FT twin pairs."""
        return stack_number > 0 and stack_number % 2 == 0 and stack_number not in (4, 8, 14)

    @staticmethod
    def get_40ft_logical_stack(physical_stack: int, bay: Optional[str] = None) -> int:
        """
        Maps an odd physical 20FT stack to its encompassing 40FT logical stack
        based on surveyed contiguous pairs on the live yard map.
        Stack 1 or 3 -> Logical 2
        Stack 5 or 7 -> Logical 6
        Stack 9 or 11 -> Logical 10 (In Bay B, Stack 9 is an isolated 20FT-only spot, and 11/13 -> 12)
        Stack 15 or 17 -> Logical 16
        Stack 19 or 21 -> Logical 20
        Stack 21 or 23 -> Logical 22 (test grid / Bay F)
        Stack 23 or 25 -> Logical 24
        Stack 25 or 27 -> Logical 26 (test grid / Bay F)
        Stack 27 or 29 -> Logical 28
        Stack 31 or 33 -> Logical 32
        Stack 35 or 37 -> Logical 36
        Stack 39 or 41 -> Logical 40
        """
        if not ParkingStackRules.is_valid_physical_20ft_stack(physical_stack):
            raise StackRulesError(f"Physical stack must be a positive odd number, got: {physical_stack}")
        bay_clean = (bay or "").strip().upper()
        if physical_stack in (1, 3):
            return 2
        if physical_stack in (5, 7):
            return 6
        if physical_stack == 9:
            if bay_clean == "B":
                raise StackRulesError("Stack 9 is an isolated 20FT parking location in Bay B and cannot accommodate a 40FT container.")
            return 10
        if physical_stack == 11:
            if bay_clean == "B":
                return 12
            return 10
        if physical_stack == 13:
            if bay_clean == "B":
                return 12
            return 14
        if physical_stack in (15, 17):
            return 16
        if physical_stack in (21, 23):
            return 22
        if physical_stack in (25, 27):
            return 26
        if physical_stack in (19,):
            return 20
        if physical_stack in (29,):
            return 28
        if physical_stack in (31, 33):
            return 32
        if physical_stack in (35, 37):
            return 36
        if physical_stack in (39, 41):
            return 40
        return ((physical_stack - 1) // 4 * 4) + 2

    @staticmethod
    def get_40ft_physical_stacks(logical_stack: int) -> Tuple[int, int]:
        """
        Returns the two adjacent physical 20FT stacks that form a 40FT logical stack.
        Logical 2  -> (1, 3)
        Logical 6  -> (5, 7)
        Logical 10 -> (9, 11)
        Logical 12 -> (11, 13)
        Logical 14 -> (13, 15)
        Logical 16 -> (15, 17)
        Logical 20 -> (19, 21)
        Logical 22 -> (21, 23)
        Logical 24 -> (23, 25)
        Logical 26 -> (25, 27)
        Logical 28 -> (27, 29)
        Logical 32 -> (31, 33)
        Logical 36 -> (35, 37)
        Logical 40 -> (39, 41)
        """
        if logical_stack == 26:
            return (25, 27)
        if logical_stack == 22:
            return (21, 23)
        if logical_stack == 10:
            return (9, 11)
        if logical_stack == 14:
            return (13, 15)
        if logical_stack % 2 == 0:
            return (max(1, logical_stack - 1), logical_stack + 1)
        return (logical_stack, logical_stack + 1)

    @staticmethod
    def normalize_code(value: str, field_name: str = "Bay/Row") -> str:
        if not value or not value.strip():
            raise StackRulesError(f"{field_name} value is required.")
        normalized = value.strip().upper()
        if "-" in normalized:
            raise StackRulesError(f"{field_name} value cannot contain '-': '{value}'")
        return normalized

    @staticmethod
    def create_base_name(bay: str, physical_stack: int, row_code: str) -> str:
        """e.g. 'B-25-F'"""
        return f"{ParkingStackRules.normalize_code(bay, 'Bay')}-{physical_stack}-{ParkingStackRules.normalize_code(row_code, 'Row')}"

    @staticmethod
    def format_tier_code(tier_level: int) -> str:
        """
        Formats an internal tier level (1..4) into canonical tier code: 'G', '1', '2', '3'.
        Level 1: 'G' (Ground level base tier)
        Level 2: '1' (1st level above ground)
        Level 3: '2' (2nd level above ground)
        Level 4: '3' (3rd level above ground)
        """
        if tier_level == 1:
            return "G"
        elif tier_level == 2:
            return "1"
        elif tier_level == 3:
            return "2"
        elif tier_level == 4:
            return "3"
        elif tier_level > 1:
            return str(tier_level - 1)
        return "G"

    @staticmethod
    def parse_tier_code(raw_tier: object) -> int:
        """
        Parses tier codes into internal level integer (1..4).
        'G', 'GROUND', '0' -> Level 1 (Ground)
        '1' -> Level 2
        '2' -> Level 3
        '3' -> Level 4
        """
        if raw_tier is None:
            return 1
        s = str(raw_tier).strip().upper()
        if s in ("G", "GROUND", "0"):
            return 1
        if s == "1":
            return 2
        if s == "2":
            return 3
        if s == "3":
            return 4
        try:
            val = int(s)
            if val in (1, 2, 3):
                return val + 1
            if val >= 4:
                return val
        except ValueError:
            pass
        return 1

    @staticmethod
    def create_location_name(bay: str, logical_stack: int, row_code: str, tier: int, use_tier_code: bool = True) -> str:
        """e.g. 20FT: 'B-25-F-G', 40FT: 'B-26-F-G', Tier 1: 'B-25-F-1'"""
        if tier <= 0:
            raise StackRulesError(f"Tier must be a positive integer, got: {tier}")
        tier_suffix = ParkingStackRules.format_tier_code(tier) if use_tier_code else str(tier)
        return f"{ParkingStackRules.normalize_code(bay, 'Bay')}-{logical_stack}-{ParkingStackRules.normalize_code(row_code, 'Row')}-{tier_suffix}"

    @staticmethod
    def parse_location_name(location_name: str) -> Tuple[str, int, str, int]:
        """
        Parses location strings into (Bay, Stack, Row, Tier).
        Handles:
          - 4 parts: 'B-26-F-G' -> ('B', 26, 'F', 1) or 'B-26-F-1' -> ('B', 26, 'F', 2)
          - 3 parts: 'D-H-01' -> ('D', 1, 'H', 1) or 'A-1-A' -> ('A', 1, 'A', 1)
          - 2 parts: 'B-25' -> ('B', 25, 'A', 1)
        """
        clean = (location_name or "").strip()
        parts = [p.strip() for p in clean.split("-") if p.strip()]
        if len(parts) >= 4:
            try:
                stack = int(parts[1]) if parts[1].isdigit() else 1
            except ValueError:
                stack = 1
            tier = ParkingStackRules.parse_tier_code(parts[3])
            return (ParkingStackRules.normalize_code(parts[0]), stack, ParkingStackRules.normalize_code(parts[2]), tier)
        elif len(parts) == 3:
            bay = ParkingStackRules.normalize_code(parts[0])
            if parts[1].isdigit():
                stack = int(parts[1])
                row = ParkingStackRules.normalize_code(parts[2])
            elif parts[2].isdigit():
                stack = int(parts[2])
                row = ParkingStackRules.normalize_code(parts[1])
            else:
                stack = 1
                row = ParkingStackRules.normalize_code(parts[1])
            return (bay, stack, row, 1)
        elif len(parts) == 2:
            bay = ParkingStackRules.normalize_code(parts[0])
            stack = int(parts[1]) if parts[1].isdigit() else 1
            return (bay, stack, 'A', 1)
        
        return ('B', 1, 'A', 1)

    @staticmethod
    def can_place_at_tier(
        tier: int,
        footprint_spots: List[ParkingSpot],
        occupied_cells: Set[Tuple[str, int]],
        active_placements: Optional[Dict[Tuple[str, int], ContainerPlacement]] = None,
        container_size: Optional[ContainerSize] = None,
    ) -> bool:
        """
        Validates structural stacking rules:
        1. Target tier must be completely free across all footprint spots.
        2. Tier 1 is ground level (Tier 'G', always supported).
        3. Tier > 1 requires ALL underlying spots in footprint to be occupied at (tier - 1).
           (Prevents floating containers or unsupported 40FT overhangs).
        4. 40FT container at tier > 1 cannot sit on two separate 20FT containers.
        5. User Shuffling Rule: If Ground tier ('G'/Level 1) has a 40FT container, and Tier 1 (Level 2)
           has TWO separate 20-20 FT containers, then Tier 2 (Level 3 or higher) is NOT AVAILABLE!
        """
        # Rule 1: No spot in footprint can already be occupied at this tier
        for spot in footprint_spots:
            if (spot.id, tier) in occupied_cells or bool(spot.active_containers and spot.active_containers >= tier):
                return False

        # Rule 2: Ground tier (tier 1 / 'G') is supported
        if tier == 1:
            return True

        # Rule 3: All spots in footprint must have solid support at tier - 1
        for spot in footprint_spots:
            is_supported = (spot.id, tier - 1) in occupied_cells or bool(spot.active_containers and spot.active_containers >= tier - 1)
            if not is_supported:
                return False

        # If active_placements is available, enforce advanced shuffling rules
        if active_placements:
            # Rule 5: User specification:
            # "and g tier has 40 ft and 1 tier have 2 20-20 ft container, 2 tier not available for this"
            # In tier levels: G is level 1, Tier 1 is level 2, Tier 2 is level 3.
            if tier >= 3:
                for spot in footprint_spots:
                    under_g = active_placements.get((spot.id, 1))
                    if under_g and under_g.size in (ContainerSize.FT40, ContainerSize.FT45):
                        # Ground tier has 40FT. Check Tier 1 (Level 2):
                        level2_placements = [active_placements.get((c.parking_spot_id if hasattr(c, 'parking_spot_id') else getattr(c, 'spot_id', spot.id), 2)) for c in under_g.cells]
                        if all(p is not None for p in level2_placements) and len(level2_placements) >= 2:
                            p_ids = {p.id for p in level2_placements if p}
                            if len(p_ids) > 1:
                                # Two distinct 20FT containers on Tier 1 above a 40FT at G!
                                # Tier 2 (level 3) is NOT available!
                                return False

        return True

    @staticmethod
    def is_pick_blocked(
        tier: int,
        footprint_spot_ids: List[str],
        max_tier: int,
        occupied_cells: Dict[Tuple[str, int], ContainerPlacement]
    ) -> Tuple[bool, List[ContainerPlacement]]:
        """
        Determines if a container at `tier` can be safely picked up.
        Returns (is_blocked, list_of_blocking_containers).
        For 20FT: checks tier+1..max_tier on the 1 spot.
        For 40FT: checks tier+1..max_tier on BOTH spots in footprint!
        """
        blockers: List[ContainerPlacement] = []
        seen_placement_ids: Set[str] = set()

        for t in range(tier + 1, max_tier + 1):
            for spot_id in footprint_spot_ids:
                placement = occupied_cells.get((spot_id, t))
                if placement and placement.id not in seen_placement_ids:
                    seen_placement_ids.add(placement.id)
                    blockers.append(placement)

        return (len(blockers) > 0, blockers)
