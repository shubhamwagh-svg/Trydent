"""PostgreSQL-backed coordination and audit store.

The decision service does *not* become the owner of YardOps inventory.  It owns
short-lived recommendation/reservation records and audit history.  Authoritative
container placement remains with CFS.YardOps.
"""
from __future__ import annotations

import hashlib
import json
import logging
import threading
import uuid
from contextlib import contextmanager
from datetime import datetime, timezone
from typing import Any, Dict, Iterable, Optional

try:
    import psycopg2
    from psycopg2 import pool
    from psycopg2.errors import UniqueViolation
    from psycopg2.extras import Json, RealDictCursor
except ImportError:  # allows engine-only/local tests without PostgreSQL driver
    psycopg2 = None
    pool = None
    UniqueViolation = Exception
    Json = None
    RealDictCursor = None

try:
    from config import config
except ImportError:  # pragma: no cover
    from ..config import config

logger = logging.getLogger("ParkingAI.Persistence")


SCHEMA_SQL = """
CREATE TABLE IF NOT EXISTS cfs_ai_recommendations (
    recommendation_id UUID PRIMARY KEY,
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    container_number VARCHAR(20) NOT NULL,
    request_hash VARCHAR(64) NOT NULL,
    request_json JSONB NOT NULL,
    response_json JSONB NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    expires_at TIMESTAMPTZ NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_recommendations_container
    ON cfs_ai_recommendations(container_number, created_at DESC);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_recommendations_expiry
    ON cfs_ai_recommendations(expires_at);

CREATE TABLE IF NOT EXISTS cfs_ai_reservations (
    reservation_id UUID PRIMARY KEY,
    recommendation_id UUID NULL REFERENCES cfs_ai_recommendations(recommendation_id) ON DELETE SET NULL,
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    container_number VARCHAR(20) NOT NULL,
    parking_location VARCHAR(40) NOT NULL,
    size_ft INT NOT NULL CHECK (size_ft IN (20,40,45)),
    tier INT NOT NULL CHECK (tier >= 1),
    physical_spot_ids JSONB NOT NULL,
    idempotency_key VARCHAR(100),
    status VARCHAR(20) NOT NULL DEFAULT 'ACTIVE',
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    expires_at TIMESTAMPTZ NOT NULL,
    committed_at TIMESTAMPTZ NULL,
    cancelled_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_reservations_status_expiry
    ON cfs_ai_reservations(status, expires_at);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_reservations_container
    ON cfs_ai_reservations(container_number, created_at DESC);
CREATE UNIQUE INDEX IF NOT EXISTS uq_cfs_ai_reservation_idempotency
    ON cfs_ai_reservations(client_id, site_id, idempotency_key)
    WHERE idempotency_key IS NOT NULL;

CREATE TABLE IF NOT EXISTS cfs_ai_reservation_cells (
    reservation_id UUID NOT NULL REFERENCES cfs_ai_reservations(reservation_id) ON DELETE CASCADE,
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    parking_spot_id VARCHAR(100) NOT NULL,
    tier INT NOT NULL,
    PRIMARY KEY (reservation_id, parking_spot_id, tier),
    UNIQUE (client_id, site_id, parking_spot_id, tier)
);

CREATE TABLE IF NOT EXISTS cfs_ai_parking_spot_policy (
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    parking_spot_id VARCHAR(100) NOT NULL,
    is_reefer_equipped BOOLEAN,
    is_hazmat_approved BOOLEAN,
    is_oog_approved BOOLEAN NOT NULL DEFAULT FALSE,
    supports_45ft BOOLEAN NOT NULL DEFAULT FALSE,
    is_customs_exam_zone BOOLEAN NOT NULL DEFAULT FALSE,
    allowed_line_operators TEXT[] NOT NULL DEFAULT ARRAY[]::TEXT[],
    route_accessible BOOLEAN NOT NULL DEFAULT TRUE,
    sensor_online BOOLEAN NOT NULL DEFAULT TRUE,
    is_blocked BOOLEAN NOT NULL DEFAULT FALSE,
    ground_bearing_ok BOOLEAN NOT NULL DEFAULT TRUE,
    fire_lane_clear BOOLEAN NOT NULL DEFAULT TRUE,
    max_container_weight_kg NUMERIC(10,2) NOT NULL DEFAULT 45000,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (client_id, site_id, parking_spot_id)
);

CREATE TABLE IF NOT EXISTS cfs_ai_decision_audit (
    audit_id UUID PRIMARY KEY,
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    correlation_id VARCHAR(100),
    decision_type VARCHAR(30) NOT NULL,
    container_number VARCHAR(20),
    parking_location VARCHAR(40),
    actor VARCHAR(200),
    payload JSONB NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_decision_audit_container
    ON cfs_ai_decision_audit(container_number, created_at DESC);
"""


class PostgresDecisionStore:
    def __init__(self) -> None:
        self.enabled = bool(config.db.persistence_enabled and config.db.configured)
        self._pool: Optional[Any] = None
        self._init_lock = threading.Lock()

    def _dsn(self) -> Dict[str, Any]:
        return {
            "host": config.db.host,
            "port": config.db.port,
            "dbname": config.db.dbname,
            "user": config.db.user,
            "password": config.db.password,
            "sslmode": config.db.sslmode,
            "connect_timeout": config.db.connect_timeout_seconds,
            "application_name": "cfs-parking-ai",
        }

    def initialize(self) -> None:
        if not self.enabled:
            logger.warning("PostgreSQL persistence is disabled or DB credentials are incomplete")
            return
        if psycopg2 is None or pool is None:
            raise RuntimeError("psycopg2-binary is required when PostgreSQL persistence is enabled")
        with self._init_lock:
            if self._pool is None:
                self._pool = pool.ThreadedConnectionPool(
                    config.db.min_pool_size,
                    config.db.max_pool_size,
                    **self._dsn(),
                )
            with self.connection() as conn:
                with conn.cursor() as cur:
                    if config.db.auto_migrate:
                        cur.execute(SCHEMA_SQL)
                    else:
                        cur.execute("SELECT to_regclass('public.cfs_ai_recommendations'), to_regclass('public.cfs_ai_reservations'), to_regclass('public.cfs_ai_decision_audit')")
                        required = cur.fetchone()
                        if not all(required):
                            raise RuntimeError("AI decision tables are missing. Apply db/001_ai_decision_store.sql before deployment or set CFS_AUTO_MIGRATE=true for non-production environments.")
                conn.commit()
        logger.info("PostgreSQL decision store initialized")

    @contextmanager
    def connection(self):
        if not self.enabled:
            raise RuntimeError("PostgreSQL decision store is not enabled/configured")
        if self._pool is None:
            self.initialize()
        assert self._pool is not None
        conn = self._pool.getconn()
        try:
            yield conn
        except Exception:
            conn.rollback()
            raise
        finally:
            self._pool.putconn(conn)

    def close(self) -> None:
        if self._pool:
            self._pool.closeall()
            self._pool = None

    def healthcheck(self) -> bool:
        if not self.enabled:
            return False
        try:
            with self.connection() as conn:
                with conn.cursor() as cur:
                    cur.execute("SELECT 1")
                    return cur.fetchone()[0] == 1
        except Exception:
            logger.exception("Decision store healthcheck failed")
            return False

    @staticmethod
    def request_hash(payload: Dict[str, Any]) -> str:
        canonical = json.dumps(payload, sort_keys=True, default=str, separators=(",", ":"))
        return hashlib.sha256(canonical.encode("utf-8")).hexdigest()

    def purge_expired(self) -> int:
        if not self.enabled:
            return 0
        with self.connection() as conn:
            with conn.cursor() as cur:
                cur.execute(
                    """
                    SELECT reservation_id FROM cfs_ai_reservations
                    WHERE client_id=%s AND site_id=%s AND status='ACTIVE' AND expires_at <= NOW()
                    FOR UPDATE
                    """
                    , (config.tenant.client_id, config.tenant.site_id)
                )
                ids = [str(r[0]) for r in cur.fetchall()]
                if ids:
                    cur.execute("DELETE FROM cfs_ai_reservation_cells WHERE reservation_id::text = ANY(%s)", (ids,))
                    cur.execute(
                        "UPDATE cfs_ai_reservations SET status='EXPIRED' WHERE reservation_id::text = ANY(%s)",
                        (ids,),
                    )
                cur.execute("DELETE FROM cfs_ai_recommendations WHERE client_id=%s AND site_id=%s AND expires_at < NOW() - INTERVAL '1 hour'", (config.tenant.client_id, config.tenant.site_id))
            conn.commit()
        return len(ids)

    def save_recommendation(
        self,
        recommendation_id: str,
        container_number: str,
        request_payload: Dict[str, Any],
        response_payload: Dict[str, Any],
        expires_at: datetime,
    ) -> None:
        if not self.enabled:
            return
        with self.connection() as conn:
            with conn.cursor() as cur:
                cur.execute(
                    """
                    INSERT INTO cfs_ai_recommendations
                    (recommendation_id, client_id, site_id, container_number, request_hash, request_json, response_json, expires_at)
                    VALUES (%s,%s,%s,%s,%s,%s,%s,%s)
                    ON CONFLICT (recommendation_id) DO NOTHING
                    """,
                    (
                        recommendation_id,
                        config.tenant.client_id,
                        config.tenant.site_id,
                        container_number.upper(),
                        self.request_hash(request_payload),
                        Json(request_payload),
                        Json(response_payload),
                        expires_at,
                    ),
                )
            conn.commit()

    def get_recommendation(self, recommendation_id: str) -> Optional[Dict[str, Any]]:
        if not self.enabled:
            return None
        with self.connection() as conn:
            with conn.cursor(cursor_factory=RealDictCursor) as cur:
                cur.execute(
                    """
                    SELECT * FROM cfs_ai_recommendations
                    WHERE recommendation_id=%s AND client_id=%s AND site_id=%s AND expires_at > NOW()
                    """,
                    (recommendation_id, config.tenant.client_id, config.tenant.site_id),
                )
                row = cur.fetchone()
                return dict(row) if row else None

    def reserve_candidate(
        self,
        *,
        reservation_id: str,
        recommendation_id: Optional[str],
        container_number: str,
        parking_location: str,
        size_ft: int,
        tier: int,
        physical_spot_ids: Iterable[str],
        expires_at: datetime,
        idempotency_key: Optional[str] = None,
    ) -> Dict[str, Any]:
        if not self.enabled:
            raise RuntimeError("Persistent reservation requires PostgreSQL")
        self.purge_expired()
        ids = [str(x) for x in physical_spot_ids]
        if idempotency_key:
            existing = self.get_reservation_by_idempotency(idempotency_key)
            if existing:
                if (existing["container_number"] == container_number.upper()
                        and existing["parking_location"] == parking_location
                        and existing["status"] == "ACTIVE"):
                    return dict(existing)
                raise ValueError("Idempotency key was already used for a different reservation operation")
        try:
            with self.connection() as conn:
                with conn.cursor() as cur:
                    cur.execute(
                        """
                        INSERT INTO cfs_ai_reservations
                        (reservation_id,recommendation_id,client_id,site_id,container_number,parking_location,size_ft,tier,physical_spot_ids,idempotency_key,expires_at)
                        VALUES (%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s)
                        """,
                        (
                            reservation_id,
                            recommendation_id or None,
                            config.tenant.client_id,
                            config.tenant.site_id,
                            container_number.upper(),
                            parking_location,
                            size_ft,
                            tier,
                            Json(ids),
                            idempotency_key,
                            expires_at,
                        ),
                    )
                    for spot_id in ids:
                        cur.execute(
                            "INSERT INTO cfs_ai_reservation_cells(reservation_id,client_id,site_id,parking_spot_id,tier) VALUES (%s,%s,%s,%s,%s)",
                            (reservation_id, config.tenant.client_id, config.tenant.site_id, spot_id, tier),
                        )
                conn.commit()
        except UniqueViolation as exc:
            # Concurrent retries with the same idempotency key can race between
            # the initial lookup and INSERT. After the failed transaction has
            # been rolled back by the connection context, re-read the key and
            # return the already-created reservation when it is the same
            # operation. This makes retries safe across multiple replicas.
            if idempotency_key:
                existing = self.get_reservation_by_idempotency(idempotency_key)
                if existing:
                    if (existing["container_number"] == container_number.upper()
                            and existing["parking_location"] == parking_location
                            and existing["status"] == "ACTIVE"):
                        return dict(existing)
                    raise ValueError("Idempotency key was already used for a different reservation operation") from exc
            raise ValueError("One or more physical cells are already reserved by another operation") from exc
        return {
            "reservation_id": reservation_id,
            "recommendation_id": recommendation_id,
            "container_number": container_number.upper(),
            "parking_location": parking_location,
            "size_ft": size_ft,
            "tier": tier,
            "physical_spot_ids": ids,
            "idempotency_key": idempotency_key,
            "expires_at": expires_at,
        }

    def get_reservation_by_idempotency(self, idempotency_key: str) -> Optional[Dict[str, Any]]:
        if not self.enabled:
            return None
        with self.connection() as conn:
            with conn.cursor(cursor_factory=RealDictCursor) as cur:
                cur.execute(
                    """
                    SELECT * FROM cfs_ai_reservations
                    WHERE client_id=%s AND site_id=%s AND idempotency_key=%s
                    """,
                    (config.tenant.client_id, config.tenant.site_id, idempotency_key),
                )
                row = cur.fetchone()
                return dict(row) if row else None

    def get_reservation(self, reservation_id: str, for_update: bool = False) -> Optional[Dict[str, Any]]:
        if not self.enabled:
            return None
        with self.connection() as conn:
            with conn.cursor(cursor_factory=RealDictCursor) as cur:
                suffix = " FOR UPDATE" if for_update else ""
                cur.execute(
                    "SELECT * FROM cfs_ai_reservations WHERE reservation_id=%s AND client_id=%s AND site_id=%s" + suffix,
                    (reservation_id, config.tenant.client_id, config.tenant.site_id),
                )
                row = cur.fetchone()
                return dict(row) if row else None

    def commit_reservation(self, reservation_id: str) -> Dict[str, Any]:
        """Marks an AI reservation committed and releases its AI cell locks.

        The caller (normally CFS.YardOps) remains responsible for committing the
        authoritative inventory/task transaction.
        """
        if not self.enabled:
            raise RuntimeError("Persistent reservation requires PostgreSQL")
        with self.connection() as conn:
            with conn.cursor(cursor_factory=RealDictCursor) as cur:
                cur.execute(
                    "SELECT * FROM cfs_ai_reservations WHERE reservation_id=%s AND client_id=%s AND site_id=%s FOR UPDATE",
                    (reservation_id, config.tenant.client_id, config.tenant.site_id),
                )
                row = cur.fetchone()
                if not row:
                    raise KeyError("Reservation not found")
                if row["status"] == "COMMITTED":
                    conn.commit()
                    return dict(row)
                if row["status"] != "ACTIVE" or row["expires_at"] <= datetime.now(timezone.utc):
                    raise ValueError(f"Reservation is not active (status={row['status']})")
                cur.execute("DELETE FROM cfs_ai_reservation_cells WHERE reservation_id=%s", (reservation_id,))
                cur.execute(
                    """
                    UPDATE cfs_ai_reservations
                    SET status='COMMITTED', committed_at=NOW()
                    WHERE reservation_id=%s AND client_id=%s AND site_id=%s
                    RETURNING *
                    """,
                    (reservation_id, config.tenant.client_id, config.tenant.site_id),
                )
                updated = dict(cur.fetchone())
            conn.commit()
        return updated

    def renew_reservation(self, reservation_id: str, ttl_minutes: int) -> Dict[str, Any]:
        """Extend an active AI reservation while an authoritative YardOps move is in progress."""
        if not self.enabled:
            raise RuntimeError("Persistent reservation requires PostgreSQL")
        if ttl_minutes < 1 or ttl_minutes > 240:
            raise ValueError("ttl_minutes must be between 1 and 240")
        with self.connection() as conn:
            with conn.cursor(cursor_factory=RealDictCursor) as cur:
                cur.execute(
                    "SELECT * FROM cfs_ai_reservations WHERE reservation_id=%s AND client_id=%s AND site_id=%s FOR UPDATE",
                    (reservation_id, config.tenant.client_id, config.tenant.site_id),
                )
                row = cur.fetchone()
                if not row:
                    raise KeyError("Reservation not found")
                if row["status"] != "ACTIVE" or row["expires_at"] <= datetime.now(timezone.utc):
                    raise ValueError(f"Reservation is not active (status={row['status']})")
                cur.execute(
                    """
                    UPDATE cfs_ai_reservations
                    SET expires_at = NOW() + (%s * INTERVAL '1 minute')
                    WHERE reservation_id=%s AND client_id=%s AND site_id=%s
                    RETURNING *
                    """,
                    (ttl_minutes, reservation_id, config.tenant.client_id, config.tenant.site_id),
                )
                updated = dict(cur.fetchone())
            conn.commit()
        return updated

    def cancel_reservation(self, reservation_id: str) -> Dict[str, Any]:
        if not self.enabled:
            raise RuntimeError("Persistent reservation requires PostgreSQL")
        with self.connection() as conn:
            with conn.cursor(cursor_factory=RealDictCursor) as cur:
                cur.execute("SELECT * FROM cfs_ai_reservations WHERE reservation_id=%s AND client_id=%s AND site_id=%s FOR UPDATE", (reservation_id, config.tenant.client_id, config.tenant.site_id))
                row = cur.fetchone()
                if not row:
                    raise KeyError("Reservation not found")
                if row["status"] == "CANCELLED":
                    conn.commit()
                    return dict(row)
                if row["status"] == "COMMITTED":
                    raise ValueError("Committed reservation cannot be cancelled")
                if row["status"] == "EXPIRED":
                    raise ValueError("Expired reservation cannot be cancelled")
                cur.execute("DELETE FROM cfs_ai_reservation_cells WHERE reservation_id=%s", (reservation_id,))
                cur.execute(
                    """
                    UPDATE cfs_ai_reservations SET status='CANCELLED', cancelled_at=NOW()
                    WHERE reservation_id=%s AND client_id=%s AND site_id=%s RETURNING *
                    """,
                    (reservation_id, config.tenant.client_id, config.tenant.site_id),
                )
                updated = dict(cur.fetchone())
            conn.commit()
        return updated


    def list_active_reservations(self):
        """Return active, unexpired reservations as engine SlotReservation models."""
        if not self.enabled:
            return []
        self.purge_expired()
        try:
            from engine.models import SlotReservation, ContainerSize
        except ImportError:  # pragma: no cover
            from ..engine.models import SlotReservation, ContainerSize
        result = []
        with self.connection() as conn:
            with conn.cursor(cursor_factory=RealDictCursor) as cur:
                cur.execute("SELECT * FROM cfs_ai_reservations WHERE client_id=%s AND site_id=%s AND status='ACTIVE' AND expires_at > NOW()", (config.tenant.client_id, config.tenant.site_id))
                for row in cur.fetchall():
                    result.append(SlotReservation(
                        reservation_id=str(row["reservation_id"]),
                        recommendation_id=str(row["recommendation_id"]) if row["recommendation_id"] else None,
                        parking_location=row["parking_location"],
                        tier=row["tier"],
                        physical_spot_ids=list(row["physical_spot_ids"]),
                        container_number=row["container_number"],
                        size=ContainerSize.from_input(row["size_ft"]),
                        created_at=row["created_at"],
                        expires_at=row["expires_at"],
                    ))
        return result

    def record_audit(
        self,
        decision_type: str,
        payload: Dict[str, Any],
        *,
        container_number: Optional[str] = None,
        parking_location: Optional[str] = None,
        actor: Optional[str] = None,
        correlation_id: Optional[str] = None,
    ) -> None:
        if not self.enabled:
            return
        safe_payload = json.loads(json.dumps(payload, default=str))
        with self.connection() as conn:
            with conn.cursor() as cur:
                cur.execute(
                    """
                    INSERT INTO cfs_ai_decision_audit
                    (audit_id,client_id,site_id,correlation_id,decision_type,container_number,parking_location,actor,payload)
                    VALUES (%s,%s,%s,%s,%s,%s,%s,%s,%s)
                    """,
                    (
                        str(uuid.uuid4()), config.tenant.client_id, config.tenant.site_id, correlation_id, decision_type,
                        container_number.upper() if container_number else None,
                        parking_location, actor, Json(safe_payload),
                    ),
                )
            conn.commit()
