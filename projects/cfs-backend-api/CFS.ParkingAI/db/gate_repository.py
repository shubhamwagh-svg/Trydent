"""Read-only adapter for the CFS.Gate PostgreSQL database.

The adapter intentionally discovers common column names instead of hardcoding a
single migration version. It never writes to the Gate database and uses a small
thread-safe connection pool because recommendation requests may resolve
container metadata concurrently.
"""
from __future__ import annotations

import logging
import threading
from contextlib import contextmanager
from typing import Optional

try:
    import psycopg2
    from psycopg2 import pool
    from psycopg2.extras import RealDictCursor
except ImportError:  # allows local engine tests without DB extras installed
    psycopg2 = None
    pool = None
    RealDictCursor = None

try:
    from config import config
    from engine.models import ContainerInfo, ContainerSize, CargoType, HoldType
except ImportError:  # pragma: no cover
    from ..config import config
    from ..engine.models import ContainerInfo, ContainerSize, CargoType, HoldType

logger = logging.getLogger("ParkingAI.GateDB")


class GateReadRepository:
    def __init__(self) -> None:
        self.enabled = config.gate_db.enabled
        self._pool = None
        self._init_lock = threading.Lock()
        self._table_exists_cache: dict[str, bool] = {}
        self._columns_cache: dict[str, set[str]] = {}

    def initialize(self) -> None:
        if not self.enabled:
            return
        c = config.gate_db
        if psycopg2 is None or pool is None:
            raise RuntimeError("psycopg2-binary is required when Gate DB integration is enabled")
        if not (c.host and c.user and c.password and c.dbname):
            raise RuntimeError("Gate DB integration is enabled but credentials are incomplete")
        with self._init_lock:
            if self._pool is None:
                self._pool = pool.ThreadedConnectionPool(
                    c.min_pool_size,
                    c.max_pool_size,
                    host=c.host,
                    port=c.port,
                    dbname=c.dbname,
                    user=c.user,
                    password=c.password,
                    sslmode=c.sslmode,
                    connect_timeout=c.connect_timeout_seconds,
                    application_name="cfs-parking-ai-gate-reader",
                )

    @contextmanager
    def _connect(self):
        if not self.enabled:
            raise RuntimeError("Gate DB integration is disabled")
        if self._pool is None:
            self.initialize()
        assert self._pool is not None
        conn = self._pool.getconn()
        try:
            # The runtime role has SELECT-only grants; rollback on any error so
            # a pooled connection never returns in an aborted transaction state.
            yield conn
            conn.rollback()
        except Exception:
            conn.rollback()
            raise
        finally:
            self._pool.putconn(conn)

    def close(self) -> None:
        if self._pool is not None:
            self._pool.closeall()
            self._pool = None
        with self._init_lock:
            self._table_exists_cache.clear()
            self._columns_cache.clear()

    def _has_relation(self, cur, qualified_name: str) -> bool:
        cached = self._table_exists_cache.get(qualified_name)
        if cached is not None:
            return cached
        cur.execute("SELECT to_regclass(%s) IS NOT NULL AS exists_flag", (qualified_name,))
        exists = bool(cur.fetchone()["exists_flag"])
        with self._init_lock:
            self._table_exists_cache[qualified_name] = exists
        return exists

    def _columns(self, cur, table: str) -> set[str]:
        cached = self._columns_cache.get(table)
        if cached is not None:
            return cached
        cur.execute(
            "SELECT column_name FROM information_schema.columns WHERE table_schema='public' AND table_name=%s",
            (table,),
        )
        cols = {
            r["column_name"] if isinstance(r, dict) else r[0]
            for r in cur.fetchall()
        }
        with self._init_lock:
            self._columns_cache[table] = cols
        return cols

    @staticmethod
    def _pick(cols: set[str], *names: str) -> Optional[str]:
        return next((n for n in names if n in cols), None)

    @staticmethod
    def _scope_sql(cols: set[str]) -> tuple[str, list[str]]:
        if not config.tenant.configured:
            if config.runtime.environment.strip().lower() == "production":
                raise RuntimeError("CFS_CLIENT_ID and CFS_SITE_ID are required for production Gate DB reads")
            return "", []
        if not {"client_id", "site_id"}.issubset(cols):
            if config.runtime.environment.strip().lower() == "production":
                raise RuntimeError("Gate DB source must expose client_id and site_id for production tenant isolation")
            return "", []
        return " AND client_id=%s AND site_id=%s", [config.tenant.client_id, config.tenant.site_id]

    @staticmethod
    def _to_container(row, *, size_col: str, weight_col: Optional[str], cargo_col: Optional[str],
                      hold_col: Optional[str], imo_col: Optional[str], etd_col: Optional[str],
                      reefer_col: Optional[str] = None, oog_col: Optional[str] = None,
                      line_col: Optional[str] = None,
                      container_col: str = "container_number") -> ContainerInfo:
        raw_size = row.get(size_col) if size_col else None
        try:
            csize = ContainerSize.from_input(raw_size) if raw_size is not None else ContainerSize.FT20
        except ValueError:
            csize = ContainerSize.FT20
        raw_cargo = row.get(cargo_col) if cargo_col else None
        cargo_text = str(raw_cargo or "DRY").upper()
        cargo = CargoType(cargo_text) if cargo_text in CargoType._value2member_map_ else CargoType.DRY
        raw_weight = row.get(weight_col) if weight_col else None
        raw_hold = row.get(hold_col) if hold_col else None
        hold_text = str(raw_hold or "NONE").upper().replace("_HOLD", "")
        hold = HoldType(hold_text) if hold_text in HoldType._value2member_map_ else HoldType.NONE
        return ContainerInfo(
            container_number=str(row[container_col]).upper(),
            size=csize,
            cargo_type=cargo,
            weight_kg=float(raw_weight or 0),
            imo_class=row.get(imo_col) if imo_col else None,
            hold_type=hold,
            etd=row.get(etd_col) if etd_col else None,
            is_reefer=bool(row.get(reefer_col)) if reefer_col else cargo == CargoType.REEFER,
            is_oog=bool(row.get(oog_col)) if oog_col else cargo == CargoType.OOG,
            line_operator=(str(row.get(line_col)).strip() if line_col and row.get(line_col) else None),
            size_verified=raw_size is not None,
            weight_verified=raw_weight is not None and float(raw_weight or 0) > 0,
            cargo_verified=raw_cargo is not None and cargo_text in CargoType._value2member_map_,
            hold_verified=raw_hold is not None and hold_text in HoldType._value2member_map_,
        )

    def get_container(self, container_number: str) -> Optional[ContainerInfo]:
        if not self.enabled:
            return None
        with self._connect() as conn:
            with conn.cursor(cursor_factory=RealDictCursor) as cur:
                if self._has_relation(cur, "public.cfs_ai_gate_container_source"):
                    view_cols = self._columns(cur, "cfs_ai_gate_container_source")
                    scope_sql, scope_params = self._scope_sql(view_cols)
                    optional_cols = [c for c in ("is_reefer", "is_oog", "line_operator") if c in view_cols]
                    select_cols = [
                        "container_number", "size_ft", "gross_weight_kg", "cargo_type",
                        "hold_type", "imo_class", "etd_timestamp", *optional_cols,
                    ]
                    cur.execute(
                        f"""
                        SELECT {','.join(select_cols)}
                        FROM cfs_ai_gate_container_source
                        WHERE UPPER(container_number)=UPPER(%s){scope_sql}
                        LIMIT 1
                        """,
                        [container_number.strip(), *scope_params],
                    )
                    row = cur.fetchone()
                    if not row:
                        return None
                    return self._to_container(
                        row, size_col="size_ft", weight_col="gross_weight_kg", cargo_col="cargo_type",
                        hold_col="hold_type", imo_col="imo_class", etd_col="etd_timestamp",
                        reefer_col="is_reefer" if "is_reefer" in view_cols else None,
                        oog_col="is_oog" if "is_oog" in view_cols else None,
                        line_col="line_operator" if "line_operator" in view_cols else None,
                    )

                if not self._has_relation(cur, "public.visits"):
                    raise RuntimeError("Gate database contains neither cfs_ai_gate_container_source nor public.visits")
                cols = self._columns(cur, "visits")
                container_col = self._pick(cols, "container_number", "container_no", "containerno")
                size_col = self._pick(cols, "container_size", "size", "size_ft")
                if not container_col:
                    raise RuntimeError("Gate visits table has no supported container number column")
                weight_col = self._pick(cols, "gross_weight_kg", "weight_kg", "weight")
                cargo_col = self._pick(cols, "cargo_type")
                hold_col = self._pick(cols, "hold_type", "hold_status")
                imo_col = self._pick(cols, "imo_class")
                etd_col = self._pick(cols, "etd", "etd_timestamp")
                reefer_col = self._pick(cols, "is_reefer", "reefer")
                oog_col = self._pick(cols, "is_oog", "oog")
                line_col = self._pick(cols, "line_operator", "shipping_line", "line")
                timestamp_col = self._pick(cols, "updated_at", "captured_at", "created_at", "arrival_at")
                select_cols = [container_col]
                for col in [size_col, weight_col, cargo_col, hold_col, imo_col, etd_col, reefer_col, oog_col, line_col, timestamp_col]:
                    if col and col not in select_cols:
                        select_cols.append(col)
                scope_sql, scope_params = self._scope_sql(cols)
                order_sql = f" ORDER BY {timestamp_col} DESC NULLS LAST" if timestamp_col else ""
                cur.execute(
                    f"SELECT {','.join(select_cols)} FROM visits WHERE UPPER({container_col})=UPPER(%s){scope_sql}{order_sql} LIMIT 1",
                    [container_number.strip(), *scope_params],
                )
                row = cur.fetchone()
                if not row:
                    return None
                return self._to_container(
                    row,
                    size_col=size_col,
                    weight_col=weight_col,
                    cargo_col=cargo_col,
                    hold_col=hold_col,
                    imo_col=imo_col,
                    etd_col=etd_col,
                    reefer_col=reefer_col,
                    oog_col=oog_col,
                    line_col=line_col,
                    container_col=container_col,
                )

    def healthcheck(self) -> bool:
        if not self.enabled:
            return True
        try:
            with self._connect() as conn:
                with conn.cursor() as cur:
                    cur.execute("SELECT 1")
                    return cur.fetchone()[0] == 1
        except Exception:
            logger.exception("Gate DB healthcheck failed")
            return False
