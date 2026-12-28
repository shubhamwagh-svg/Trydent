"""
TaskRuleModel and RuleEvaluator for CFS SmartYard AI Parking Agent.
Provides configurable operational rule matching, priority ranking,
and dedicated parking slot/block allocation for:
- Container Types (Standard Dry, High Cube, Reefer, Tank, Open Top, Flat Rack, etc.)
- Movement Categories (Import Loaded, Export Loaded, Import Empty, Export Empty, DPD, Transshipment, etc.)
- Special Handling (Hazardous / DG, Customs Hold, Customs Examination, Damaged, ODC, Temperature-Controlled)
"""
from __future__ import annotations
import json
import logging
from typing import List, Dict, Set, Optional, Tuple, Any
from pydantic import BaseModel, Field, model_validator

logger = logging.getLogger("ParkingAI.RuleEvaluator")

# Canonical business taxonomies for CFS Yard Operations
CANONICAL_CONTAINER_TYPES: List[str] = [
    "Import",
    "Export",
    "Bond",
    "Domestic",
    "Empty",
    "Buffer",
    "Transhipment",
    "Auction",
]

CANONICAL_MOVEMENT_CATEGORIES: List[str] = [
    "Loaded In",
    "Loaded Out",
    "Empty In",
    "Empty Out",
    "CFS Movement",
    "Party Movement",
    "Port Movement",
    "Factory Stuffing",
    "Dock Stuffing",
    "Factory Destuffing",
    "CFS Destuffing",
    "Rail Movement",
    "Internal Shifting",
]

CANONICAL_SPECIAL_HANDLING: List[str] = [
    "Reefer Plug-In & Monitoring",
    "Pre-Trip Inspection (PTI)",
    "Over-Dimensional Cargo (ODC)",
    "Heavy Lift (> 25 MT)",
    "Lashing, Choking & Securing",
    "Tarpaulin Covering & Lashing",
    "Fumigation & De-Fumigation",
    "Seal Cutting / Resealing",
    "Weighment & VGM Certification",
    "Joint Customs/Insurance Survey",
    "Container Washing & Cleaning",
    "Scrap Radiation Scanning",
]


def canonicalize_container_type(val: Optional[str]) -> Optional[str]:
    """Resolves input string into business canonical Container Type."""
    if not val:
        return None
    s = str(val).strip()
    s_norm = s.lower().replace("_", " ").replace("-", " ")
    for canonical in CANONICAL_CONTAINER_TYPES:
        c_norm = canonical.lower()
        if s_norm == c_norm:
            return canonical
    for canonical in CANONICAL_CONTAINER_TYPES:
        c_norm = canonical.lower()
        if s_norm in c_norm or c_norm in s_norm:
            return canonical
    if "transshipment" in s_norm or "transhipment" in s_norm:
        return "Transhipment"
    if "bonded" in s_norm:
        return "Bond"
    return s


def canonicalize_movement_category(val: Optional[str]) -> Optional[str]:
    """Resolves input string into business canonical Movement Category."""
    if not val:
        return None
    s = str(val).strip()
    s_norm = s.lower().replace("_", " ").replace("-", " ")
    for canonical in CANONICAL_MOVEMENT_CATEGORIES:
        c_norm = canonical.lower()
        if s_norm == c_norm:
            return canonical
    for canonical in CANONICAL_MOVEMENT_CATEGORIES:
        c_norm = canonical.lower()
        if s_norm in c_norm or c_norm in s_norm:
            return canonical
    if "loaded" in s_norm and "out" in s_norm:
        return "Loaded Out"
    if "loaded" in s_norm and "in" in s_norm:
        return "Loaded In"
    if "empty" in s_norm and "out" in s_norm:
        return "Empty Out"
    if "empty" in s_norm and "in" in s_norm:
        return "Empty In"
    if "cfs" in s_norm and "destuff" in s_norm:
        return "CFS Destuffing"
    if "factory" in s_norm and "destuff" in s_norm:
        return "Factory Destuffing"
    if "dock" in s_norm and "stuff" in s_norm:
        return "Dock Stuffing"
    if "factory" in s_norm and "stuff" in s_norm:
        return "Factory Stuffing"
    if "internal" in s_norm or "shifting" in s_norm:
        return "Internal Shifting"
    if "rail" in s_norm:
        return "Rail Movement"
    if "port" in s_norm:
        return "Port Movement"
    if "party" in s_norm:
        return "Party Movement"
    if "cfs" in s_norm and "move" in s_norm:
        return "CFS Movement"
    return s


def canonicalize_special_handling(val: Optional[str]) -> Optional[str]:
    """Resolves input string into business canonical Special Handling."""
    if not val:
        return None
    s = str(val).strip()
    s_norm = s.lower().replace("_", " ")
    for canonical in CANONICAL_SPECIAL_HANDLING:
        c_norm = canonical.lower()
        if s_norm == c_norm:
            return canonical
    for canonical in CANONICAL_SPECIAL_HANDLING:
        c_norm = canonical.lower()
        if s_norm in c_norm or c_norm in s_norm:
            return canonical
    if "heavy" in s_norm or "25" in s_norm or "heavy lift" in s_norm:
        return "Heavy Lift (> 25 MT)"
    if "odc" in s_norm or "dimensional" in s_norm:
        return "Over-Dimensional Cargo (ODC)"
    if "pti" in s_norm or "pre trip" in s_norm or "pre-trip" in s_norm:
        return "Pre-Trip Inspection (PTI)"
    if "reefer" in s_norm or "plug" in s_norm or "temperature" in s_norm:
        return "Reefer Plug-In & Monitoring"
    if "tarpaulin" in s_norm or "covering" in s_norm:
        return "Tarpaulin Covering & Lashing"
    if "lashing" in s_norm or "choking" in s_norm or "securing" in s_norm:
        return "Lashing, Choking & Securing"
    if "fumigation" in s_norm:
        return "Fumigation & De-Fumigation"
    if "seal" in s_norm:
        return "Seal Cutting / Resealing"
    if "weighment" in s_norm or "vgm" in s_norm:
        return "Weighment & VGM Certification"
    if "customs" in s_norm or "survey" in s_norm or "insurance" in s_norm or "exam" in s_norm:
        return "Joint Customs/Insurance Survey"
    if "washing" in s_norm or "cleaning" in s_norm:
        return "Container Washing & Cleaning"
    if "radiation" in s_norm or "scrap" in s_norm:
        return "Scrap Radiation Scanning"
    return s


class TaskRuleModel(BaseModel):
    id: str = ""
    name: str = ""
    category: str = "Container Types"  # "Container Types", "Movement Categories", "Special Handling"
    description: Optional[str] = None
    container_types: List[str] = Field(default_factory=list)
    container_sizes: List[str] = Field(default_factory=list)
    movement_categories: List[str] = Field(default_factory=list)
    special_handling: List[str] = Field(default_factory=list)
    blocks: List[str] = Field(default_factory=list)
    slots: Any = Field(default_factory=list)
    parking_locations: List[str] = Field(default_factory=list)
    parking_locations_by_block: Dict[str, List[str]] = Field(default_factory=dict)
    bay_name: Optional[str] = None
    parking_location_name: Optional[str] = None
    ground_slots: int = 0
    priority: str = "Medium"  # Critical, High, Medium, Low
    active: bool = True
    is_deleted: bool = False

    @model_validator(mode="before")
    @classmethod
    def normalize_rule_input(cls, data: Any) -> Any:
        if isinstance(data, dict):
            if "rule_name" in data and "name" not in data:
                data["name"] = data.pop("rule_name")
            if "ruleName" in data and "name" not in data:
                data["name"] = data.pop("ruleName")
            if "rule_priority" in data and "priority" not in data:
                data["priority"] = data.pop("rule_priority")
        return data

    @classmethod
    def from_api_dict(cls, data: Dict[str, Any]) -> "TaskRuleModel":
        """Builds from /yardops/api/rules item."""
        blocks = data.get("blocks") or []
        if isinstance(blocks, str):
            try:
                blocks = json.loads(blocks)
            except Exception:
                blocks = [blocks]

        slots = data.get("slots") or {}
        if isinstance(slots, str):
            try:
                slots = json.loads(slots)
            except Exception:
                slots = {}

        parking_locs = data.get("parkingLocations") or data.get("parking_locations") or []
        if isinstance(parking_locs, str):
            try:
                parking_locs = json.loads(parking_locs)
            except Exception:
                parking_locs = [parking_locs]

        parking_by_block = data.get("parkingLocationsByBlock") or data.get("parking_locations_by_block") or {}
        if isinstance(parking_by_block, str):
            try:
                parking_by_block = json.loads(parking_by_block)
            except Exception:
                parking_by_block = {}

        if isinstance(parking_by_block, dict):
            for blk_key, loc_list in parking_by_block.items():
                blk_str = str(blk_key).strip()
                if blk_str and blk_str not in blocks:
                    blocks.append(blk_str)
                if isinstance(loc_list, list):
                    for loc in loc_list:
                        loc_str = str(loc).strip()
                        if loc_str and loc_str not in parking_locs:
                            parking_locs.append(loc_str)
            if not slots:
                slots = parking_by_block

        raw_c_types = data.get("containerTypes") or data.get("container_types") or []
        raw_m_cats = data.get("movementCategories") or data.get("movement_categories") or []
        raw_s_hands = data.get("specialHandling") or data.get("special_handling") or []

        c_types = [canonicalize_container_type(x) or str(x) for x in (raw_c_types if isinstance(raw_c_types, list) else [raw_c_types]) if x]
        m_cats = [canonicalize_movement_category(x) or str(x) for x in (raw_m_cats if isinstance(raw_m_cats, list) else [raw_m_cats]) if x]
        s_hands = [canonicalize_special_handling(x) or str(x) for x in (raw_s_hands if isinstance(raw_s_hands, list) else [raw_s_hands]) if x]

        return cls(
            id=str(data.get("id") or ""),
            name=str(data.get("name") or ""),
            category=str(data.get("category") or "Container Types"),
            description=data.get("description"),
            container_types=c_types,
            container_sizes=data.get("containerSizes") or data.get("container_sizes") or [],
            movement_categories=m_cats,
            special_handling=s_hands,
            blocks=blocks,
            slots=slots,
            parking_locations=parking_locs,
            parking_locations_by_block=parking_by_block,
            bay_name=data.get("bayName") or data.get("bay_name"),
            parking_location_name=data.get("parkingLocationName") or data.get("parking_location_name"),
            ground_slots=int(data.get("groundSlots") or data.get("ground_slots") or 0),
            priority=str(data.get("priority") or "Medium"),
            active=bool(data.get("active", True)),
            is_deleted=bool(data.get("isDeleted", False)),
        )

    @classmethod
    def from_db_row(cls, row: Dict[str, Any]) -> "TaskRuleModel":
        """Builds from cfs_yardops.task_rules database record."""
        def _parse_json(val, default):
            if not val:
                return default
            if isinstance(val, (list, dict)):
                return val
            try:
                return json.loads(val)
            except Exception:
                return default

        parsed_by_block = _parse_json(row.get("parking_locations_by_block_json"), {})
        parsed_slots = _parse_json(row.get("slots_json"), {})
        parsed_locs = _parse_json(row.get("parking_locations_json"), [])
        parsed_blocks = _parse_json(row.get("blocks_json"), [])

        if isinstance(parsed_by_block, dict):
            for blk_key, loc_list in parsed_by_block.items():
                blk_str = str(blk_key).strip()
                if blk_str and blk_str not in parsed_blocks:
                    parsed_blocks.append(blk_str)
                if isinstance(loc_list, list):
                    for loc in loc_list:
                        loc_str = str(loc).strip()
                        if loc_str and loc_str not in parsed_locs:
                            parsed_locs.append(loc_str)
            if not parsed_slots:
                parsed_slots = parsed_by_block

        db_c_types = _parse_json(row.get("container_types_json"), [])
        db_m_cats = _parse_json(row.get("movement_categories_json"), [])
        db_s_hands = _parse_json(row.get("special_handling_json"), [])

        c_types = [canonicalize_container_type(x) or str(x) for x in (db_c_types if isinstance(db_c_types, list) else [db_c_types]) if x]
        m_cats = [canonicalize_movement_category(x) or str(x) for x in (db_m_cats if isinstance(db_m_cats, list) else [db_m_cats]) if x]
        s_hands = [canonicalize_special_handling(x) or str(x) for x in (db_s_hands if isinstance(db_s_hands, list) else [db_s_hands]) if x]

        return cls(
            id=str(row.get("id") or ""),
            name=str(row.get("name") or ""),
            category=str(row.get("category") or "Container Types"),
            description=row.get("description"),
            container_types=c_types,
            container_sizes=_parse_json(row.get("container_sizes_json"), []),
            movement_categories=m_cats,
            special_handling=s_hands,
            blocks=parsed_blocks,
            slots=parsed_slots,
            parking_locations=parsed_locs,
            parking_locations_by_block=parsed_by_block,
            bay_name=row.get("bay_name"),
            parking_location_name=row.get("parking_location_name"),
            ground_slots=int(row.get("ground_slots") or 0),
            priority=str(row.get("priority") or "Medium"),
            active=bool(row.get("active", True)),
            is_deleted=bool(row.get("is_deleted", False)),
        )


class RuleEvaluator:
    """Matches active CFS rules against container attributes and manages priority bonuses."""

    PRIORITY_WEIGHTS = {
        "critical": 4,
        "high": 3,
        "medium": 2,
        "low": 1
    }

    PRIORITY_BONUSES = {
        "critical": 60.0,
        "high": 50.0,
        "medium": 40.0,
        "low": 30.0
    }

    BLOCK_BONUS = 15.0

    @staticmethod
    def _normalize(val: Optional[str]) -> str:
        if not val:
            return ""
        return val.strip().lower().replace("_", " ")

    @classmethod
    def match_rules(
        cls,
        rules: List[TaskRuleModel],
        container_type: Optional[str] = None,
        movement_category: Optional[str] = None,
        special_handling: Optional[str] = None,
        container_size: Optional[int] = None,
        cargo_type: Optional[str] = None,
        is_reefer: bool = False,
        requires_power: bool = False,
        hold_type: Optional[str] = None,
        is_oog: bool = False,
        task_purpose: Optional[str] = None,
        weight_kg: Optional[float] = None,
    ) -> List[TaskRuleModel]:
        """Finds all active rules matching the container's attributes, ordered by priority."""
        if not rules:
            return []

        c_type_canon = canonicalize_container_type(container_type)
        m_cat_canon = canonicalize_movement_category(movement_category)
        s_hand_canon = canonicalize_special_handling(special_handling)

        c_type = cls._normalize(c_type_canon or container_type)
        m_cat = cls._normalize(m_cat_canon or movement_category)
        s_hand = cls._normalize(s_hand_canon or special_handling)
        cg_type = cls._normalize(cargo_type)
        h_type = cls._normalize(hold_type)
        t_purp = cls._normalize(task_purpose)

        # Inferred traits
        is_reefer_effective = (
            is_reefer
            or requires_power
            or s_hand_canon == "Reefer Plug-In & Monitoring"
            or "reefer" in c_type
            or "reefer" in cg_type
            or "temperature" in s_hand
        )
        is_hazmat_effective = "hazmat" in cg_type or "hazardous" in s_hand or "dg" in s_hand
        is_hold_effective = (h_type not in ("", "none")) or "hold" in s_hand
        is_exam_effective = (
            s_hand_canon == "Joint Customs/Insurance Survey"
            or "exam" in s_hand
            or "customs_exam" in t_purp
            or "inspection" in s_hand
            or "survey" in s_hand
        )
        is_oog_effective = (
            is_oog
            or s_hand_canon == "Over-Dimensional Cargo (ODC)"
            or "oog" in cg_type
            or "odc" in s_hand
            or "dimensional" in s_hand
            or "flat rack" in c_type
            or "open top" in c_type
        )
        is_empty_effective = (
            c_type_canon == "Empty"
            or m_cat_canon in ("Empty In", "Empty Out")
            or "empty" in m_cat
            or "empty" in cg_type
            or "empty" in c_type
        )
        is_heavy_effective = (
            s_hand_canon == "Heavy Lift (> 25 MT)"
            or (weight_kg is not None and weight_kg >= 24000.0)
            or ("heavy" in s_hand)
            or ("heavy" in cg_type)
        )

        size_key = f"{container_size} FT" if container_size else ""

        matched: List[TaskRuleModel] = []

        for r in rules:
            if not r.active or r.is_deleted:
                continue

            # 1. Size constraint check: if rule specifies container sizes, container must match
            if r.container_sizes and size_key:
                sizes_norm = [s.strip().upper() for s in r.container_sizes]
                if size_key.upper() not in sizes_norm:
                    continue

            # 2. Check Container Type: if specified on rule, container must match
            type_matched = True
            if r.container_types:
                type_matched = False
                rule_types_canon = {canonicalize_container_type(ct) for ct in r.container_types if canonicalize_container_type(ct)}
                rule_types_norm = {cls._normalize(canonicalize_container_type(ct) or ct) for ct in r.container_types if ct}

                if c_type_canon:
                    # Explicit container type is present on container: MUST strictly match rule's types
                    if c_type_canon in rule_types_canon or c_type in rule_types_norm:
                        type_matched = True
                    elif any(rt in c_type or c_type in rt for rt in rule_types_norm if rt):
                        type_matched = True
                else:
                    # Container type not explicitly provided: fallback to inferring from traits / other fields
                    for ct in r.container_types:
                        ct_canon = canonicalize_container_type(ct)
                        ct_norm = cls._normalize(ct_canon or ct)
                        if ct_norm and (
                            (m_cat and (ct_norm in m_cat or m_cat in ct_norm)) or
                            (cg_type and (ct_norm in cg_type or cg_type in ct_norm)) or
                            (t_purp and (ct_norm in t_purp or t_purp in ct_norm))
                        ):
                            type_matched = True
                            break
                        if is_reefer_effective and "reefer" in ct_norm:
                            type_matched = True
                            break
                        if is_empty_effective and "empty" in ct_norm:
                            type_matched = True
                            break
                        if "open top" in ct_norm and "open top" in c_type:
                            type_matched = True
                            break
                        if "flat rack" in ct_norm and "flat rack" in c_type:
                            type_matched = True
                            break
                        if "tank" in ct_norm and ("tank" in c_type or "iso" in c_type):
                            type_matched = True
                            break
                if not type_matched:
                    continue

            # 3. Check Movement Category: if specified on rule, container must match
            movement_matched = True
            if r.movement_categories:
                movement_matched = False
                rule_m_canon = {canonicalize_movement_category(mc) for mc in r.movement_categories if canonicalize_movement_category(mc)}
                rule_m_norm = {cls._normalize(canonicalize_movement_category(mc) or mc) for mc in r.movement_categories if mc}

                if m_cat_canon:
                    # Explicit movement category is present on container: MUST strictly match rule's movement categories
                    if m_cat_canon in rule_m_canon or m_cat in rule_m_norm:
                        movement_matched = True
                    elif any(rm in m_cat or m_cat in rm for rm in rule_m_norm if rm):
                        movement_matched = True
                else:
                    for mc in r.movement_categories:
                        mc_canon = canonicalize_movement_category(mc)
                        mc_norm = cls._normalize(mc_canon or mc)
                        if mc_norm and (
                            (c_type and (mc_norm in c_type or c_type in mc_norm)) or
                            (cg_type and (mc_norm in cg_type or cg_type in mc_norm))
                        ):
                            movement_matched = True
                            break
                        if is_empty_effective and "empty" in mc_norm:
                            movement_matched = True
                            break
                        if "dpd" in mc_norm and ("dpd" in m_cat or "direct port" in m_cat):
                            movement_matched = True
                            break
                        if "transshipment" in mc_norm and ("transshipment" in m_cat or "transhipment" in m_cat):
                            movement_matched = True
                            break
                if not movement_matched:
                    continue

            # 4. Check Special Handling: if specified on rule, container must match
            special_matched = True
            if r.special_handling:
                special_matched = False
                rule_sh_canon = {canonicalize_special_handling(sh) for sh in r.special_handling if canonicalize_special_handling(sh)}
                rule_sh_norm = {cls._normalize(canonicalize_special_handling(sh) or sh) for sh in r.special_handling if sh}

                if s_hand_canon and (s_hand_canon in rule_sh_canon or s_hand in rule_sh_norm):
                    special_matched = True
                else:
                    for sh in r.special_handling:
                        sh_canon = canonicalize_special_handling(sh)
                        sh_norm = cls._normalize(sh_canon or sh)
                        if s_hand and (sh_norm in s_hand or s_hand in sh_norm):
                            special_matched = True
                            break
                        if is_heavy_effective and (sh_canon == "Heavy Lift (> 25 MT)" or "heavy" in sh_norm):
                            special_matched = True
                            break
                        if is_reefer_effective and (sh_canon == "Reefer Plug-In & Monitoring" or "temperature" in sh_norm or "reefer" in sh_norm):
                            special_matched = True
                            break
                        if is_oog_effective and (sh_canon == "Over-Dimensional Cargo (ODC)" or "odc" in sh_norm):
                            special_matched = True
                            break
                        if is_exam_effective and (sh_canon == "Joint Customs/Insurance Survey" or "exam" in sh_norm):
                            special_matched = True
                            break
                        if is_hazmat_effective and ("hazardous" in sh_norm or "dg" in sh_norm):
                            special_matched = True
                            break
                        if is_hold_effective and "hold" in sh_norm:
                            special_matched = True
                            break
                if not special_matched:
                    continue

            # 5. Check Category Tab alignment if specified on the rule
            if r.category:
                cat_norm = cls._normalize(r.category)
                if cat_norm in ("container types", "containertypes") and r.container_types and not type_matched:
                    continue
                if cat_norm in ("movement categories", "movementcategories") and r.movement_categories and not movement_matched:
                    continue
                if cat_norm in ("special handling", "specialhandling") and r.special_handling and not special_matched:
                    continue

            # Rule passed all applicable criteria
            has_any_criteria = bool(
                r.container_sizes or r.container_types or r.movement_categories
                or r.special_handling or r.blocks or r.slots or r.parking_locations
            )
            if has_any_criteria:
                matched.append(r)

        # Sort by priority and rule specificity:
        # Rules with higher priority rank first. Within the same priority,
        # rules that specifically match more criteria (special handling, movement category, container type, size)
        # take precedence over generic block/size rules.
        def _rule_score(r: TaskRuleModel) -> Tuple[int, int]:
            prio_val = cls.PRIORITY_WEIGHTS.get(r.priority.strip().lower(), 1)
            specificity = 0
            if r.special_handling:
                specificity += 20
            if r.movement_categories:
                specificity += 10
            if r.container_types:
                specificity += 10
            if r.container_sizes:
                specificity += 5
            return (prio_val, specificity)

        matched.sort(key=_rule_score, reverse=True)
        return matched

    @classmethod
    def extract_rule_allocations(
        cls,
        matched_rules: List[TaskRuleModel]
    ) -> Tuple[Set[str], Set[str], Set[str], bool, Optional[TaskRuleModel]]:
        """
        Extracts:
        1. exact_locations: full location names e.g. {"B-2-B-G", "B-1-A-G"}
        2. base_slots: base slot coordinates e.g. {"B-2-B", "B-1-A"}
        3. allocated_blocks: bay/block letters e.g. {"B", "A"}
        4. is_critical: True if highest priority rule is Critical
        5. primary_rule: the top-priority matched rule
        """
        exact_locations: Set[str] = set()
        base_slots: Set[str] = set()
        allocated_blocks: Set[str] = set()
        is_critical = False
        primary_rule = matched_rules[0] if matched_rules else None

        for rule in matched_rules:
            if rule.priority.strip().lower() == "critical":
                is_critical = True

            # Blocks
            for b in rule.blocks:
                b_clean = b.strip().upper()
                if b_clean:
                    allocated_blocks.add(b_clean)

            if rule.bay_name:
                allocated_blocks.add(rule.bay_name.strip().upper())

            # Parking locations list
            for loc in rule.parking_locations:
                loc_clean = loc.strip().upper()
                if not loc_clean:
                    continue
                exact_locations.add(loc_clean)
                parts = loc_clean.split("-")
                if len(parts) >= 3:
                    base_slots.add(f"{parts[0]}-{parts[1]}-{parts[2]}")
                    allocated_blocks.add(parts[0])

            # Slots dict
            if isinstance(rule.slots, dict):
                for blk, slot_list in rule.slots.items():
                    allocated_blocks.add(blk.strip().upper())
                    if isinstance(slot_list, list):
                        for s in slot_list:
                            s_clean = s.strip().upper()
                            if s_clean:
                                exact_locations.add(s_clean)
                                parts = s_clean.split("-")
                                if len(parts) >= 3:
                                    base_slots.add(f"{parts[0]}-{parts[1]}-{parts[2]}")

            # Parking locations by block dict
            if isinstance(rule.parking_locations_by_block, dict):
                for blk, loc_list in rule.parking_locations_by_block.items():
                    blk_clean = str(blk).strip().upper()
                    if blk_clean:
                        allocated_blocks.add(blk_clean)
                    if isinstance(loc_list, list):
                        for s in loc_list:
                            s_clean = str(s).strip().upper()
                            if s_clean:
                                exact_locations.add(s_clean)
                                parts = s_clean.split("-")
                                if len(parts) >= 3:
                                    base_slots.add(f"{parts[0]}-{parts[1]}-{parts[2]}")

        return exact_locations, base_slots, allocated_blocks, is_critical, primary_rule

    @classmethod
    def evaluate_candidate_for_rules(
        cls,
        candidate_location: str,
        bay: str,
        physical_spot_names: List[str],
        logical_location: Optional[str],
        odd_location: Optional[str],
        exact_locations: Set[str],
        base_slots: Set[str],
        allocated_blocks: Set[str],
        matched_rules: List[TaskRuleModel]
    ) -> Tuple[float, Optional[TaskRuleModel], str]:
        """
        Calculates cost bonus and explanation if candidate matches rule allocations.
        Returns: (cost_reduction_bonus, winning_rule, rule_explanation)
        """
        if not matched_rules:
            return 0.0, None, ""

        c_loc = candidate_location.strip().upper()
        log_loc = (logical_location or "").strip().upper()
        odd_loc = (odd_location or "").strip().upper()
        bay_clean = bay.strip().upper()

        cand_identifiers = {c_loc, log_loc, odd_loc}
        cand_identifiers.update(name.strip().upper() for name in physical_spot_names)

        # Generate base slot names (without tier)
        cand_bases = set()
        for ident in list(cand_identifiers):
            if ident:
                parts = ident.split("-")
                if len(parts) >= 3:
                    cand_bases.add(f"{parts[0]}-{parts[1]}-{parts[2]}")

        # Check exact slot match against rules in priority order
        for rule in matched_rules:
            rule_slots = set()
            for s in rule.parking_locations:
                rule_slots.add(s.strip().upper())
            if isinstance(rule.slots, dict):
                for s_list in rule.slots.values():
                    if isinstance(s_list, list):
                        for s in s_list:
                            rule_slots.add(s.strip().upper())
            if isinstance(rule.parking_locations_by_block, dict):
                for s_list in rule.parking_locations_by_block.values():
                    if isinstance(s_list, list):
                        for s in s_list:
                            rule_slots.add(str(s).strip().upper())

            rule_bases = {f"{p.split('-')[0]}-{p.split('-')[1]}-{p.split('-')[2]}" for p in rule_slots if len(p.split("-")) >= 3}

            matching_spots = [
                name for name in physical_spot_names
                if name.strip().upper() in rule_slots
                or any(name.strip().upper().startswith(rb) for rb in rule_bases)
            ]
            is_direct_slot_match = bool(
                cand_identifiers.intersection(rule_slots)
                or cand_bases.intersection(rule_bases)
                or matching_spots
            )
            if is_direct_slot_match:
                prio_key = rule.priority.strip().lower()
                base_bonus = cls.PRIORITY_BONUSES.get(prio_key, 40.0)
                is_full = len(physical_spot_names) > 1 and len(matching_spots) == len(physical_spot_names)
                if is_full or len(physical_spot_names) <= 1:
                    bonus = 80.0 + base_bonus
                    exp = f"Priority Rule Match: '{rule.name}' ({rule.category}, Priority {rule.priority}) designates full slot {candidate_location}."
                else:
                    bonus = 40.0 + base_bonus
                    exp = f"Priority Rule Match: '{rule.name}' ({rule.category}, Priority {rule.priority}) designates partial slot {candidate_location}."
                return bonus, rule, exp

        # If no exact slot match, check block-level assignment
        for rule in matched_rules:
            rule_blks = {b.strip().upper() for b in rule.blocks}
            if rule.bay_name:
                rule_blks.add(rule.bay_name.strip().upper())

            if bay_clean in rule_blks:
                prio_key = rule.priority.strip().lower()
                bonus = cls.BLOCK_BONUS + cls.PRIORITY_WEIGHTS.get(prio_key, 1) * 5.0
                exp = f"Rule Block Match: '{rule.name}' designates Block {bay_clean}."
                return bonus, rule, exp

        return 0.0, None, ""
