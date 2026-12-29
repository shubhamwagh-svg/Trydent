"""Production FastAPI host for the CFS Parking Decision Service."""
from __future__ import annotations

import asyncio
import logging
import uuid
from contextlib import asynccontextmanager
from datetime import datetime, timedelta, timezone
from pathlib import Path
from typing import Any, Dict, List, Optional

from fastapi import Depends, FastAPI, Header, HTTPException, Query, Request, Response, status
from fastapi.middleware.cors import CORSMiddleware
from fastapi.middleware.gzip import GZipMiddleware
from fastapi.openapi.utils import get_openapi
from fastapi.responses import HTMLResponse, JSONResponse
from pydantic import BaseModel, Field, model_validator

try:
    from config import config
    from db.gate_repository import GateReadRepository
    from db.persistence import PostgresDecisionStore
    from db.repository import YardOpsRepository
    from engine.external_sync import SmartYardExternalSynchronizer
    from engine.models import (
        CargoType, CascadingStep, ContainerInfo, ContainerSize, Coordinate, EquipmentStatus,
        HoldType, PickResult, ReachStacker, RecommendationCandidate, ScenarioType,
    )
    from engine.parking_agent import SmartYardAIParkingAgent
    from engine.rule_evaluator import (
        canonicalize_container_type, canonicalize_movement_category, canonicalize_special_handling,
    )
    from security.auth import authenticate_request, authorize_management_request
    from services.state import StateCoordinator
except ImportError:  # pragma: no cover
    from ..config import config
    from ..db.gate_repository import GateReadRepository
    from ..db.persistence import PostgresDecisionStore
    from ..db.repository import YardOpsRepository
    from ..engine.external_sync import SmartYardExternalSynchronizer
    from ..engine.models import (
        CargoType, CascadingStep, ContainerInfo, ContainerSize, Coordinate, EquipmentStatus,
        HoldType, PickResult, ReachStacker, RecommendationCandidate, ScenarioType,
    )
    from ..engine.parking_agent import SmartYardAIParkingAgent
    from ..security.auth import authenticate_request, authorize_management_request
    from ..services.state import StateCoordinator

logging.basicConfig(
    level=getattr(logging, __import__("os").getenv("LOG_LEVEL", "INFO").upper(), logging.INFO),
    format="%(asctime)s %(levelname)s %(name)s %(message)s",
)
logger = logging.getLogger("ParkingAI.API")

agent = SmartYardAIParkingAgent()
repo = YardOpsRepository()
sync_service = SmartYardExternalSynchronizer()
state_service = StateCoordinator(agent, repo, sync_service)
decision_store = PostgresDecisionStore()
gate_repo = GateReadRepository()
_stop_event = asyncio.Event()


async def _background_refresh() -> None:
    while not _stop_event.is_set():
        try:
            await asyncio.to_thread(state_service.refresh, False)
            if decision_store.enabled:
                await asyncio.to_thread(decision_store.purge_expired)
                agent.reservations = await asyncio.to_thread(decision_store.list_active_reservations)
        except Exception:
            logger.exception("Background state refresh failed")
        try:
            await asyncio.wait_for(_stop_event.wait(), timeout=max(config.runtime.state_refresh_seconds, 10))
        except asyncio.TimeoutError:
            pass


@asynccontextmanager
async def lifespan(_: FastAPI):
    _stop_event.clear()
    if config.db.persistence_enabled:
        if not config.db.configured:
            logger.error("CFS_PERSISTENCE_ENABLED=true but CFS_DB_* credentials are incomplete")
        else:
            try:
                await asyncio.to_thread(decision_store.initialize)
            except Exception:
                logger.exception("Unable to initialize PostgreSQL decision store")
    try:
        await asyncio.to_thread(state_service.refresh, True)
        if decision_store.enabled:
            agent.reservations = await asyncio.to_thread(decision_store.list_active_reservations)
    except Exception:
        logger.exception("Initial authoritative state refresh failed")
    task = asyncio.create_task(_background_refresh())
    try:
        yield
    finally:
        _stop_event.set()
        task.cancel()
        try:
            await task
        except (asyncio.CancelledError, Exception):
            pass
        decision_store.close()
        gate_repo.close()
        repo.close()


app = FastAPI(
    title="CFS SmartYard Parking Decision Service",
    description=(
        "Explainable parking, equipment-selection and cascading decision engine for CFS operations. "
        "Authoritative inventory remains owned by CFS.YardOps."
    ),
    version=config.runtime.version,
    docs_url="/docs" if config.runtime.enable_docs else None,
    redoc_url="/redoc" if config.runtime.enable_docs else None,
    openapi_url="/openapi.json" if config.runtime.enable_docs else None,
    lifespan=lifespan,
)

def _custom_openapi():
    """Publish standard Bearer/API-key security metadata for APIM import.

    Runtime authentication remains implemented by the shared dependency so the
    service can accept either the CFS.Admin JWT or the trusted YardOps service
    key. This function only improves the generated OpenAPI contract.
    """
    if app.openapi_schema:
        return app.openapi_schema
    schema = get_openapi(
        title=app.title,
        version=app.version,
        description=app.description,
        routes=app.routes,
    )
    components = schema.setdefault("components", {})
    security_schemes = components.setdefault("securitySchemes", {})
    security_schemes["BearerAuth"] = {
        "type": "http",
        "scheme": "bearer",
        "bearerFormat": "JWT",
        "description": "CFS.Admin RS256 access token",
    }
    security_schemes["ServiceKeyAuth"] = {
        "type": "apiKey",
        "in": "header",
        "name": "X-Service-Key",
        "description": "Trusted backend-only YardOps service key; also send X-Client-Id and X-Site-Id",
    }
    public_paths = {"/", "/health", "/health/live", "/health/ready"}
    for path, path_item in schema.get("paths", {}).items():
        for method, operation in path_item.items():
            if method.lower() not in {"get", "post", "put", "patch", "delete", "options", "head"}:
                continue
            params = operation.get("parameters", [])
            operation["parameters"] = [
                p for p in params
                if p.get("name") not in {"Authorization", "X-Service-Key"}
            ]
            if not operation["parameters"]:
                operation.pop("parameters", None)
            if path not in public_paths:
                operation["security"] = [{"BearerAuth": []}, {"ServiceKeyAuth": []}]
    app.openapi_schema = schema
    return schema


app.openapi = _custom_openapi
app.add_middleware(GZipMiddleware, minimum_size=500)


if config.security.allowed_cors_origins:
    app.add_middleware(
        CORSMiddleware,
        allow_origins=config.security.allowed_cors_origins,
        allow_credentials=True,
        allow_methods=["GET", "POST", "PUT", "DELETE", "OPTIONS"],
        allow_headers=["Authorization", "Content-Type", "X-Service-Key", "X-Correlation-Id", "X-Client-Id", "X-Site-Id"],
    )


@app.middleware("http")
async def correlation_middleware(request: Request, call_next):
    correlation_id = request.headers.get("X-Correlation-Id") or str(uuid.uuid4())
    request.state.correlation_id = correlation_id
    response = await call_next(request)
    response.headers["X-Correlation-Id"] = correlation_id
    response.headers["X-Content-Type-Options"] = "nosniff"
    response.headers["X-Frame-Options"] = "DENY"
    return response


@app.exception_handler(Exception)
async def unhandled_exception_handler(request: Request, exc: Exception):
    correlation_id = getattr(request.state, "correlation_id", None)
    logger.exception("Unhandled request error correlation_id=%s", correlation_id)
    return JSONResponse(
        status_code=500,
        content={
            "title": "Internal server error",
            "status": 500,
            "correlationId": correlation_id,
        },
    )


def _normalize_raw_keys(data: Any) -> Any:
    """Normalizes whitespace and variations in dictionary keys (e.g. 'container _type' -> 'container_type')."""
    if isinstance(data, dict):
        normalized = {}
        for k, v in data.items():
            clean_k = str(k).strip()
            compact = clean_k.lower().replace(" ", "").replace("_", "")
            val = None if (isinstance(v, str) and not v.strip()) else v
            if compact == "containertype":
                normalized["container_type"] = val
            elif compact == "movementcategory":
                normalized["movement_category"] = val
            elif compact == "specialhandling":
                normalized["special_handling"] = val
            elif compact == "tasktype":
                normalized["task_type"] = val
            elif compact == "excludelocations":
                normalized["exclude_locations"] = v
            elif compact == "excludespotids":
                normalized["exclude_spot_ids"] = v
            else:
                normalized[k] = v
        return normalized
    return data


# --------------------------- API request models ---------------------------
class RecommendRequest(BaseModel):
    container_number: str = Field(min_length=4, max_length=20)
    size: Optional[int] = Field(default=None, description="20, 40 or 45. If omitted, resolve from Gate data.")
    cargo_type: Optional[CargoType] = None
    weight_kg: Optional[float] = Field(default=None, gt=0, le=60000)
    is_reefer: bool = False
    requires_power: bool = False
    imo_class: Optional[str] = None
    hold_type: Optional[HoldType] = None
    etd: Optional[datetime] = None
    line_operator: Optional[str] = None
    is_oog: bool = False
    task_purpose: str = "PARK"
    origin: Coordinate = Field(default_factory=lambda: Coordinate(lat=config.gate_in.centroid_lat, lon=config.gate_in.centroid_lon))
    top_k: int = Field(default=3, ge=1, le=50)
    target_bay: Optional[str] = None
    container_type: Optional[str] = None
    movement_category: Optional[str] = None
    special_handling: Optional[str] = None
    task_type: Optional[str] = None
    exclude_locations: List[str] = Field(default_factory=list)
    exclude_spot_ids: List[str] = Field(default_factory=list)

    @model_validator(mode="before")
    @classmethod
    def normalize_keys(cls, data: Any) -> Any:
        return _normalize_raw_keys(data)


class RecommendResponse(BaseModel):
    status: str
    recommendation_id: str
    expires_at: datetime
    container_number: str
    size: int
    recommended_slot: Optional[RecommendationCandidate] = None
    nearest_slot: Optional[RecommendationCandidate] = None
    candidates: List[RecommendationCandidate] = Field(default_factory=list)
    ai_rationale: str
    data_sources: Dict[str, str] = Field(default_factory=dict)
    timestamp_utc: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))


class ReserveRequest(BaseModel):
    idempotency_key: Optional[str] = Field(default=None, min_length=8, max_length=100)
    recommendation_id: Optional[str] = None
    candidate_id: Optional[str] = None
    container_number: Optional[str] = None
    parking_location: Optional[str] = None
    size: Optional[int] = None  # legacy fallback only
    ttl_minutes: int = Field(default=15, ge=1, le=60)


class CommitRequest(BaseModel):
    reservation_id: str
    yardops_task_id: Optional[str] = None
    note: Optional[str] = None


class RenewReservationRequest(BaseModel):
    reservation_id: str
    ttl_minutes: int = Field(default=15, ge=1, le=240)


class CancelReservationRequest(BaseModel):
    reservation_id: str
    reason: Optional[str] = None


class PickRequest(BaseModel):
    container_number: str


class UnifiedContainerMoveRequest(BaseModel):
    container_number: str = Field(min_length=3, max_length=20, description="Container number, e.g. MSCU9876543")
    size: Optional[int] = Field(default=20, description="20 or 40 (FT)")
    source_location: str = Field(default="GATE", description="'GATE' for inbound allocation; or current slot e.g. 'B-21-F-G' for pick/cascading")
    weight_kg: Optional[float] = Field(default=16000.0, gt=0, le=60000)
    cargo_type: Optional[CargoType] = Field(default=CargoType.DRY)
    is_reefer: bool = False
    requires_power: bool = False
    hold_type: Optional[HoldType] = Field(default=HoldType.NONE)
    etd: Optional[datetime] = None
    target_bay: Optional[str] = Field(default=None, description="Optional target Bay filter, e.g. 'B'")
    top_k: int = Field(default=3, ge=1, le=50)
    task_type: Optional[str] = Field(default=None, description="Pickup, Drop, Empty, Rehandle")
    container_type: Optional[str] = None
    movement_category: Optional[str] = None
    special_handling: Optional[str] = None

    @model_validator(mode="before")
    @classmethod
    def normalize_keys(cls, data: Any) -> Any:
        return _normalize_raw_keys(data)


class UnifiedContainerMoveResponse(BaseModel):
    mode: str = Field(description="'ALLOCATION' when source_location is GATE; 'CASCADING_PICK' when source is a yard slot")
    source_location: str
    container_number: str
    size: int
    tier_scheme: str = "G-1-2-3 (G=Ground, 1=Tier 1, 2=Tier 2, 3=Tier 3)"
    status: Optional[str] = "SUCCESS"
    recommendation_id: Optional[str] = None
    recommended_slot: Optional[RecommendationCandidate] = None
    nearest_slot: Optional[RecommendationCandidate] = None
    candidates: List[RecommendationCandidate] = Field(default_factory=list)
    target_location: Optional[str] = None
    target_tier: Optional[int] = None
    target_tier_code: Optional[str] = None
    odd_stack_parking_location: Optional[str] = Field(default=None, description="Primary odd-stack yard map location, e.g. A-1-A-G")
    paired_odd_stack_location: Optional[str] = Field(default=None, description="Companion odd-stack location for 40FT spanning with matching row, e.g. A-3-A-G")
    logical_40ft_location: Optional[str] = Field(default=None, description="Logical 40FT block location, e.g. A-2-A-G")
    can_pick_immediately: Optional[bool] = None
    total_blockers: Optional[int] = None
    cascading_steps: List[CascadingStep] = Field(default_factory=list)
    direct_pick_stacker: Optional[ReachStacker] = None
    assigned_stacker: Optional[ReachStacker] = None
    matched_rule_id: Optional[str] = None
    matched_rule_name: Optional[str] = None
    ai_rationale: str
    timestamp_utc: datetime = Field(default_factory=lambda: datetime.now(timezone.utc))


UnifiedContainerMoveResponse.model_rebuild()


class ScenarioRequest(BaseModel):
    scenario: ScenarioType = ScenarioType.GATE_IN_ARRIVAL
    container_number: str
    size: Optional[int] = None
    cargo_type: Optional[CargoType] = None
    weight_kg: Optional[float] = None
    hold_type: Optional[HoldType] = None
    etd: Optional[datetime] = None
    origin: Coordinate = Field(default_factory=lambda: Coordinate(lat=config.gate_in.centroid_lat, lon=config.gate_in.centroid_lon))
    target_bay: Optional[str] = None
    top_k: int = Field(default=3, ge=1, le=20)


class StackerCreateRequest(BaseModel):
    equipment_id: str
    name: str
    status: EquipmentStatus = EquipmentStatus.FREE
    current_spreader_mode: ContainerSize = ContainerSize.FT20
    current_coordinate: Coordinate
    assigned_bay: Optional[str] = None
    fuel_percent: float = Field(default=100, ge=0, le=100)


class StackerTelemetryRequest(BaseModel):
    latitude: float
    longitude: float
    spreader_mode: Optional[int] = None
    fuel_percent: Optional[float] = Field(default=None, ge=0, le=100)


class StackerStatusRequest(BaseModel):
    status: EquipmentStatus


def _actor(claims: Dict[str, Any]) -> str:
    return str(claims.get("sub") or claims.get("unique_name") or claims.get("auth_type") or "unknown")


def _sync_reservations() -> None:
    if decision_store.enabled:
        agent.reservations = decision_store.list_active_reservations()


def _ensure_fresh_state(force: bool = False) -> None:
    if force or not state_service.ready():
        state_service.refresh(force=force)
    _sync_reservations()
    if not state_service.ready():
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail={"message": "Authoritative yard state is unavailable or stale", "state": state_service.status()},
        )


def _resolve_container(req: Any) -> ContainerInfo:
    c_num_clean = (getattr(req, "container_number", None) or "").strip().upper()

    placement_cand = None
    with state_service.lock:
        if c_num_clean:
            placement_cand = agent.placements_by_number.get(c_num_clean)
        if not placement_cand and getattr(req, "source_location", None):
            try:
                b, s, r, t = ParkingStackRules.parse_location_name(req.source_location)
                for p in agent.active_placements.values():
                    if (p.bay.upper() == b.upper() and p.row_code.upper() == r.upper() and
                        p.logical_stack == s and p.tier == t):
                        placement_cand = p
                        if not c_num_clean:
                            c_num_clean = p.container_number
                        break
            except Exception:
                pass

    gate_info: Optional[ContainerInfo] = None
    if gate_repo.enabled and c_num_clean:
        try:
            gate_info = gate_repo.get_container(c_num_clean)
        except Exception as exc:
            logger.warning("Gate DB lookup failed for %s: %s", c_num_clean, exc)
    if gate_info is None and c_num_clean:
        meta = sync_service.get_fresh_gate_container(c_num_clean)
        if meta:
            gate_info = ContainerInfo(
                container_number=c_num_clean,
                size=meta.get("size", ContainerSize.FT20),
                size_verified=bool(meta.get("size_verified", meta.get("size") is not None)),
            )

    requested_size = getattr(req, "size", None)
    if requested_size is not None:
        try:
            size = ContainerSize.from_input(requested_size)
        except ValueError as exc:
            raise HTTPException(status_code=400, detail=str(exc)) from exc
    elif gate_info and gate_info.size_verified:
        size = gate_info.size
    elif placement_cand and placement_cand.size:
        size = placement_cand.size
    else:
        raise HTTPException(status_code=422, detail="Container size is required because it could not be resolved from Gate data")

    explicit_cargo = getattr(req, "cargo_type", None)
    explicit_weight = getattr(req, "weight_kg", None)
    explicit_hold = getattr(req, "hold_type", None)
    cargo_verified = explicit_cargo is not None or bool(gate_info and gate_info.cargo_verified) or bool(placement_cand and placement_cand.cargo_verified)
    weight_verified = explicit_weight is not None or bool(gate_info and gate_info.weight_verified) or bool(placement_cand and placement_cand.weight_verified)
    hold_verified = explicit_hold is not None or bool(gate_info and gate_info.hold_verified) or bool(placement_cand and placement_cand.hold_verified)
    if config.runtime.environment.strip().lower() == "production":
        if config.runtime.require_cargo_classification and not cargo_verified:
            raise HTTPException(422, "cargo_type is required because authoritative cargo classification is unavailable")
        if config.runtime.require_container_weight and not weight_verified:
            raise HTTPException(422, "weight_kg is required because authoritative gross weight is unavailable")
        if config.runtime.require_hold_status and not hold_verified:
            raise HTTPException(422, "hold_type is required because authoritative hold status is unavailable")
    cargo = explicit_cargo or (placement_cand.cargo_type if placement_cand else None) or (gate_info.cargo_type if gate_info else CargoType.DRY)
    weight = explicit_weight if explicit_weight is not None else ((placement_cand.weight_kg if placement_cand and placement_cand.weight_kg > 0 else None) or (gate_info.weight_kg if gate_info and gate_info.weight_kg > 0 else 15000.0))
    hold = explicit_hold or (placement_cand.hold_type if placement_cand else None) or (gate_info.hold_type if gate_info else HoldType.NONE)

    c_type_req = (getattr(req, "container_type", None) or "").strip()
    m_cat_req = (getattr(req, "movement_category", None) or "").strip()
    s_hand_req = (getattr(req, "special_handling", None) or "").strip()

    gate_meta = gate_info if isinstance(gate_info, dict) else (sync_service.get_fresh_gate_container(c_num_clean) if hasattr(sync_service, "get_fresh_gate_container") else None)

    c_type = canonicalize_container_type(
        c_type_req or
        (placement_cand.container_type if placement_cand else None) or
        (gate_meta.get("container_type") if gate_meta else None) or
        (getattr(gate_info, "container_type", None) if gate_info and not isinstance(gate_info, dict) else None) or
        None
    )
    m_cat = canonicalize_movement_category(
        m_cat_req or
        (placement_cand.movement_category if placement_cand else None) or
        (gate_meta.get("movement_category") if gate_meta else None) or
        (getattr(gate_info, "movement_category", None) if gate_info and not isinstance(gate_info, dict) else None) or
        None
    )
    s_hand = canonicalize_special_handling(
        s_hand_req or
        (placement_cand.special_handling if placement_cand else None) or
        (gate_meta.get("special_handling") if gate_meta else None) or
        (getattr(gate_info, "special_handling", None) if gate_info and not isinstance(gate_info, dict) else None) or
        None
    )

    return ContainerInfo(
        container_number=c_num_clean,
        size=size,
        cargo_type=cargo,
        weight_kg=weight,
        is_reefer=bool(getattr(req, "is_reefer", False) or (gate_info.is_reefer if gate_info else False)),
        requires_power=bool(getattr(req, "requires_power", False) or (gate_info.is_reefer if gate_info else False)),
        imo_class=getattr(req, "imo_class", None) or (gate_info.imo_class if gate_info else None),
        hold_type=hold,
        etd=getattr(req, "etd", None) or (gate_info.etd if gate_info else None),
        line_operator=getattr(req, "line_operator", None) or (gate_info.line_operator if gate_info else None),
        is_oog=bool(getattr(req, "is_oog", False) or (gate_info.is_oog if gate_info else False)),
        task_purpose=getattr(req, "task_purpose", "PARK"),
        container_type=c_type,
        movement_category=m_cat,
        special_handling=s_hand,
        task_type=getattr(req, "task_type", None),
        size_verified=requested_size is not None or bool(gate_info and gate_info.size_verified),
        weight_verified=weight_verified,
        cargo_verified=cargo_verified,
        hold_verified=hold_verified,
    )


# ------------------------------- Health ----------------------------------
@app.get("/health/live", tags=["System"])
def liveness():
    return {"status": "LIVE", "service": config.runtime.service_name, "version": config.runtime.version}


@app.get("/health", tags=["System"])
@app.get("/health/ready", tags=["System"])
def readiness(response: Response):
    state = state_service.status()
    db_ok = decision_store.healthcheck() if decision_store.enabled else not config.db.persistence_enabled
    gate_ok = gate_repo.healthcheck()
    ready = state_service.ready() and db_ok and gate_ok
    if not ready:
        response.status_code = status.HTTP_503_SERVICE_UNAVAILABLE
    return {
        "status": "READY" if ready else "NOT_READY",
        "service": config.runtime.service_name,
        "version": config.runtime.version,
        "persistence": {"enabled": decision_store.enabled, "healthy": db_ok},
        "gate_db": {"enabled": gate_repo.enabled, "healthy": gate_ok},
        "state": state,
        "timestamp": datetime.now(timezone.utc).isoformat(),
    }


# ------------------------------ Planning ---------------------------------
@app.post("/api/v2/planning/locations/recommend", response_model=RecommendResponse, tags=["Planning"])
def recommend_parking_location(
    req: RecommendRequest,
    request: Request,
    claims: Dict[str, Any] = Depends(authenticate_request),
):
    return _recommend_parking_location_core(req, request, claims, ensure_fresh=True)


def _recommend_parking_location_core(
    req: RecommendRequest,
    request: Request,
    claims: Dict[str, Any],
    *,
    ensure_fresh: bool,
    resolved_container: Optional[ContainerInfo] = None,
) -> RecommendResponse:
    if ensure_fresh:
        _ensure_fresh_state()
    container = resolved_container if resolved_container is not None else _resolve_container(req)
    exclude_spot_ids = {s.strip() for s in req.exclude_spot_ids if s and s.strip()} or None
    exclude_locations = [loc.strip() for loc in req.exclude_locations if loc and loc.strip()] or None
    with state_service.lock:
        candidates = agent.recommend_parking_slot(
            container,
            req.origin,
            req.top_k,
            req.target_bay,
            exclude_spot_ids=exclude_spot_ids,
            exclude_locations=exclude_locations,
        )
    recommendation_id = str(uuid.uuid4())
    expires_at = datetime.now(timezone.utc) + timedelta(minutes=config.runtime.recommendation_ttl_minutes)

    if not candidates:
        response_obj = RecommendResponse(
            status="NO_FEASIBLE_LOCATION",
            recommendation_id=recommendation_id,
            expires_at=expires_at,
            container_number=container.container_number,
            size=container.size.value,
            candidates=[],
            ai_rationale="No parking location passed all enforced safety, occupancy and operational constraints.",
            data_sources=state_service.status()["sources"],
        )
    else:
        best = candidates[0]
        nearest = next((c for c in candidates if c.is_nearest), min(candidates, key=lambda c: c.distance_meters))
        rationale = [
            f"Best location {best.parking_location} has composite cost {best.score.total_cost}/100 at {best.distance_meters}m.",
            f"Nearest feasible location is {nearest.parking_location} at {nearest.distance_meters}m.",
        ]
        if best.parking_location != nearest.parking_location:
            rationale.append("The nearest slot was deprioritized because its overall operational/rehandle/fragmentation cost is higher.")
        else:
            rationale.append("The recommended slot is also the nearest feasible location complying with operational priorities.")
        response_obj = RecommendResponse(
            status="SUCCESS", recommendation_id=recommendation_id, expires_at=expires_at,
            container_number=container.container_number, size=container.size.value,
            recommended_slot=best, nearest_slot=nearest, candidates=candidates,
            ai_rationale=" ".join(rationale), data_sources=state_service.status()["sources"],
        )

    payload = response_obj.model_dump(mode="json")
    if decision_store.enabled:
        decision_store.save_recommendation(
            recommendation_id, container.container_number, req.model_dump(mode="json"), payload, expires_at
        )
        decision_store.record_audit(
            "RECOMMEND", payload, container_number=container.container_number,
            parking_location=response_obj.recommended_slot.parking_location if response_obj.recommended_slot else None,
            actor=_actor(claims), correlation_id=request.state.correlation_id,
        )
    return response_obj


@app.post("/api/v2/planning/locations/reserve", tags=["Planning"], include_in_schema=False)
def reserve_parking_slot(
    req: ReserveRequest,
    request: Request,
    claims: Dict[str, Any] = Depends(authorize_management_request),
):
    raise HTTPException(status_code=410, detail="Parking reservation is owned by CFS.YardOps; ParkingAI is stateless")
    if (config.runtime.environment.strip().lower() == "production"
            and config.runtime.require_reservation_idempotency_key
            and not req.idempotency_key):
        raise HTTPException(422, "idempotency_key is required for production reservation requests")
    _ensure_fresh_state(force=True)
    candidate: Optional[RecommendationCandidate] = None
    saved_request_model: Optional[RecommendRequest] = None
    container_number = (req.container_number or "").strip().upper()
    size = None

    if req.recommendation_id:
        if not decision_store.enabled:
            raise HTTPException(503, "Persistent recommendation store is required for recommendation_id reservations")
        saved = decision_store.get_recommendation(req.recommendation_id)
        if not saved:
            raise HTTPException(404, "Recommendation not found or expired")
        response_json = saved["response_json"]
        container_number = saved["container_number"]
        size = int(response_json["size"])
        try:
            saved_request_model = RecommendRequest.model_validate(saved["request_json"])
        except Exception as exc:
            raise HTTPException(409, "Stored recommendation context is incomplete; request a new recommendation") from exc
        raw_candidates = response_json.get("candidates", [])
        for raw in raw_candidates:
            if (req.candidate_id and raw.get("candidate_id") == req.candidate_id) or (
                req.parking_location and raw.get("parking_location") == req.parking_location
            ):
                candidate = RecommendationCandidate.model_validate(raw)
                break
        if candidate is None and len(raw_candidates) == 1:
            candidate = RecommendationCandidate.model_validate(raw_candidates[0])
    else:
        # Legacy direct-location reservations are development-only. In Production
        # every reservation must be bound to a fresh persisted recommendation so
        # its original weight/cargo/hold/footprint context can be revalidated.
        if config.runtime.environment.strip().lower() == "production":
            raise HTTPException(422, "recommendation_id is required for production reservation requests")
        if not (container_number and req.parking_location and req.size):
            raise HTTPException(422, "recommendation_id plus candidate_id/parking_location is required")
        size = ContainerSize.from_input(req.size).value
        c = ContainerInfo(container_number=container_number, size=ContainerSize.from_input(size))
        with state_service.lock:
            candidate = next(
                (x for x in agent.recommend_parking_slot(c, agent.inbound_gate, top_k=50) if x.parking_location == req.parking_location),
                None,
            )

    if not candidate:
        raise HTTPException(409, "Requested recommendation candidate is no longer available")

    # Re-check using the same container metadata/origin that produced the recommendation.
    # This prevents a hazmat/reefer/weight-sensitive decision from being revalidated
    # accidentally as a default DRY/20FT request.
    if saved_request_model is not None:
        current = _resolve_container(saved_request_model)
        recheck_origin = saved_request_model.origin
        recheck_target_bay = saved_request_model.target_bay
    else:
        current = ContainerInfo(
            container_number=container_number, size=ContainerSize.from_input(size or 20),
            weight_kg=15000.0, cargo_type=CargoType.DRY,
            size_verified=True, weight_verified=True, cargo_verified=True, hold_verified=True,
        )
        recheck_origin = agent.inbound_gate
        recheck_target_bay = None
    with state_service.lock:
        still_valid = next(
            (x for x in agent.recommend_parking_slot(current, recheck_origin, top_k=100, target_bay=recheck_target_bay)
             if x.parking_location == candidate.parking_location),
            None,
        )
    if not still_valid:
        raise HTTPException(409, "Candidate became invalid because yard state changed; request a new recommendation")

    expires_at = datetime.now(timezone.utc) + timedelta(minutes=req.ttl_minutes)
    reservation_id = str(uuid.uuid4())
    if decision_store.enabled:
        try:
            result = decision_store.reserve_candidate(
                reservation_id=reservation_id, recommendation_id=req.recommendation_id,
                container_number=container_number, parking_location=still_valid.parking_location,
                size_ft=int(size or 20), tier=still_valid.tier,
                physical_spot_ids=still_valid.physical_spot_ids, expires_at=expires_at,
                idempotency_key=req.idempotency_key,
            )
        except ValueError as exc:
            raise HTTPException(status_code=409, detail=str(exc)) from exc
        _sync_reservations()
    else:
        res = agent.reserve_slot(still_valid, container_number, req.ttl_minutes, ContainerSize.from_input(size or 20), req.recommendation_id)
        result = res.model_dump(mode="json")

    decision_store.record_audit(
        "RESERVE", result, container_number=container_number, parking_location=still_valid.parking_location,
        actor=_actor(claims), correlation_id=request.state.correlation_id,
    )
    return {"status": "RESERVED", **result}


@app.post("/api/v2/planning/locations/renew", tags=["Planning"], include_in_schema=False)
def renew_parking_reservation(
    req: RenewReservationRequest,
    request: Request,
    claims: Dict[str, Any] = Depends(authorize_management_request),
):
    """Reservations are owned by CFS.YardOps in stateless mode."""
    raise HTTPException(status_code=410, detail="Parking reservation renewal is owned by CFS.YardOps")
    if not decision_store.enabled:
        raise HTTPException(503, "Persistent decision store is required")
    try:
        result = decision_store.renew_reservation(req.reservation_id, req.ttl_minutes)
    except KeyError as exc:
        raise HTTPException(404, str(exc)) from exc
    except ValueError as exc:
        raise HTTPException(409, str(exc)) from exc
    _sync_reservations()
    payload = {
        "reservation_id": req.reservation_id,
        "ttl_minutes": req.ttl_minutes,
        "expires_at": result["expires_at"],
    }
    decision_store.record_audit(
        "RENEW", payload, container_number=result["container_number"],
        parking_location=result["parking_location"], actor=_actor(claims),
        correlation_id=request.state.correlation_id,
    )
    return {"status": "RENEWED", **payload}


@app.post("/api/v2/planning/locations/commit", tags=["Planning"], include_in_schema=False)
def commit_parking_slot(
    req: CommitRequest,
    request: Request,
    claims: Dict[str, Any] = Depends(authorize_management_request),
):
    """Deprecated: ParkingAI is stateless; YardOps owns commit/reservation state."""
    raise HTTPException(status_code=410, detail="Parking commit is owned by CFS.YardOps; ParkingAI is stateless")
    if not decision_store.enabled:
        raise HTTPException(503, "Persistent decision store is required for production commit")
    if config.runtime.environment.strip().lower() == "production" and not req.yardops_task_id:
        raise HTTPException(422, "yardops_task_id is required before an AI reservation can be committed")

    # Fail closed: releasing the AI cell lock is safe only after the authoritative
    # YardOps inventory snapshot confirms that the container actually occupies
    # the reserved destination. This closes the small race where a reservation
    # could otherwise be released before the next snapshot refresh and the same
    # cell could be recommended twice.
    existing = decision_store.get_reservation(req.reservation_id)
    if not existing:
        raise HTTPException(404, "Reservation not found")
    if existing["status"] != "COMMITTED":
        state_service.refresh(force=True)
        if not state_service.ready():
            raise HTTPException(503, "Cannot confirm commit because authoritative YardOps state is unavailable or stale")
        with state_service.lock:
            placement = agent.placements_by_number.get(str(existing["container_number"]).upper())
            expected_cells = {str(x) for x in (existing.get("physical_spot_ids") or [])}
            actual_cells = {str(x.parking_spot_id) for x in placement.cells} if placement else set()
            placement_matches = bool(
                placement
                and placement.parking_location == existing["parking_location"]
                and placement.tier == existing["tier"]
                and (not expected_cells or expected_cells == actual_cells)
            )
        if not placement_matches:
            raise HTTPException(
                409,
                "Authoritative YardOps inventory does not yet confirm the reserved destination. "
                "Keep/renew the reservation and call commit after the physical move/inventory transaction completes.",
            )
    try:
        result = decision_store.commit_reservation(req.reservation_id)
    except KeyError as exc:
        raise HTTPException(404, str(exc)) from exc
    except ValueError as exc:
        raise HTTPException(409, str(exc)) from exc
    _sync_reservations()
    payload = {
        "reservation_id": req.reservation_id,
        "yardops_task_id": req.yardops_task_id,
        "note": req.note,
        "reservation": {k: str(v) if isinstance(v, uuid.UUID) else v for k, v in result.items()},
    }
    decision_store.record_audit(
        "COMMIT_CONFIRM", payload, container_number=result["container_number"],
        parking_location=result["parking_location"], actor=_actor(claims),
        correlation_id=request.state.correlation_id,
    )
    return {
        "status": "COMMITTED",
        "reservation_id": req.reservation_id,
        "container_number": result["container_number"],
        "parking_location": result["parking_location"],
        "yardops_task_id": req.yardops_task_id,
        "authoritative_inventory_owner": "CFS.YardOps",
    }


@app.post("/api/v2/planning/locations/cancel", tags=["Planning"], include_in_schema=False)
def cancel_reservation(
    req: CancelReservationRequest,
    request: Request,
    claims: Dict[str, Any] = Depends(authorize_management_request),
):
    raise HTTPException(status_code=410, detail="Parking reservation cancellation is owned by CFS.YardOps")
    if not decision_store.enabled:
        raise HTTPException(503, "Persistent decision store is required")
    try:
        result = decision_store.cancel_reservation(req.reservation_id)
    except KeyError as exc:
        raise HTTPException(404, str(exc)) from exc
    except ValueError as exc:
        raise HTTPException(409, str(exc)) from exc
    _sync_reservations()
    decision_store.record_audit(
        "CANCEL", {"reason": req.reason}, container_number=result["container_number"],
        parking_location=result["parking_location"], actor=_actor(claims), correlation_id=request.state.correlation_id,
    )
    return {"status": "CANCELLED", "reservation_id": req.reservation_id}


@app.post("/api/v2/planning/containers/pick", response_model=PickResult, tags=["Execution"])
def plan_container_pick(
    req: PickRequest,
    request: Request,
    claims: Dict[str, Any] = Depends(authenticate_request),
):
    _ensure_fresh_state()
    try:
        with state_service.lock:
            result = agent.pick_container(req.container_number)
    except ValueError as exc:
        raise HTTPException(404, str(exc)) from exc

    # Persist each blocker buffer recommendation so YardOps can atomically reserve
    # it through the normal /locations/reserve endpoint before creating REHANDLE tasks.
    if result.is_blocked and decision_store.enabled:
        plan_id = str(uuid.uuid4())
        expires_at = datetime.now(timezone.utc) + timedelta(minutes=config.runtime.recommendation_ttl_minutes)
        result.cascade_plan_id = plan_id
        result.plan_expires_at = expires_at
        for step in result.cascading_steps:
            if not step.suggested_buffer_slots:
                continue
            recommendation_id = str(uuid.uuid4())
            step.buffer_recommendation_id = recommendation_id
            first = step.suggested_buffer_slots[0]
            req_payload = {
                "container_number": step.blocker_container_number,
                "size": step.blocker_size,
                "cargo_type": next((b.cargo_type.value for b in result.blocking_containers if b.container_number == step.blocker_container_number), "DRY"),
                "weight_kg": step.blocker_weight_kg,
                "hold_type": next((b.hold_type.value for b in result.blocking_containers if b.container_number == step.blocker_container_number), "NONE"),
                "task_purpose": "REHANDLE",
                "origin": (step.current_coordinates or first.center_coord).model_dump(mode="json"),
                "top_k": len(step.suggested_buffer_slots),
                "target_bay": first.bay,
            }
            response_payload = {
                "status": "SUCCESS",
                "recommendation_id": recommendation_id,
                "expires_at": expires_at.isoformat(),
                "container_number": step.blocker_container_number,
                "size": step.blocker_size,
                "candidates": [x.model_dump(mode="json") for x in step.suggested_buffer_slots],
            }
            decision_store.save_recommendation(
                recommendation_id, step.blocker_container_number, req_payload, response_payload, expires_at
            )
        decision_store.record_audit(
            "CASCADE_PLAN", result.model_dump(mode="json"), container_number=result.container_number,
            actor=_actor(claims), correlation_id=request.state.correlation_id,
        )
    return result


@app.post("/api/v2/planning/container-move", response_model=UnifiedContainerMoveResponse, tags=["Planning"])
@app.post("/api/v2/planning/plan", response_model=UnifiedContainerMoveResponse, tags=["Planning"])
@app.post("/api/v2/planning/decide", response_model=UnifiedContainerMoveResponse, tags=["Planning"])
def unified_container_move_planner(
    req: UnifiedContainerMoveRequest,
    request: Request,
    claims: Dict[str, Any] = Depends(authenticate_request),
):
    """
    Unified AI Container Movement & Parking Decision Endpoint:

    - If source_location is 'GATE' (or GATE-IN):
      Executes BEST PARKING SPOT allocation logic from Gate-In:
      Validates continuous support, structural tier rules, 40FT logical stack pairing,
      companion 20FT side-fill prioritization on Tier 1, and assigns the best Reach Stacker.
      Location format: {Bay}-{Stack}-{Row}-{Tier} where Tier is 'G', '1', '2', '3'.

    - If source_location is NOT 'GATE' (e.g. 'B-21-F-G' or yard slot):
      Executes OUTBOUND RETRIEVAL & CASCADING UNSTACKING logic:
      Checks for blocking containers on upper tiers, provides step-by-step unstacking moves,
      and calculates optimal buffer slots restricted strictly to the same block.
    """
    _ensure_fresh_state()
    source_clean = (req.source_location or "GATE").strip().upper()
    is_gate_source = source_clean in ("GATE", "GATE-IN", "IN-GATE", "GATE IN", "ENTRY", "GATE_IN", "INBOUND")

    resolved_c = _resolve_container(req)

    c_num = resolved_c.container_number
    c_size = resolved_c.size

    if is_gate_source:
        rec_req = RecommendRequest(
            container_number=c_num,
            size=c_size.value,
            cargo_type=resolved_c.cargo_type,
            weight_kg=resolved_c.weight_kg,
            is_reefer=resolved_c.is_reefer,
            requires_power=resolved_c.requires_power,
            hold_type=resolved_c.hold_type,
            etd=resolved_c.etd,
            origin=Coordinate(lat=config.gate_in.centroid_lat, lon=config.gate_in.centroid_lon),
            top_k=req.top_k,
            target_bay=req.target_bay,
            container_type=resolved_c.container_type,
            movement_category=resolved_c.movement_category,
            special_handling=resolved_c.special_handling,
            task_type=req.task_type,
        )
        rec_resp = _recommend_parking_location_core(
            rec_req,
            request,
            claims,
            ensure_fresh=False,
            resolved_container=resolved_c,
        )
        rec_slot = rec_resp.recommended_slot
        assigned_st = rec_slot.assigned_stacker if rec_slot else None
        target_loc = None
        target_tier = None
        target_tier_code = None
        odd_loc = None
        paired_loc = None
        logical_loc = None

        if rec_slot:
            odd_loc = rec_slot.odd_parking_location or rec_slot.parking_location
            paired_loc = rec_slot.paired_odd_location
            logical_loc = rec_slot.logical_40ft_location or rec_slot.parking_location
            target_loc = rec_slot.parking_location
            target_tier = rec_slot.tier
            target_tier_code = rec_slot.tier_code

        return UnifiedContainerMoveResponse(
            mode="ALLOCATION",
            source_location="GATE",
            container_number=c_num,
            size=c_size.value,
            status=rec_resp.status,
            recommendation_id=rec_resp.recommendation_id,
            recommended_slot=rec_resp.recommended_slot,
            nearest_slot=rec_resp.nearest_slot,
            candidates=rec_resp.candidates,
            target_location=target_loc,
            target_tier=target_tier,
            target_tier_code=target_tier_code,
            odd_stack_parking_location=odd_loc,
            paired_odd_stack_location=paired_loc,
            logical_40ft_location=logical_loc,
            assigned_stacker=assigned_st,
            matched_rule_id=rec_slot.matched_rule_id if rec_slot else None,
            matched_rule_name=rec_slot.matched_rule_name if rec_slot else None,
            ai_rationale=rec_resp.ai_rationale,
            timestamp_utc=rec_resp.timestamp_utc,
        )
    else:
        # Source is a yard slot / retrieval location
        raw_task_type = str(req.task_type or "").strip()
        task_clean = raw_task_type.upper().replace(" ", "_").replace("-", "_")
        is_export = any(k in task_clean for k in ("EXPORT", "GATE_OUT", "GATEOUT", "OUTBOUND"))
        is_pickup = any(k in task_clean for k in ("PICKUP", "PICK_UP", "PICK", "RETRIEV"))
        is_export_or_pickup = is_export or is_pickup
        is_rehandle = (not is_export_or_pickup) and any(k in task_clean for k in ("REHANDLE", "RELOCATE", "HOUSEKEEPING", "DEFRAG", "YARD_MOVE", "STACK"))
        needs_destination_slot = (not is_export_or_pickup) and ((req.top_k > 0) or is_rehandle or any(k in task_clean for k in ("DROP", "EMPTY", "PARK", "MOVE")))

        temp_placement_injected = False
        try:
            with state_service.lock:
                placement = agent.placements_by_number.get(c_num)
                if not placement and req.source_location:
                    try:
                        b, s, r, t = ParkingStackRules.parse_location_name(req.source_location)
                        for p in agent.active_placements.values():
                            if (p.bay.upper() == b.upper() and p.row_code.upper() == r.upper() and
                                p.logical_stack == s and p.tier == t):
                                placement = p
                                c_num = p.container_number
                                break
                        if not placement:
                            if c_size in (ContainerSize.FT40, ContainerSize.FT45):
                                p1, p2 = ParkingStackRules.get_40ft_physical_stacks(s)
                                matching_spots = [sp for sp in agent.spots.values() if sp.bay == b.upper() and sp.row_code == r.upper() and sp.stack_number in (p1, p2)]
                            else:
                                matching_spots = [sp for sp in agent.spots.values() if sp.bay == b.upper() and sp.row_code == r.upper() and sp.stack_number == s]
                            from engine.models import OccupiedCell
                            cells = [OccupiedCell(parking_spot_id=sp.id, tier=t) for sp in matching_spots]
                            placement = ContainerPlacement(
                                id=f"TEMP-{c_num}",
                                container_number=c_num,
                                size=c_size,
                                bay=b.upper(),
                                row_code=r.upper(),
                                logical_stack=s,
                                tier=t,
                                parking_location=req.source_location,
                                cells=cells,
                                is_active=True,
                                weight_kg=resolved_c.weight_kg,
                                cargo_type=resolved_c.cargo_type,
                                hold_type=resolved_c.hold_type,
                                container_type=resolved_c.container_type,
                                movement_category=resolved_c.movement_category,
                                special_handling=resolved_c.special_handling,
                            )
                            agent.placements_by_number[c_num] = placement
                            temp_placement_injected = True
                    except Exception as ex:
                        logger.warning(f"Could not resolve placement for {c_num} at {req.source_location}: {ex}")

            try:
                with state_service.lock:
                    pick_res = agent.pick_container(c_num)
            except ValueError as exc:
                if (needs_destination_slot or is_export_or_pickup) and req.source_location:
                    pick_res = None
                else:
                    raise HTTPException(404, str(exc)) from exc
        finally:
            if temp_placement_injected:
                with state_service.lock:
                    agent.placements_by_number.pop(c_num, None)

        # Find best stacker for direct pick / trailer transfer
        target_coord = None
        if placement and placement.cells:
            first_sp = agent.spots.get(placement.cells[0].parking_spot_id)
            if first_sp:
                target_coord = first_sp.center

        direct_stacker, _ = agent.find_best_reach_stacker(c_size, agent.inbound_gate, target_spot_coord=target_coord)

        rec_slot = None
        nearest_slot = None
        candidates = []
        if is_export_or_pickup:
            target_loc = "GATE OUT"
            target_tier = None
            target_tier_code = None
            odd_loc = None
            paired_loc = None
            logical_loc = None
        else:
            target_loc = pick_res.parking_location if pick_res else req.source_location
            target_tier = pick_res.tier if pick_res else None
            target_tier_code = pick_res.tier_code if pick_res else None
            odd_loc = target_loc if c_size == ContainerSize.FT20 else None
            paired_loc = None
            logical_loc = target_loc if c_size in (ContainerSize.FT40, ContainerSize.FT45) else None

        if needs_destination_slot:
            origin_coord = None
            exclude_spot_ids = set()

            if placement and placement.cells:
                exclude_spot_ids = {cell.parking_spot_id for cell in placement.cells}
                first_sp = agent.spots.get(placement.cells[0].parking_spot_id)
                if first_sp:
                    origin_coord = first_sp.center

            if not origin_coord and req.source_location:
                try:
                    b, s, r, t = ParkingStackRules.parse_location_name(req.source_location)
                    if ParkingStackRules.is_valid_logical_40ft_stack(s):
                        p1_s, p2_s = ParkingStackRules.get_40ft_physical_stacks(s)
                        sp1 = agent.spots_by_nomenclature.get((b.upper(), r.upper(), p1_s))
                        sp2 = agent.spots_by_nomenclature.get((b.upper(), r.upper(), p2_s))
                        if sp1:
                            origin_coord = sp1.center
                            exclude_spot_ids.add(sp1.id)
                        if sp2:
                            exclude_spot_ids.add(sp2.id)
                    else:
                        sp = agent.spots_by_nomenclature.get((b.upper(), r.upper(), s))
                        if sp:
                            origin_coord = sp.center
                            exclude_spot_ids.add(sp.id)
                except Exception:
                    pass

            if not origin_coord:
                origin_coord = Coordinate(lat=config.gate_in.centroid_lat, lon=config.gate_in.centroid_lon)

            c_info = ContainerInfo(
                id=c_num,
                container_number=c_num,
                size=resolved_c.size,
                weight=resolved_c.weight_kg,
                cargo_type=resolved_c.cargo_type,
                hold_type=resolved_c.hold_type,
                is_reefer=resolved_c.is_reefer,
                requires_power=resolved_c.requires_power,
                container_type=resolved_c.container_type,
                movement_category=resolved_c.movement_category,
                special_handling=resolved_c.special_handling,
                task_type=req.task_type,
                task_purpose="REHANDLE" if is_rehandle else "PARK",
            )

            candidates = agent.recommend_parking_slot(
                c_info,
                origin_coord,
                top_k=req.top_k,
                target_bay=req.target_bay,
                exclude_spot_ids=exclude_spot_ids,
            )

            rec_slot = candidates[0] if candidates else None
            nearest_slot = next((c for c in candidates if c.is_nearest), (candidates[0] if candidates else None))

            if rec_slot:
                target_loc = rec_slot.parking_location
                target_tier = rec_slot.tier
                target_tier_code = rec_slot.tier_code
                odd_loc = rec_slot.odd_parking_location or rec_slot.parking_location
                paired_loc = rec_slot.paired_odd_location
                logical_loc = rec_slot.logical_40ft_location or rec_slot.parking_location

        rationale_lines = []
        if is_export_or_pickup:
            action_name = "Export" if is_export else "Pick-up"
            if pick_res and pick_res.is_blocked:
                src_str = pick_res.parking_location or req.source_location
                tier_str = pick_res.tier_code or "G"
                rationale_lines.append(
                    f"{action_name} task for container {c_num} at {src_str} (Tier {tier_str}): "
                    f"Blocked by {len(pick_res.blocking_containers)} upper container(s). "
                    f"Generated {len(pick_res.cascading_steps)} safe unstacking move(s) to temporary yard slots for upper container(s). "
                    f"Selected container {c_num} destination is GATE OUT."
                )
            else:
                src = pick_res.parking_location if pick_res else req.source_location
                rationale_lines.append(
                    f"{action_name} task for container {c_num} at {src} (0 blockers): "
                    f"Ready for immediate pick and dispatch to GATE OUT."
                )
        elif is_rehandle:
            if pick_res and pick_res.is_blocked:
                rationale_lines.append(
                    f"Rehandle task for container {c_num} at {pick_res.parking_location} (Tier {pick_res.tier_code}) is blocked by {len(pick_res.blocking_containers)} upper container(s). "
                    f"Generated {len(pick_res.cascading_steps)} safe unstacking move(s). "
                    f"Recommended nearest rehandle destination slot {rec_slot.parking_location if rec_slot else 'yard slot'} (score {rec_slot.ai_score if rec_slot else 0}%)."
                )
            else:
                rationale_lines.append(
                    f"Rehandle task for container {c_num} from {req.source_location} (0 blockers): "
                    f"Recommended nearest destination parking slot {rec_slot.parking_location if rec_slot else 'yard slot'} (score {rec_slot.ai_score if rec_slot else 0}%)."
                )
        elif pick_res and pick_res.is_blocked:
            rationale_lines.append(
                f"Container {c_num} at {pick_res.parking_location} (Tier {pick_res.tier_code}) is blocked by {len(pick_res.blocking_containers)} upper container(s). "
                f"Generated {len(pick_res.cascading_steps)} safe unstacking move(s) within the same block."
            )
            if rec_slot:
                rationale_lines.append(
                    f"Recommended destination parking slot {rec_slot.parking_location} (score {rec_slot.ai_score}%)."
                )
        else:
            if rec_slot:
                rationale_lines.append(
                    f"Container {c_num} at {pick_res.parking_location if pick_res else req.source_location} has zero blockers and is ready for move. "
                    f"Recommended destination parking slot {rec_slot.parking_location} (score {rec_slot.ai_score}%)."
                )
            else:
                rationale_lines.append(
                    f"Container {c_num} at {pick_res.parking_location if pick_res else req.source_location} has zero blockers and is ready for immediate pick."
                )

        return UnifiedContainerMoveResponse(
            mode="EXPORT" if is_export else ("PICKUP" if is_pickup else ("REHANDLE" if is_rehandle else "CASCADING_PICK")),
            source_location=req.source_location,
            container_number=c_num,
            size=c_size.value,
            status="SUCCESS",
            recommended_slot=rec_slot,
            nearest_slot=nearest_slot,
            candidates=candidates,
            target_location=target_loc,
            target_tier=target_tier,
            target_tier_code=target_tier_code,
            odd_stack_parking_location=odd_loc,
            paired_odd_stack_location=paired_loc,
            logical_40ft_location=logical_loc,
            can_pick_immediately=pick_res.can_pick_immediately if pick_res else True,
            total_blockers=pick_res.total_blockers if pick_res else 0,
            cascading_steps=pick_res.cascading_steps if pick_res else [],
            direct_pick_stacker=direct_stacker,
            assigned_stacker=rec_slot.assigned_stacker if (rec_slot and rec_slot.assigned_stacker) else direct_stacker,
            matched_rule_id=rec_slot.matched_rule_id if rec_slot else None,
            matched_rule_name=rec_slot.matched_rule_name if rec_slot else None,
            ai_rationale=" ".join(rationale_lines),
        )


@app.post("/api/v2/planning/scenarios/analyze", tags=["Scenarios"])
def analyze_operational_scenario(req: ScenarioRequest, _: Dict[str, Any] = Depends(authenticate_request)):
    _ensure_fresh_state()
    container = _resolve_container(req)
    with state_service.lock:
        return agent.handle_scenario(req.scenario, container, req.origin, req.top_k, req.target_bay)


# ------------------------------- Yard ------------------------------------
@app.get("/api/v2/planning/yard/status", tags=["Yard"])
def get_yard_status(_: Dict[str, Any] = Depends(authenticate_request)):
    _ensure_fresh_state()
    with state_service.lock:
        return {
            "surveyed_physical_20ft_spots": len(agent.spots),
            "active_containers_total": len(agent.placements_by_number),
            "containers_20ft": sum(1 for p in agent.placements_by_number.values() if p.size == ContainerSize.FT20),
            "containers_40ft_or_45ft": sum(1 for p in agent.placements_by_number.values() if p.size in (ContainerSize.FT40, ContainerSize.FT45)),
            "total_occupied_cells": len(agent.active_placements),
            "active_reservations": len(agent.reservations),
            "state": state_service.status(),
        }


@app.get("/api/v2/planning/yard/spots", tags=["Yard"])
def get_yard_spots_geojson(
    response: Response,
    limit: int = Query(default=1500, ge=1, le=5000),
    _: Dict[str, Any] = Depends(authenticate_request),
):
    _ensure_fresh_state()
    response.headers["Cache-Control"] = "no-store"
    features = []
    with state_service.lock:
        spots_snapshot = list(agent.spots.values())[:limit]
        occupied_snapshot = set(agent.active_placements.keys())
    for s in spots_snapshot:
        features.append({
            "type": "Feature",
            "properties": {
                "id": s.id, "name": s.name, "bay": s.bay, "stack": s.stack_number, "row": s.row_code,
                "is_occupied_t1": (s.id, 1) in occupied_snapshot,
                "is_reefer": s.is_reefer_equipped, "is_hazmat": s.is_hazmat_approved,
                "supports_45ft": s.supports_45ft, "max_tier": s.max_tier,
            },
            "geometry": {
                "type": "Polygon",
                "coordinates": [[[c.lon, c.lat] for c in s.boundary] + ([[s.boundary[0].lon, s.boundary[0].lat]] if s.boundary else [])],
            },
        })
    return {"type": "FeatureCollection", "features": features, "state_sources": state_service.status()["sources"]}


@app.get("/api/v2/yard/gate-in", tags=["Yard"])
def get_gate_in_survey(_: Dict[str, Any] = Depends(authenticate_request)):
    return {
        "gate_id": "GATE-IN-MAIN",
        "centroid": {"lat": config.gate_in.centroid_lat, "lon": config.gate_in.centroid_lon},
        "boundary_polygon": [{"lat": p[0], "lon": p[1]} for p in config.gate_in.boundary_polygon],
    }


# ----------------------------- Equipment ---------------------------------
@app.get("/api/v2/equipment/stackers", tags=["Equipment"])
def get_equipment_stackers(_: Dict[str, Any] = Depends(authenticate_request)):
    _ensure_fresh_state()
    with state_service.lock:
        return list(agent.reach_stackers.values())


@app.get("/api/v2/equipment/stackers/{equipment_id}", response_model=ReachStacker, tags=["Equipment"])
def get_equipment_stacker_by_id(equipment_id: str, _: Dict[str, Any] = Depends(authenticate_request)):
    _ensure_fresh_state()
    with state_service.lock:
        item = agent.reach_stackers.get(equipment_id)
    if not item:
        raise HTTPException(404, "Equipment not found")
    return item


@app.post("/api/v2/equipment/stackers", tags=["Equipment"], status_code=405)
def create_equipment_stacker(_: StackerCreateRequest, __: Dict[str, Any] = Depends(authenticate_request)):
    raise HTTPException(405, "Equipment is authoritative in CFS.YardOps; create it there")


@app.put("/api/v2/equipment/stackers/{equipment_id}/telemetry", tags=["Equipment"], status_code=405)
def update_stacker_telemetry(equipment_id: str, _: StackerTelemetryRequest, __: Dict[str, Any] = Depends(authenticate_request)):
    raise HTTPException(405, "Equipment telemetry is authoritative in CFS.YardOps")


@app.put("/api/v2/equipment/stackers/{equipment_id}/status", tags=["Equipment"], status_code=405)
def update_stacker_status(equipment_id: str, _: StackerStatusRequest, __: Dict[str, Any] = Depends(authenticate_request)):
    raise HTTPException(405, "Equipment status is authoritative in CFS.YardOps")


# ----------------------------- Integration -------------------------------
@app.get("/api/v2/integration/config", tags=["Integration"])
def get_integration_config(_: Dict[str, Any] = Depends(authorize_management_request)):
    return {
        "api_sync_enabled": config.external_api.enabled,
        "gate_db_enabled": config.gate_db.enabled,
        "yardops_db_configured": config.db.configured,
        "state": state_service.status(),
        # Deliberately no usernames/passwords/token values.
    }


@app.post("/api/v2/integration/sync/all", tags=["Integration"])
def sync_all_external_data(_: Dict[str, Any] = Depends(authorize_management_request)):
    return state_service.refresh(force=True)


@app.post("/api/v2/integration/sync/gate-visits", tags=["Integration"])
def sync_live_gate_visits(_: Dict[str, Any] = Depends(authorize_management_request)):
    success, count, message = sync_service.sync_gate_visits()
    return {"success": success, "message": message, "total_containers_cached": count}


@app.get("/api/v2/integration/containers/{container_number}/gate-visit", tags=["Integration"])
def get_container_gate_visit_info(container_number: str, _: Dict[str, Any] = Depends(authorize_management_request)):
    if gate_repo.enabled:
        item = gate_repo.get_container(container_number)
        if item:
            return item
    meta = sync_service.get_fresh_gate_container(container_number)
    if not meta:
        raise HTTPException(404, "Container not found in Gate data")
    return meta


@app.post("/api/v2/integration/sync/drop-locations", tags=["Integration"])
def sync_live_drop_locations(_: Dict[str, Any] = Depends(authorize_management_request)):
    state = state_service.refresh(force=True)
    return {"success": state_service.ready(), "state": state}


@app.post("/api/v2/integration/sync/parking-spots", tags=["Integration"])
def sync_live_parking_spots(_: Dict[str, Any] = Depends(authorize_management_request)):
    state = state_service.refresh(force=True)
    return {"success": state_service.ready(), "state": state}


DASHBOARD_PATH = Path(__file__).resolve().parent.parent / "dashboard" / "index.html"


@app.get("/", response_class=HTMLResponse, tags=["System"])
def root():
    return HTMLResponse(
        f"<h2>CFS SmartYard Parking Decision Service {config.runtime.version}</h2>"
        "<p>Use /health/ready for readiness. API endpoints require authentication.</p>"
    )
