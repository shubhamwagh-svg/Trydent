"""
Domain models and data contracts for the CFS SmartYard AI Parking Agent.
Aligned with CFS.YardOps database schema and Rev3 specification.
"""
from __future__ import annotations
from enum import Enum, IntEnum
from typing import List, Optional, Dict, Any, Tuple
from datetime import datetime, timezone
from pydantic import BaseModel, Field, model_validator
import uuid

class ContainerSize(IntEnum):
    FT20 = 20
    FT40 = 40
    FT45 = 45

    @classmethod
    def from_input(cls, val: Any) -> "ContainerSize":
        if isinstance(val, (int, float)):
            ival = int(val)
            if ival in (20, 40, 45):
                return cls(ival)
        if isinstance(val, str):
            clean = val.strip().upper().replace("FT", "").replace("'", "")
            if clean in ("20", "20FT"):
                return cls.FT20
            if clean in ("40", "40FT"):
                return cls.FT40
            if clean in ("45", "45FT"):
                return cls.FT45
        raise ValueError(f"Unsupported container size: {val}. Must be 20, 40, or 45.")

class ScenarioType(str, Enum):
    GATE_IN_ARRIVAL = "GATE_IN_ARRIVAL"
    GATE_OUT_RETRIEVAL = "GATE_OUT_RETRIEVAL"
    HOUSEKEEPING_DEFRAG = "HOUSEKEEPING_DEFRAG"
    CUSTOMS_EXAMINATION = "CUSTOMS_EXAMINATION"
    REEFER_STORAGE = "REEFER_STORAGE"
    HAZMAT_STORAGE = "HAZMAT_STORAGE"

class CargoType(str, Enum):
    DRY = "DRY"
    REEFER = "REEFER"
    HAZMAT = "HAZMAT"
    OOG = "OOG"
    EMPTY = "EMPTY"

class HoldType(str, Enum):
    NONE = "NONE"
    CUSTOMS = "CUSTOMS"
    REGULATORY = "REGULATORY"
    SECURITY = "SECURITY"
    SYSTEM = "SYSTEM"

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

class Coordinate(BaseModel):
    lat: float
    lon: float

class ContainerInfo(BaseModel):
    container_number: str
    size: ContainerSize = ContainerSize.FT20
    cargo_type: CargoType = CargoType.DRY
    weight_kg: float = 15000.0
    is_reefer: bool = False
    requires_power: bool = False
    imo_class: Optional[str] = None
    hold_type: HoldType = HoldType.NONE
    etd: Optional[datetime] = None
    line_operator: Optional[str] = None
    task_purpose: str = "PARK"
    is_oog: bool = False
    # Dynamic CFS operational cycle and rule matching fields
    container_type: Optional[str] = None
    movement_category: Optional[str] = None
    special_handling: Optional[str] = None
    task_type: Optional[str] = None
    # Source-completeness flags are used by the production API. The pure engine
    # remains usable in deterministic unit tests and offline simulations.
    size_verified: bool = False
    weight_verified: bool = False
    cargo_verified: bool = False
    hold_verified: bool = False

    @model_validator(mode="before")
    @classmethod
    def handle_weight_alias(cls, data: Any) -> Any:
        if isinstance(data, dict):
            if "weight" in data and "weight_kg" not in data:
                data["weight_kg"] = data.pop("weight")
        return data

class ParkingSpot(BaseModel):
    id: str = Field(default_factory=lambda: str(uuid.uuid4()))
    name: str  # Canonical physical 20FT footprint name: e.g. "B-25-F"
    bay: str   # e.g. "B"
    stack_number: int  # Physical odd number e.g. 25
    row_code: str      # e.g. "F"
    max_tier: int = 4
    is_active: bool = True
    is_reefer_equipped: bool = False
    is_hazmat_approved: bool = False
    is_oog_approved: bool = False
    supports_45ft: bool = False
    is_customs_exam_zone: bool = False
    allowed_line_operators: List[str] = Field(default_factory=list)
    route_accessible: bool = True
    sensor_online: bool = True
    is_blocked: bool = False
    ground_bearing_ok: bool = True
    fire_lane_clear: bool = True
    max_container_weight_kg: float = 45000.0
    state_updated_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))
    policy_verified: bool = False
    row_depth_index: int = 1
    is_wall_backed: bool = False
    approach_side: str = "NORTH"
    active_containers: Optional[int] = None  # Live count of unreleased containers on this physical spot
    center: Coordinate
    boundary: List[Coordinate] = Field(default_factory=list)

class PlacementCell(BaseModel):
    id: str = Field(default_factory=lambda: str(uuid.uuid4()))
    placement_id: str
    parking_spot_id: str
    tier: int
    occupied_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))
    released_at: Optional[datetime] = None

class ContainerPlacement(BaseModel):
    id: str = Field(default_factory=lambda: str(uuid.uuid4()))
    container_number: str
    size: ContainerSize
    bay: str
    logical_stack: int
    row_code: str
    tier: int
    parking_location: str  # Full canonical location: e.g. "B-26-F-1"
    weight_kg: float = 15000.0
    cargo_type: CargoType = CargoType.DRY
    # Authoritative completeness flags. Production cascading only auto-relocates
    # blockers when both weight and cargo classification are known.
    weight_verified: bool = False
    cargo_verified: bool = False
    hold_verified: bool = False
    hold_type: HoldType = HoldType.NONE
    etd: Optional[datetime] = None
    center_point: Optional[Coordinate] = None
    placed_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))
    removed_at: Optional[datetime] = None
    container_type: Optional[str] = None
    movement_category: Optional[str] = None
    special_handling: Optional[str] = None
    task_status: Optional[str] = None
    is_reservation: bool = False
    is_inventory_record: bool = False
    cells: List[PlacementCell] = Field(default_factory=list)

    @property
    def is_active(self) -> bool:
        return self.removed_at is None

class SlotReservation(BaseModel):
    reservation_id: str = Field(default_factory=lambda: str(uuid.uuid4()))
    recommendation_id: Optional[str] = None
    parking_location: str
    tier: int
    physical_spot_ids: List[str]
    container_number: str
    size: ContainerSize = ContainerSize.FT20
    created_at: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))
    expires_at: datetime

class EquipmentStatus(str, Enum):
    FREE = "FREE"
    BUSY = "BUSY"
    MAINTENANCE = "MAINTENANCE"
    OFFLINE = "OFFLINE"

class ReachStacker(BaseModel):
    equipment_id: str
    name: str
    status: EquipmentStatus = EquipmentStatus.FREE
    spreader_capabilities: List[ContainerSize] = Field(default_factory=lambda: [ContainerSize.FT20, ContainerSize.FT40])
    current_spreader_mode: ContainerSize = ContainerSize.FT20
    current_coordinate: Coordinate = Field(default_factory=lambda: Coordinate(lat=18.9032, lon=73.0468))
    assigned_bay: Optional[str] = None
    fuel_percent: float = 85.0

class CandidateScoreBreakdown(BaseModel):
    travel_cost: float = Field(description="Normalized travel / distance cost [0,1]")
    rehandle_cost: float = Field(description="Risk of future unstacking / blocking [0,1]")
    departure_cost: float = Field(description="Outbound transit accessibility [0,1]")
    congestion_cost: float = Field(description="Current traffic density in block [0,1]")
    fragmentation_cost: float = Field(description="Penalty for splitting 40FT contiguous twin slots [0,1]")
    energy_cost: float = Field(description="Lifting & machine energy [0,1]")
    total_cost: float = Field(description="Weighted total score (lower is better, 0-100)")

class RecommendationCandidate(BaseModel):
    candidate_id: str = Field(default_factory=lambda: str(uuid.uuid4()))
    rank: int = 0
    ai_score: float = Field(default=0.0, description="Human-facing efficiency score 0-100; higher is better")
    parking_location: str  # e.g. "B-26-F-G" or "A-1-A-G"
    odd_parking_location: Optional[str] = Field(default=None, description="Odd stack spot for 40FT pairing, e.g. A-1-A-G")
    paired_odd_location: Optional[str] = Field(default=None, description="Companion odd stack spot with matching row, e.g. A-3-A-G")
    logical_40ft_location: Optional[str] = Field(default=None, description="Logical 40FT block name, e.g. A-2-A-G")
    tier: int
    tier_code: str = "G"
    logical_stack: int
    bay: str
    row_code: str
    physical_spot_names: List[str]
    physical_spot_ids: List[str]
    center_coord: Coordinate
    distance_meters: float
    score: CandidateScoreBreakdown
    hard_checks: Dict[str, bool] = Field(default_factory=dict)
    explanation: str
    is_nearest: bool = False
    is_recommended: bool = False
    assigned_stacker: Optional[ReachStacker] = None
    stacker_distance_meters: Optional[float] = None
    matched_rule_id: Optional[str] = None
    matched_rule_name: Optional[str] = None
    matched_rule_priority: Optional[str] = None
    matched_rules: List[str] = Field(default_factory=list)

class CascadingStep(BaseModel):
    step_number: int
    buffer_recommendation_id: Optional[str] = None
    blocker_container_number: str
    blocker_size: int
    blocker_weight_kg: float
    current_location: str
    current_tier: int
    current_coordinates: Optional[Coordinate] = None
    recommended_buffer_slot: Optional[str] = None
    buffer_coordinates: Optional[Coordinate] = None
    suggested_buffer_slots: List[RecommendationCandidate] = Field(default_factory=list)
    instruction: str

class PickResult(BaseModel):
    cascade_plan_id: Optional[str] = None
    plan_expires_at: Optional[datetime] = None
    container_number: str
    parking_location: str
    size: ContainerSize
    tier: int
    tier_code: str = "G"
    physical_spot_ids: List[str]
    is_blocked: bool
    can_pick_immediately: bool = True
    total_blockers: int = 0
    blocking_containers: List[ContainerPlacement] = Field(default_factory=list)
    cascade_moves_required: int = 0
    cascading_steps: List[CascadingStep] = Field(default_factory=list)
    instructions: List[str] = Field(default_factory=list)

CascadingStep.model_rebuild()
PickResult.model_rebuild()
