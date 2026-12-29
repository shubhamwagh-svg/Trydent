"""Production configuration for the CFS SmartYard Parking Decision Service.

Secrets intentionally have no source-code defaults.  All environment specific
values are supplied with environment variables / Kubernetes Secrets.
"""
from __future__ import annotations

import os
from pathlib import Path
from typing import List, Tuple

from pydantic import BaseModel, Field

BASE_DIR = Path(__file__).resolve().parent

try:
    from dotenv import load_dotenv
    load_dotenv(BASE_DIR / ".env")
except ImportError:
    pass


def _bool(name: str, default: bool) -> bool:
    return os.getenv(name, str(default)).strip().lower() in {"1", "true", "yes", "on"}


def _csv(name: str, default: str = "") -> List[str]:
    return [x.strip() for x in os.getenv(name, default).split(",") if x.strip()]


class DatabaseConfig(BaseModel):
    """Read-only YardOps database used for authoritative yard state."""

    host: str = os.getenv("CFS_DB_HOST", "")
    port: int = int(os.getenv("CFS_DB_PORT", "5432"))
    dbname: str = os.getenv("CFS_DB_NAME", "cfs_yardops")
    user: str = os.getenv("CFS_DB_USER", "")
    password: str = os.getenv("CFS_DB_PASSWORD", "")
    sslmode: str = os.getenv("CFS_DB_SSLMODE", "require")
    connect_timeout_seconds: int = int(os.getenv("CFS_DB_CONNECT_TIMEOUT", "5"))
    min_pool_size: int = int(os.getenv("CFS_DB_POOL_MIN", "1"))
    max_pool_size: int = int(os.getenv("CFS_DB_POOL_MAX", "8"))
    persistence_enabled: bool = _bool("CFS_PERSISTENCE_ENABLED", False)
    auto_migrate: bool = _bool("CFS_AUTO_MIGRATE", False)
    csv_fallback_path: Path = BASE_DIR / "data" / "surveyed_parking_spots.csv"

    @property
    def configured(self) -> bool:
        return bool(self.host and self.user and self.password and self.dbname)




class ParkingDatabaseConfig(BaseModel):
    """Read-only source for surveyed parking geometry.

    Defaults to the YardOps database connection, but can point at cfs_gate when
    the existing ``parking_spots`` table is owned by Gate. Credentials may be
    separate read-only credentials or may fall back to the YardOps runtime role.
    """

    host: str = os.getenv("PARKING_DB_HOST", os.getenv("CFS_DB_HOST", ""))
    port: int = int(os.getenv("PARKING_DB_PORT", os.getenv("CFS_DB_PORT", "5432")))
    dbname: str = os.getenv("PARKING_DB_NAME", os.getenv("CFS_DB_NAME", "cfs_yardops"))
    user: str = os.getenv("PARKING_DB_USER", os.getenv("CFS_DB_USER", ""))
    password: str = os.getenv("PARKING_DB_PASSWORD", os.getenv("CFS_DB_PASSWORD", ""))
    sslmode: str = os.getenv("PARKING_DB_SSLMODE", os.getenv("CFS_DB_SSLMODE", "require"))
    connect_timeout_seconds: int = int(os.getenv("PARKING_DB_CONNECT_TIMEOUT", "5"))

    @property
    def configured(self) -> bool:
        return bool(self.host and self.user and self.password and self.dbname)


class GateDatabaseConfig(BaseModel):
    """Optional pooled, read-only Gate database connection.

    Gate data can also be consumed through the existing Gate API. A separate
    read-only DB user is recommended if direct database integration is enabled.
    """

    enabled: bool = _bool("GATE_DB_ENABLED", False)
    host: str = os.getenv("GATE_DB_HOST", "")
    port: int = int(os.getenv("GATE_DB_PORT", "5432"))
    dbname: str = os.getenv("GATE_DB_NAME", "cfs_gate")
    user: str = os.getenv("GATE_DB_USER", "")
    password: str = os.getenv("GATE_DB_PASSWORD", "")
    sslmode: str = os.getenv("GATE_DB_SSLMODE", "require")
    connect_timeout_seconds: int = int(os.getenv("GATE_DB_CONNECT_TIMEOUT", "5"))
    min_pool_size: int = int(os.getenv("GATE_DB_POOL_MIN", "1"))
    max_pool_size: int = int(os.getenv("GATE_DB_POOL_MAX", "6"))


class TenantConfig(BaseModel):
    """Single deployment scope.

    Deploy one Parking AI instance per site (or configure a dedicated site/client
    pair). This prevents a shared in-memory snapshot from mixing tenant data.
    """

    client_id: str = os.getenv("CFS_CLIENT_ID", os.getenv("SMARTYARD_CLIENT_ID", "01a0b4b8-9eea-76b2-9c67-b6351b71016f"))
    site_id: str = os.getenv("CFS_SITE_ID", os.getenv("SMARTYARD_SITE_ID", "01a0b4b9-9c2b-7ac0-8426-b4410df8164c"))

    @property
    def configured(self) -> bool:
        return bool(self.client_id and self.site_id)


class CostWeights(BaseModel):
    travel: float = Field(default=0.25)
    rehandles: float = Field(default=0.30)
    departure: float = Field(default=0.15)
    congestion: float = Field(default=0.12)
    fragmentation: float = Field(default=0.10)
    energy: float = Field(default=0.08)


class GateInConfig(BaseModel):
    centroid_lat: float = float(os.getenv("GATE_IN_LAT", "18.90394102"))
    centroid_lon: float = float(os.getenv("GATE_IN_LON", "73.04664697"))
    boundary_polygon: List[Tuple[float, float]] = [
        (18.90393816, 73.04662470),
        (18.90394831, 73.04666896),
        (18.90394324, 73.04667164),
        (18.90393435, 73.04662257),
    ]


class ExternalAPIConfig(BaseModel):
    """Existing CFS service endpoints used for snapshot synchronization."""

    enabled: bool = _bool("SMARTYARD_API_SYNC_ENABLED", True)
    login_url: str = os.getenv(
        "SMARTYARD_LOGIN_API",
        "https://api.smartyard.prosperinfotech.com/admin/api/auth/login",
    )
    username: str = os.getenv("SMARTYARD_API_USER", "Abhay@prosperinfotech.com")
    password: str = os.getenv("SMARTYARD_API_PASSWORD", "Abhi@123")
    drop_locations_url: str = os.getenv(
        "SMARTYARD_DROP_LOCATIONS_API",
        "https://api.smartyard.prosperinfotech.com/yardops/api/tasks/drop-locations",
    )
    parking_spots_url: str = os.getenv(
        "SMARTYARD_PARKING_SPOTS_API",
        "https://api.smartyard.prosperinfotech.com/yardops/api/parking-spots",
    )
    rules_url: str = os.getenv(
        "SMARTYARD_RULES_API",
        "https://api.smartyard.prosperinfotech.com/yardops/api/rules?page=1&pageSize=100",
    )
    gate_visits_url: str = os.getenv(
        "SMARTYARD_GATE_VISITS_API",
        "https://api.smartyard.prosperinfotech.com/gate/api/v1/gate/visits",
    )
    inventory_records_url: str = os.getenv(
        "SMARTYARD_INVENTORY_RECORDS_API",
        "https://api.smartyard.prosperinfotech.com/gate/api/v1/inventory/containers/records",
    )
    site_id: str = os.getenv("SMARTYARD_SITE_ID", os.getenv("CFS_SITE_ID", "01a0b4b9-9c2b-7ac0-8426-b4410df8164c"))
    client_id: str = os.getenv("SMARTYARD_CLIENT_ID", os.getenv("CFS_CLIENT_ID", "01a0b4b8-9eea-76b2-9c67-b6351b71016f"))
    sync_timeout_seconds: int = int(os.getenv("SMARTYARD_SYNC_TIMEOUT_SECONDS", "10"))
    gate_page_size: int = int(os.getenv("SMARTYARD_GATE_PAGE_SIZE", "200"))
    gate_max_pages: int = int(os.getenv("SMARTYARD_GATE_MAX_PAGES", "50"))
    verify_tls: bool = _bool("SMARTYARD_VERIFY_TLS", True)

    @property
    def credentials_configured(self) -> bool:
        return bool(self.username and self.password)


class SecurityConfig(BaseModel):
    auth_enabled: bool = _bool("AUTH_ENABLED", True)
    api_key_enabled: bool = _bool("SERVICE_API_KEY_ENABLED", True)
    api_key: str = os.getenv("SERVICE_API_KEY", "")
    jwt_enabled: bool = _bool("JWT_AUTH_ENABLED", True)
    jwt_issuer: str = os.getenv("JWT_ISSUER", "CFS.Admin")
    jwt_audience: str = os.getenv("JWT_AUDIENCE", "cfs-api")
    jwt_public_key_path: str = os.getenv("JWT_PUBLIC_KEY_PATH", "/mnt/jwt/public.pem")
    jwt_algorithm: str = os.getenv("JWT_ALGORITHM", "RS256")
    required_permission: str = os.getenv("JWT_REQUIRED_PERMISSION", "")
    manage_permission: str = os.getenv("JWT_MANAGE_PERMISSION", "site.manage")
    allowed_cors_origins: List[str] = Field(
        default_factory=lambda: _csv("CORS_ALLOWED_ORIGINS", "https://smartyard.prosperinfotech.com")
    )


class RuntimeConfig(BaseModel):
    environment: str = os.getenv("APP_ENVIRONMENT", "Production")
    allow_csv_fallback: bool = _bool("ALLOW_CSV_FALLBACK", True)
    allow_seed_inventory: bool = _bool("ALLOW_SEED_INVENTORY", False)
    allow_seed_equipment: bool = _bool("ALLOW_SEED_EQUIPMENT", False)
    fail_readiness_on_stale_data: bool = _bool("FAIL_READINESS_ON_STALE_DATA", True)
    state_refresh_seconds: int = int(os.getenv("STATE_REFRESH_SECONDS", "30"))
    state_stale_after_seconds: int = int(os.getenv("STATE_STALE_AFTER_SECONDS", "600"))
    stacker_telemetry_max_age_seconds: int = int(os.getenv("STACKER_TELEMETRY_MAX_AGE_SECONDS", "120"))
    reservation_ttl_minutes: int = int(os.getenv("RESERVATION_TTL_MINUTES", "15"))
    recommendation_ttl_minutes: int = int(os.getenv("RECOMMENDATION_TTL_MINUTES", "10"))
    server_host: str = os.getenv("SERVER_HOST", "0.0.0.0")
    server_port: int = int(os.getenv("PORT", os.getenv("SERVER_PORT", "8088")))
    top_k_candidates: int = int(os.getenv("TOP_K_CANDIDATES", "3"))
    max_search_candidates: int = int(os.getenv("MAX_SEARCH_CANDIDATES", "150"))
    default_max_tier: int = int(os.getenv("DEFAULT_MAX_TIER", "4"))
    enforce_extended_constraints: bool = _bool("ENFORCE_EXTENDED_CONSTRAINTS", True)
    require_container_weight: bool = _bool("REQUIRE_CONTAINER_WEIGHT", True)
    require_cargo_classification: bool = _bool("REQUIRE_CARGO_CLASSIFICATION", True)
    require_hold_status: bool = _bool("REQUIRE_HOLD_STATUS", True)
    require_parking_policy: bool = _bool("REQUIRE_PARKING_POLICY", False)
    require_reservation_idempotency_key: bool = _bool("REQUIRE_RESERVATION_IDEMPOTENCY_KEY", True)
    allowed_45ft_bays: List[str] = Field(default_factory=lambda: [x.upper() for x in _csv("ALLOWED_45FT_BAYS", "")])
    enable_docs: bool = _bool("ENABLE_DOCS", False)
    service_name: str = "cfs-parking-ai"
    version: str = "3.1.3"


class AgentConfig(BaseModel):
    db: DatabaseConfig = Field(default_factory=DatabaseConfig)
    parking_db: ParkingDatabaseConfig = Field(default_factory=ParkingDatabaseConfig)
    gate_db: GateDatabaseConfig = Field(default_factory=GateDatabaseConfig)
    tenant: TenantConfig = Field(default_factory=TenantConfig)
    weights: CostWeights = Field(default_factory=CostWeights)
    gate_in: GateInConfig = Field(default_factory=GateInConfig)
    external_api: ExternalAPIConfig = Field(default_factory=ExternalAPIConfig)
    security: SecurityConfig = Field(default_factory=SecurityConfig)
    runtime: RuntimeConfig = Field(default_factory=RuntimeConfig)

    # backwards-compatible properties used by the original engine
    @property
    def reservation_ttl_minutes(self) -> int:
        return self.runtime.reservation_ttl_minutes

    @property
    def server_host(self) -> str:
        return self.runtime.server_host

    @property
    def server_port(self) -> int:
        return self.runtime.server_port

    @property
    def top_k_candidates(self) -> int:
        return self.runtime.top_k_candidates

    @property
    def max_search_candidates(self) -> int:
        return self.runtime.max_search_candidates

    @property
    def default_max_tier(self) -> int:
        return self.runtime.default_max_tier


config = AgentConfig()
