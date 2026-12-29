"""
Data Access Layer for CFS SmartYard AI Parking Agent.
Supports PostgreSQL (cfs_yardops database) with automatic fallback to
the 1,126 surveyed ground spots in surveyed_parking_spots.csv.
"""
import csv
import logging
import threading
from contextlib import contextmanager
from typing import List, Dict, Tuple, Optional
from datetime import datetime, timezone, timedelta
from pathlib import Path

try:
    from engine.models import (
        ParkingSpot, ContainerPlacement, PlacementCell, ContainerSize,
        CargoType, HoldType, Coordinate, ReachStacker, EquipmentStatus,
        SlotReservation,
    )
    from engine.stack_rules import ParkingStackRules
    from config import config
except ImportError:
    from ..engine.models import (
        ParkingSpot, ContainerPlacement, PlacementCell, ContainerSize,
        CargoType, HoldType, Coordinate, ReachStacker, EquipmentStatus,
        SlotReservation,
    )
    from ..engine.stack_rules import ParkingStackRules
    from ..config import config

logger = logging.getLogger("SmartYardRepo")

class YardOpsRepository:
    def __init__(self, csv_path: Optional[Path] = None):
        self.csv_path = csv_path or config.db.csv_fallback_path
        self._db_pool = None
        self._parking_pool = None
        self._pool_lock = threading.Lock()
        self._table_exists_cache: Dict[str, bool] = {}
        self._columns_cache: Dict[str, set[str]] = {}

    def load_parking_spots_from_csv(self) -> List[ParkingSpot]:
        """
        Parses surveyed 20FT physical ground spots from Geofences CSV.
        Extracts Bay, Stack (positive odd number), RowCode, 4 boundary corners,
        and center coordinate.
        """
        if not self.csv_path.exists():
            raise FileNotFoundError(f"Surveyed parking spots CSV not found at {self.csv_path}")

        spots: List[ParkingSpot] = []
        with open(self.csv_path, mode="r", encoding="utf-8-sig") as f:
            reader = csv.DictReader(f)
            for row_idx, row in enumerate(reader, start=2):
                name = row.get("Name", "").strip()
                if not name:
                    continue

                # Parse nomenclature: e.g. "B-25-F-1" or "B-25-F" or "C-12 6"
                try:
                    bay, stack, row_code = self._parse_spot_nomenclature(name)
                    if not ParkingStackRules.is_valid_physical_20ft_stack(stack):
                        # Skip non-odd physical stacks if legacy data has non-compliant numbers
                        continue

                    # Parse coordinates
                    lat1 = float(row["Latitude 1"])
                    lon1 = float(row["Longitude 1"])
                    lat2 = float(row["Latitude 2"])
                    lon2 = float(row["Longitude 2"])
                    lat3 = float(row["Latitude 3"])
                    lon3 = float(row["Longitude 3"])
                    lat4 = float(row["Latitude 4"])
                    lon4 = float(row["Longitude 4"])

                    boundary = [
                        Coordinate(lat=lat1, lon=lon1),
                        Coordinate(lat=lat2, lon=lon2),
                        Coordinate(lat=lat3, lon=lon3),
                        Coordinate(lat=lat4, lon=lon4)
                    ]

                    # Center coordinate
                    if row.get("Latitude 5") and row.get("Longitude 5") and row["Latitude 5"].strip():
                        center = Coordinate(lat=float(row["Latitude 5"]), lon=float(row["Longitude 5"]))
                    else:
                        center = Coordinate(
                            lat=(lat1 + lat2 + lat3 + lat4) / 4.0,
                            lon=(lon1 + lon2 + lon3 + lon4) / 4.0
                        )

                    # Determine reefer / hazmat zones based on Bay / area designations
                    is_reefer = bay.upper() in ("R", "RF", "C")
                    is_hazmat = bay.upper() in ("H", "HZ")

                    canonical_base_name = ParkingStackRules.create_base_name(bay, stack, row_code)

                    spots.append(
                        ParkingSpot(
                            name=canonical_base_name,
                            bay=bay,
                            stack_number=stack,
                            row_code=row_code,
                            max_tier=config.default_max_tier,
                            is_active=True,
                            is_reefer_equipped=is_reefer,
                            is_hazmat_approved=is_hazmat,
                            is_oog_approved=bay.upper() in ("O", "OOG"),
                            supports_45ft=bay.upper() in config.runtime.allowed_45ft_bays,
                            is_customs_exam_zone=bay.upper() in ("EX", "EXAM", "CUSTOMS") or name.upper().startswith("EX-"),
                            center=center,
                            boundary=boundary
                        )
                    )
                except Exception as e:
                    # Skip unparseable rows
                    continue

        return spots

    def _parse_spot_nomenclature(self, raw_name: str) -> Tuple[str, int, str]:
        """
        Extracts (Bay, Stack, RowCode).
        Handles patterns like:
        - 'B-25-F-1' -> ('B', 25, 'F')
        - 'B-25-F'   -> ('B', 25, 'F')
        - 'A-1-A'    -> ('A', 1, 'A')
        - 'C-12 6'   -> ('C', 11, 'A') normalized
        """
        clean = raw_name.strip().upper()
        if "-" in clean:
            parts = clean.split("-")
            if len(parts) >= 3:
                bay = parts[0].strip()
                stack = int(parts[1].strip())
                row = parts[2].strip()
                # Row might have tier appended e.g. "F" or "F 1"
                row_code = row.split()[0]
                return (bay, stack, row_code)

        # Fallback space separated: e.g. "C 1 1"
        parts = clean.split()
        if len(parts) >= 2:
            bay = parts[0]
            stack = int(parts[1]) if parts[1].isdigit() else 1
            if stack % 2 == 0:
                stack += 1
            row_code = parts[2] if len(parts) >= 3 else "A"
            return (bay, stack, row_code)

        raise ValueError(f"Cannot parse parking spot name: {raw_name}")

    def load_seed_inventory(self, spots: List[ParkingSpot]) -> List[ContainerPlacement]:
        """
        Creates realistic active container placements in the yard for immediate
        simulation and testing of all scenarios:
        - 20FT container at tier 1
        - 40FT container at tier 1 (occupying physical pair)
        - 40FT container at tier 2 (supported by underlying containers)
        - Buried container test cases for cascade reshuffle testing
        """
        placements: List[ContainerPlacement] = []
        now = datetime.now(timezone.utc)

        # Find spots in Bay B
        b_spots = [s for s in spots if s.bay.upper() == "B"]
        if not b_spots:
            b_spots = spots[:20]

        # 1. Place a 20FT container in Bay B, Stack 25, Row F, Tier 1: "B-25-F-1"
        s_b25f = next((s for s in b_spots if s.stack_number == 25 and s.row_code.upper() == "F"), None)
        if s_b25f:
            p1 = ContainerPlacement(
                container_number="MSCU2001001",
                size=ContainerSize.FT20,
                bay=s_b25f.bay,
                logical_stack=s_b25f.stack_number,
                row_code=s_b25f.row_code,
                tier=1,
                parking_location="B-25-F-1",
                weight_kg=18500.0,
                cargo_type=CargoType.DRY,
                etd=now + timedelta(hours=48),
                center_point=s_b25f.center,
                cells=[
                    PlacementCell(
                        placement_id="",
                        parking_spot_id=s_b25f.id,
                        tier=1
                    )
                ]
            )
            for c in p1.cells:
                c.placement_id = p1.id
            placements.append(p1)

        # 2. Place a 20FT container in Bay B, Stack 23, Row F, Tier 1: "B-23-F-1"
        s_b23f = next((s for s in b_spots if s.stack_number == 23 and s.row_code.upper() == "F"), None)
        if s_b23f:
            p2 = ContainerPlacement(
                container_number="MAEU2002002",
                size=ContainerSize.FT20,
                bay=s_b23f.bay,
                logical_stack=s_b23f.stack_number,
                row_code=s_b23f.row_code,
                tier=1,
                parking_location="B-23-F-1",
                weight_kg=19000.0,
                cargo_type=CargoType.DRY,
                etd=now + timedelta(hours=72),
                center_point=s_b23f.center,
                cells=[
                    PlacementCell(
                        placement_id="",
                        parking_spot_id=s_b23f.id,
                        tier=1
                    )
                ]
            )
            for c in p2.cells:
                c.placement_id = p2.id
            placements.append(p2)

        # 3. Place a 40FT container in Bay B, Logical Stack 22 (spanning physical 21 & 23), Tier 2: "B-22-F-2"
        # Wait: physical 21 & 23 form logical 22!
        s_b21f = next((s for s in b_spots if s.stack_number == 21 and s.row_code.upper() == "F"), None)
        if s_b21f and s_b23f:
            # First place ground support on s_b21f at tier 1
            p_under = ContainerPlacement(
                container_number="CMAU2003003",
                size=ContainerSize.FT20,
                bay=s_b21f.bay,
                logical_stack=s_b21f.stack_number,
                row_code=s_b21f.row_code,
                tier=1,
                parking_location="B-21-F-1",
                weight_kg=22000.0,
                cargo_type=CargoType.DRY,
                etd=now + timedelta(hours=96),
                center_point=s_b21f.center,
                cells=[PlacementCell(placement_id="", parking_spot_id=s_b21f.id, tier=1)]
            )
            for c in p_under.cells:
                c.placement_id = p_under.id
            placements.append(p_under)

            # Now 40FT on Tier 2 spanning 21 & 23: "B-22-F-2"
            mid_lat = (s_b21f.center.lat + s_b23f.center.lat) / 2.0
            mid_lon = (s_b21f.center.lon + s_b23f.center.lon) / 2.0
            p_40ft = ContainerPlacement(
                container_number="MEDU4004004",
                size=ContainerSize.FT40,
                bay=s_b21f.bay,
                logical_stack=22,
                row_code=s_b21f.row_code,
                tier=2,
                parking_location="B-22-F-2",
                weight_kg=20000.0,
                cargo_type=CargoType.DRY,
                etd=now + timedelta(hours=12),  # Departs soon!
                center_point=Coordinate(lat=mid_lat, lon=mid_lon),
                cells=[
                    PlacementCell(placement_id="", parking_spot_id=s_b21f.id, tier=2),
                    PlacementCell(placement_id="", parking_spot_id=s_b23f.id, tier=2)
                ]
            )
            for c in p_40ft.cells:
                c.placement_id = p_40ft.id
            placements.append(p_40ft)

        return placements

    def load_seed_reach_stackers(self) -> List[ReachStacker]:
        """
        Seed Reach Stacker fleet for offline development and simulation:
        - RS-01: Kalmar Gloria RS #1 (Gate Inbound Buffer), FREE, FT20 & FT40
        - RS-02: Sany SRSC45H RS #2 (Central Bay B), FREE, FT20 & FT40
        - RS-03: Konecranes SMV 4531 RS #3 (North Bay A), FREE, FT20 & FT40
        - RS-04: Linde Heavy H45 RS #4 (West Rail & Housekeeping), BUSY, FT20 & FT40
        """
        from engine.models import ReachStacker, EquipmentStatus

        return [
            ReachStacker(
                equipment_id="RS-01",
                name="Kalmar Gloria RS #1 (Gate Inbound Buffer)",
                status=EquipmentStatus.FREE,
                spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
                current_spreader_mode=ContainerSize.FT40,
                current_coordinate=Coordinate(lat=18.90385, lon=73.04670),
                assigned_bay="GATE",
                fuel_percent=100.0,
            ),
            ReachStacker(
                equipment_id="RS-02",
                name="Sany SRSC45H RS #2 (Central Bay B)",
                status=EquipmentStatus.FREE,
                spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
                current_spreader_mode=ContainerSize.FT20,
                current_coordinate=Coordinate(lat=18.90315, lon=73.04690),
                assigned_bay="BAY-B",
                fuel_percent=85.0,
            ),
            ReachStacker(
                equipment_id="RS-03",
                name="Konecranes SMV 4531 RS #3 (North Bay A)",
                status=EquipmentStatus.FREE,
                spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
                current_spreader_mode=ContainerSize.FT40,
                current_coordinate=Coordinate(lat=18.90350, lon=73.04720),
                assigned_bay="BAY-A",
                fuel_percent=90.0,
            ),
            ReachStacker(
                equipment_id="RS-04",
                name="Linde Heavy H45 RS #4 (West Rail & Housekeeping)",
                status=EquipmentStatus.BUSY,
                spreader_capabilities=[ContainerSize.FT20, ContainerSize.FT40],
                current_spreader_mode=ContainerSize.FT20,
                current_coordinate=Coordinate(lat=18.90280, lon=73.04635),
                assigned_bay="BAY-E",
                fuel_percent=60.0,
            ),
        ]

    # ------------------------------------------------------------------
    # Production PostgreSQL readers
    # ------------------------------------------------------------------
    def _get_pool(self, is_parking: bool):
        from psycopg2 import pool
        with self._pool_lock:
            target = self._parking_pool if is_parking else self._db_pool
            if target is not None:
                return target
            c = config.parking_db if is_parking else config.db
            app_name = "cfs-parking-ai-parking-reader" if is_parking else "cfs-parking-ai-reader"
            created = pool.ThreadedConnectionPool(
                1,
                max(2, getattr(config.gate_db, "max_pool_size", 4)),
                host=c.host,
                port=c.port,
                dbname=c.dbname,
                user=c.user,
                password=c.password,
                sslmode=c.sslmode,
                connect_timeout=c.connect_timeout_seconds,
                application_name=app_name,
            )
            if is_parking:
                self._parking_pool = created
            else:
                self._db_pool = created
            return created

    def close(self) -> None:
        with self._pool_lock:
            for p in (self._db_pool, self._parking_pool):
                if p is not None:
                    try:
                        p.closeall()
                    except Exception:
                        pass
            self._db_pool = None
            self._parking_pool = None
            self._table_exists_cache.clear()
            self._columns_cache.clear()

    @contextmanager
    def _db_connect(self):
        """Borrow a pooled read connection to the authoritative YardOps DB."""
        if not config.db.configured:
            raise RuntimeError("CFS YardOps database credentials are not configured")
        p = self._get_pool(is_parking=False)
        conn = p.getconn()
        try:
            yield conn
            conn.rollback()
        except Exception:
            conn.rollback()
            raise
        finally:
            p.putconn(conn)

    @contextmanager
    def _parking_db_connect(self):
        """Borrow a pooled read connection for parking geometry."""
        c = config.parking_db
        if not c.configured:
            raise RuntimeError("Parking geometry database credentials are not configured")
        p = self._get_pool(is_parking=True)
        conn = p.getconn()
        try:
            yield conn
            conn.rollback()
        except Exception:
            conn.rollback()
            raise
        finally:
            p.putconn(conn)

    def _table_exists(self, cur, table_name: str) -> bool:
        cached = self._table_exists_cache.get(table_name)
        if cached is not None:
            return cached
        cur.execute("SELECT to_regclass(%s)", (f"public.{table_name}",))
        exists = cur.fetchone()[0] is not None
        with self._pool_lock:
            self._table_exists_cache[table_name] = exists
        return exists

    def _columns(self, cur, table_name: str) -> set[str]:
        cached = self._columns_cache.get(table_name)
        if cached is not None:
            return cached
        cur.execute(
            "SELECT column_name FROM information_schema.columns WHERE table_schema='public' AND table_name=%s",
            (table_name,),
        )
        cols = {r[0] for r in cur.fetchall()}
        with self._pool_lock:
            self._columns_cache[table_name] = cols
        return cols

    def _scope_filter(self, cols: set[str]) -> tuple[str, list[str]]:
        """Return tenant/site WHERE fragments and parameters for direct DB reads."""
        if not config.tenant.configured:
            if config.runtime.environment.strip().lower() == "production":
                raise RuntimeError("CFS_CLIENT_ID and CFS_SITE_ID are required for production direct DB reads")
            return "", []
        if not {"client_id", "site_id"}.issubset(cols):
            if config.runtime.environment.strip().lower() == "production":
                raise RuntimeError("Direct DB source must expose client_id and site_id for production tenant isolation")
            return "", []
        return "client_id=%s AND site_id=%s", [config.tenant.client_id, config.tenant.site_id]

    def load_parking_spots_from_postgres(self) -> List[ParkingSpot]:
        """Load physical parking footprints from the YardOps PostgreSQL database.

        Supports both the existing SmartYard ``parking_spots`` table and the
        standalone AI schema's ``yard_parking_spots`` table.
        """
        spots: List[ParkingSpot] = []
        with self._parking_db_connect() as conn:
            with conn.cursor() as cur:
                if self._table_exists(cur, "parking_spots"):
                    cols = self._columns(cur, "parking_spots")
                    name_col = "code" if "code" in cols else "name"
                    bay_col = "bay_code" if "bay_code" in cols else "bay"
                    row_col = "row_code" if "row_code" in cols else "row"
                    stack_col = "stack_number"
                    max_tier_col = "max_tier"
                    active_expr = "is_active" if "is_active" in cols else "TRUE"
                    reefer_expr = "is_reefer_equipped" if "is_reefer_equipped" in cols else "FALSE"
                    hazmat_expr = "is_hazmat_approved" if "is_hazmat_approved" in cols else "FALSE"
                    if "centroid" in cols:
                        lat_expr = "ST_Y(centroid::geometry)"
                        lon_expr = "ST_X(centroid::geometry)"
                    elif "center" in cols:
                        # Current CFS.YardOps schema stores the surveyed point as `center`.
                        lat_expr = "ST_Y(center::geometry)"
                        lon_expr = "ST_X(center::geometry)"
                    elif {"latitude_center", "longitude_center"}.issubset(cols):
                        lat_expr, lon_expr = "latitude_center", "longitude_center"
                    else:
                        raise RuntimeError("parking_spots table has no supported center/centroid columns")
                    if "polygon" in cols:
                        polygon_expr = "ST_AsGeoJSON(polygon::geometry)"
                    elif "boundary" in cols:
                        polygon_expr = "ST_AsGeoJSON(boundary::geometry)"
                    else:
                        polygon_expr = "NULL"
                    scope_sql, scope_params = self._scope_filter(cols)
                    where_parts = [active_expr]
                    if scope_sql:
                        where_parts.append(scope_sql)
                    query = f"""
                        SELECT id::text, {name_col}, {bay_col}, {stack_col}, {row_col}, {max_tier_col},
                               {active_expr}, {reefer_expr}, {hazmat_expr},
                               {lat_expr}, {lon_expr}, {polygon_expr}
                        FROM parking_spots
                        WHERE {' AND '.join(where_parts)}
                    """
                    cur.execute(query, scope_params)
                elif self._table_exists(cur, "yard_parking_spots"):
                    cols = self._columns(cur, "yard_parking_spots")
                    scope_sql, scope_params = self._scope_filter(cols)
                    where = "is_active" + (f" AND {scope_sql}" if scope_sql else "")
                    cur.execute(
                        f"""
                        SELECT id::text, name, bay, stack_number, row_code, max_tier,
                               is_active, is_reefer_equipped, is_hazmat_approved,
                               latitude_center, longitude_center,
                               CASE WHEN geom IS NULL THEN NULL ELSE ST_AsGeoJSON(geom) END
                        FROM yard_parking_spots WHERE {where}
                        """,
                        scope_params,
                    )
                else:
                    raise RuntimeError(f"No supported parking spot table found in {config.parking_db.dbname}")

                spot_rows = cur.fetchall()

                # Query active container count per spot from placement_cells if available
                active_counts = {}
                cur.execute("SAVEPOINT sp_placement_cells_count")
                try:
                    has_placement_cells = self._table_exists(cur, "placement_cells")
                    if has_placement_cells:
                        cur.execute(
                            "SELECT parking_spot_id::text, COUNT(*) FROM placement_cells WHERE released_at IS NULL GROUP BY parking_spot_id"
                        )
                        for sid, cnt in cur.fetchall():
                            active_counts[str(sid)] = int(cnt)
                    cur.execute("RELEASE SAVEPOINT sp_placement_cells_count")
                except Exception as ex:
                    cur.execute("ROLLBACK TO SAVEPOINT sp_placement_cells_count")
                    cur.execute("RELEASE SAVEPOINT sp_placement_cells_count")
                    logger.debug("Could not query placement_cells active counts: %s", ex)
                    has_placement_cells = False

                # If yard_tasks table exists and has 0 active drop/rehandle tasks (data cleared from DB of task),
                # ensure orphaned placement_cells rows do not report false positive active_containers > 0!
                if active_counts:
                    cur.execute("SAVEPOINT sp_yard_tasks_active_check")
                    try:
                        if self._table_exists(cur, "yard_tasks"):
                            task_cols = self._columns(cur, "yard_tasks")
                            task_scope_sql, task_scope_params = self._scope_filter(task_cols)
                            task_where = f" AND {task_scope_sql}" if task_scope_sql else ""
                            cur.execute(f"""
                                SELECT COUNT(*) FROM yard_tasks
                                WHERE is_deleted = false
                                  AND UPPER(COALESCE(status, '')) IN ('COMPLETED', 'IN_PROGRESS', 'ARRIVED_AT_DROPOFF', 'ARRIVED_AT_PICKUP')
                                  AND UPPER(COALESCE(type, '')) IN ('DROP', 'REHANDLE')
                                  {task_where}
                            """, task_scope_params)
                            row = cur.fetchone()
                            active_task_cnt = row[0] if row else 0
                            if active_task_cnt == 0:
                                logger.info("yard_tasks has 0 active drop/rehandle tasks; zeroing out placement_cells active counts")
                                active_counts = {}
                        cur.execute("RELEASE SAVEPOINT sp_yard_tasks_active_check")
                    except Exception as ex:
                        cur.execute("ROLLBACK TO SAVEPOINT sp_yard_tasks_active_check")
                        cur.execute("RELEASE SAVEPOINT sp_yard_tasks_active_check")
                        logger.debug("Could not verify yard_tasks count against active_counts: %s", ex)

                import json
                for row in spot_rows:
                    (
                        spot_id, name, bay, stack_num, row_code, max_tier,
                        is_active, is_reefer, is_hazmat, lat, lon, polygon_json,
                    ) = row
                    if lat is None or lon is None:
                        continue
                    boundary = []
                    if polygon_json:
                        try:
                            geom = json.loads(polygon_json)
                            ring = (geom.get("coordinates") or [[]])[0]
                            boundary = [Coordinate(lat=float(y), lon=float(x)) for x, y, *_ in ring[:-1] or ring]
                        except Exception:
                            boundary = []
                    spots.append(
                        ParkingSpot(
                            id=str(spot_id),
                            name=str(name),
                            bay=str(bay).upper(),
                            stack_number=int(stack_num),
                            row_code=str(row_code).upper(),
                            max_tier=int(max_tier or config.default_max_tier),
                            is_active=bool(is_active),
                            is_reefer_equipped=bool(is_reefer),
                            is_hazmat_approved=bool(is_hazmat),
                            is_oog_approved=str(bay).upper() in ("O", "OOG"),
                            supports_45ft=str(bay).upper() in config.runtime.allowed_45ft_bays,
                            is_customs_exam_zone=str(bay).upper() in ("EX", "EXAM", "CUSTOMS") or str(name).upper().startswith("EX-"),
                            active_containers=active_counts.get(str(spot_id), 0) if has_placement_cells else None,
                            center=Coordinate(lat=float(lat), lon=float(lon)),
                            boundary=boundary,
                        )
                    )
        if not spots:
            raise RuntimeError(f"Parking database {config.parking_db.dbname} returned zero active parking spots")

        # Optional AI policy overlay supplies production-only safety metadata
        # without changing the existing parking_spots table owned by YardOps.
        # In stateless DEV mode the overlay is explicitly disabled and the
        # read-only runtime account should not require access to AI-owned tables.
        if config.runtime.require_parking_policy:
            try:
                with self._db_connect() as conn:
                    with conn.cursor() as cur:
                        if self._table_exists(cur, "cfs_ai_parking_spot_policy"):
                            cur.execute(
                                """
                                SELECT parking_spot_id,is_reefer_equipped,is_hazmat_approved,is_oog_approved,
                                       supports_45ft,is_customs_exam_zone,allowed_line_operators,route_accessible,
                                       sensor_online,is_blocked,ground_bearing_ok,fire_lane_clear,
                                       max_container_weight_kg,updated_at
                                FROM cfs_ai_parking_spot_policy
                                WHERE client_id=%s AND site_id=%s
                                """,
                                (config.tenant.client_id, config.tenant.site_id),
                            )
                            by_id = {str(x.id): x for x in spots}
                            for row in cur.fetchall():
                                (sid, reefer, hazmat, oog, ft45, exam, lines, route, sensor, blocked,
                                 bearing, fire_lane, max_weight, updated_at) = row
                                sp = by_id.get(str(sid))
                                if not sp:
                                    continue
                                if reefer is not None:
                                    sp.is_reefer_equipped = bool(reefer)
                                if hazmat is not None:
                                    sp.is_hazmat_approved = bool(hazmat)
                                sp.is_oog_approved = bool(oog)
                                sp.supports_45ft = bool(ft45)
                                sp.is_customs_exam_zone = bool(exam)
                                sp.allowed_line_operators = list(lines or [])
                                sp.route_accessible = bool(route)
                                sp.sensor_online = bool(sensor)
                                sp.is_blocked = bool(blocked)
                                sp.ground_bearing_ok = bool(bearing)
                                sp.fire_lane_clear = bool(fire_lane)
                                sp.max_container_weight_kg = float(max_weight or 45000)
                                sp.policy_verified = True
            except Exception as exc:
                logger.warning("Unable to apply cfs_ai_parking_spot_policy overlay: %s", exc)
        return spots

    @staticmethod
    def _resolve_location_cells(
        destination: str,
        container_size: ContainerSize,
        by_key: Dict[Tuple[str, str, int], ParkingSpot],
    ) -> Optional[Tuple[str, int, str, int, List[PlacementCell]]]:
        """Parse a canonical location string and resolve its physical ground cells."""
        try:
            t_bay, t_stack, t_row, t_tier = ParkingStackRules.parse_location_name(destination)
        except Exception:
            return None

        t_cells: List[PlacementCell] = []
        if container_size == ContainerSize.FT20:
            s = by_key.get((t_bay.upper(), t_row.upper(), t_stack))
            if s:
                t_cells.append(PlacementCell(placement_id="", parking_spot_id=s.id, tier=t_tier))
        else:
            if ParkingStackRules.is_valid_40ft_logical_stack(t_stack):
                p_stacks = list(ParkingStackRules.get_40ft_physical_stacks(t_stack))
            elif ParkingStackRules.is_valid_physical_20ft_stack(t_stack):
                log_stack = ParkingStackRules.get_40ft_logical_stack(t_stack)
                p_stacks = list(ParkingStackRules.get_40ft_physical_stacks(log_stack))
            else:
                p_stacks = list(ParkingStackRules.get_40ft_physical_stacks(t_stack))
            for ps in p_stacks:
                s = by_key.get((t_bay.upper(), t_row.upper(), ps))
                if s:
                    t_cells.append(PlacementCell(placement_id="", parking_spot_id=s.id, tier=t_tier))

        expected_count = 1 if container_size == ContainerSize.FT20 else 2
        if len(t_cells) != expected_count:
            return None
        return (t_bay.upper(), t_stack, t_row.upper(), t_tier, t_cells)

    def load_open_task_reservations_from_postgres(self, spots: List[ParkingSpot]) -> List[SlotReservation]:
        """Load all open yard_tasks with assigned yard destinations as SlotReservations."""
        by_key = {(s.bay.upper(), s.row_code.upper(), s.stack_number): s for s in spots}
        reservations: List[SlotReservation] = []
        with self._db_connect() as conn:
            with conn.cursor() as cur:
                if not self._table_exists(cur, "yard_tasks"):
                    return reservations
                task_cols = self._columns(cur, "yard_tasks")
                scope_sql, scope_params = self._scope_filter(task_cols)
                where_scope = f" AND {scope_sql}" if scope_sql else ""
                cur.execute(
                    f"""
                    SELECT id::text, container_no, container_size, destination, updated_at
                    FROM yard_tasks
                    WHERE is_deleted = false
                      AND UPPER(COALESCE(status, '')) NOT IN (
                          'COMPLETED', 'COMPLETE', 'CANCELLED', 'CANCELED', 'FAILED', 'REJECTED'
                      )
                      AND destination IS NOT NULL
                      AND TRIM(destination) <> ''
                      AND UPPER(TRIM(destination)) NOT IN ('GATE', 'UNKNOWN', 'UNASSIGNED')
                      {where_scope}
                    ORDER BY updated_at DESC
                    """,
                    scope_params,
                )
                seen_cell_keys = set()
                now = datetime.now(timezone.utc)
                for task_id, cno, csize, dest, updated_at in cur.fetchall():
                    cno_norm = str(cno or "").strip().upper()
                    if not cno_norm:
                        continue
                    try:
                        c_sz = ContainerSize.from_input(csize or "40FT")
                    except Exception:
                        c_sz = ContainerSize.FT40
                    resolved = self._resolve_location_cells(dest, c_sz, by_key)
                    if not resolved:
                        continue
                    _, _, _, t_tier, t_cells = resolved
                    spot_ids = [c.parking_spot_id for c in t_cells]
                    dedup_key = (tuple(sorted(spot_ids)), t_tier)
                    if dedup_key in seen_cell_keys:
                        continue
                    seen_cell_keys.add(dedup_key)
                    reservations.append(
                        SlotReservation(
                            reservation_id=f"db-task-{task_id or cno_norm}",
                            recommendation_id=cno_norm,
                            parking_location=str(dest).strip(),
                            tier=t_tier,
                            physical_spot_ids=spot_ids,
                            container_number=cno_norm,
                            size=c_sz,
                            created_at=updated_at or now,
                            expires_at=now + timedelta(days=7),
                        )
                    )
        return reservations

    def load_active_inventory_from_postgres(self, spots: List[ParkingSpot]) -> List[ContainerPlacement]:
        """Load current inventory from the standardized AI source view or legacy table."""
        by_id = {str(s.id): s for s in spots}
        by_key = {(s.bay.upper(), s.row_code.upper(), s.stack_number): s for s in spots}
        placements: List[ContainerPlacement] = []
        with self._db_connect() as conn:
            with conn.cursor() as cur:
                source = None
                if self._table_exists(cur, "cfs_ai_inventory_source"):
                    source = "cfs_ai_inventory_source"
                elif self._table_exists(cur, "yard_container_inventory"):
                    source = "yard_container_inventory"

                has_yard_tasks = self._table_exists(cur, "yard_tasks")
                if not source and not has_yard_tasks:
                    raise RuntimeError("No cfs_ai_inventory_source, yard_container_inventory, or yard_tasks table is available")

                inventory_rows = []
                authoritative_cells = {}
                has_mapping = False
                if source:
                    cols = self._columns(cur, source)
                    scope_sql, scope_params = self._scope_filter(cols)
                    where = f" WHERE {scope_sql}" if scope_sql else ""
                    cur.execute(f"""
                        SELECT container_number,size_ft,cargo_type,gross_weight_kg,hold_type,etd_timestamp,
                               parking_location,bay,logical_stack,row_code,tier,placed_at
                        FROM {source}{where}
                    """, scope_params)
                    inventory_rows = cur.fetchall()

                    if self._table_exists(cur, "cfs_ai_inventory_cells_source"):
                        cell_cols = self._columns(cur, "cfs_ai_inventory_cells_source")
                        cell_scope_sql, cell_scope_params = self._scope_filter(cell_cols)
                        cell_where = f" WHERE {cell_scope_sql}" if cell_scope_sql else ""
                        cur.execute(f"""
                            SELECT container_number,parking_spot_id::text,tier
                            FROM cfs_ai_inventory_cells_source{cell_where}
                        """, cell_scope_params)
                        for cell_container, spot_id, cell_tier in cur.fetchall():
                            key = str(cell_container or "").upper()
                            authoritative_cells.setdefault(key, []).append(
                                PlacementCell(placement_id="", parking_spot_id=str(spot_id), tier=int(cell_tier))
                            )

                    has_mapping = source == "yard_container_inventory" and self._table_exists(cur, "yard_inventory_cell_mapping")
                for r in inventory_rows:
                    (container_number, size_ft, cargo_type, weight, hold_type, etd,
                     location, bay, logical_stack, row_code, tier, placed_at) = r
                    try:
                        c_size = ContainerSize.from_input(size_ft)
                    except ValueError:
                        logger.warning("Skipping inventory container %s with unsupported size %s", container_number, size_ft)
                        continue
                    cells = []

                    # Primary source: authoritative physical cells maintained by
                    # YardOps.  Ignore released/removed cells in the DB view and
                    # reject unknown spot ids rather than silently publishing
                    # incomplete occupancy.
                    mapped = authoritative_cells.get(str(container_number or "").upper(), [])
                    if mapped:
                        cells = [c for c in mapped if c.parking_spot_id in by_id]
                        if len(cells) != len(mapped):
                            raise RuntimeError(
                                f"Inventory container {container_number} has authoritative cell mapping "
                                "to a parking spot that is not present in the active parking master"
                            )

                    # Legacy integration table support.
                    if not cells and has_mapping:
                        cur.execute(
                            "SELECT parking_spot_id::text, tier FROM yard_inventory_cell_mapping WHERE container_number=%s",
                            (container_number,),
                        )
                        for spot_id, cell_tier in cur.fetchall():
                            if str(spot_id) in by_id:
                                cells.append(PlacementCell(placement_id="", parking_spot_id=str(spot_id), tier=int(cell_tier)))
                    if not cells:
                        loc_upper = str(location or "").strip().upper()
                        if (
                            not loc_upper
                            or loc_upper in {"UNKNOWN", "GATE", "UNASSIGNED"}
                            or not bay
                            or not row_code
                            or logical_stack is None
                            or tier is None
                        ):
                            logger.warning(
                                "Skipping inventory container %s with unmappable location %r",
                                container_number,
                                location,
                            )
                            continue
                        if c_size == ContainerSize.FT20:
                            physical_stacks = [int(logical_stack)]
                        else:
                            raw_stack = int(logical_stack)
                            # Production convention uses canonical 40/45-ft logical
                            # stacks 2,6,10,... backed by odd physical pairs. Some
                            # legacy YardOps rows store the first odd physical stack
                            # (for example 25) in logical_stack_number. Normalize
                            # that representation before resolving occupancy.
                            if ParkingStackRules.is_valid_physical_20ft_stack(raw_stack):
                                canonical_logical = ParkingStackRules.get_40ft_logical_stack(raw_stack)
                                logger.warning(
                                    "Normalizing legacy %sFT inventory container %s logical stack %s to canonical stack %s",
                                    int(c_size.value), container_number, raw_stack, canonical_logical,
                                )
                                physical_stacks = list(ParkingStackRules.get_40ft_physical_stacks(canonical_logical))
                            else:
                                physical_stacks = list(ParkingStackRules.get_40ft_physical_stacks(raw_stack))
                        for ps in physical_stacks:
                            spot = by_key.get((str(bay).upper(), str(row_code).upper(), ps))
                            if spot:
                                cells.append(PlacementCell(placement_id="", parking_spot_id=spot.id, tier=int(tier)))

                    # If all mapped physical spots report active_containers == 0,
                    # the spot is physically vacant in the live yard master. Do not resurrect ghost container!
                    if cells and all(by_id.get(c.parking_spot_id) and by_id[c.parking_spot_id].active_containers == 0 for c in cells):
                        logger.info("Skipping DB inventory placement for %s at %s because spot reports active_containers == 0", container_number, location)
                        continue

                    # Never publish inventory that cannot be translated into the
                    # physical-cell occupancy model used by the decision engine.
                    # Treating an unmapped live container as "zero occupied cells"
                    # could cause the same slot to be recommended again.
                    expected_cells = 1 if c_size == ContainerSize.FT20 else 2
                    unique_cells = {(c.parking_spot_id, int(c.tier)) for c in cells}
                    if len(cells) != expected_cells or len(unique_cells) != expected_cells:
                        raise RuntimeError(
                            f"Inventory container {container_number} at {location} could not be mapped "
                            f"to exactly {expected_cells} physical cell(s); got {len(unique_cells)}"
                        )
                    if any(int(c.tier) != int(tier) for c in cells):
                        raise RuntimeError(
                            f"Inventory container {container_number} has inconsistent tier mapping for {location}"
                        )
                    cargo_text = str(cargo_type or "DRY").upper()
                    cargo = CargoType(cargo_text) if cargo_text in CargoType._value2member_map_ else CargoType.DRY
                    hold_text = str(hold_type or "NONE").upper().replace("_HOLD", "")
                    hold = HoldType(hold_text) if hold_text in HoldType._value2member_map_ else HoldType.NONE
                    center = None
                    if cells and cells[0].parking_spot_id in by_id:
                        centers = [by_id[c.parking_spot_id].center for c in cells if c.parking_spot_id in by_id]
                        if centers:
                            center = Coordinate(lat=sum(x.lat for x in centers)/len(centers), lon=sum(x.lon for x in centers)/len(centers))
                    p = ContainerPlacement(
                        container_number=str(container_number).upper(), size=c_size, bay=str(bay).upper(),
                        logical_stack=int(logical_stack), row_code=str(row_code).upper(), tier=int(tier),
                        parking_location=str(location), weight_kg=float(weight or 0), cargo_type=cargo,
                        weight_verified=weight is not None and float(weight or 0) > 0,
                        cargo_verified=bool(cargo_type) and str(cargo_type).upper() in CargoType._value2member_map_,
                        hold_verified=hold_type is not None and str(hold_type).strip() != "",
                        hold_type=hold, etd=etd, center_point=center, placed_at=placed_at or datetime.now(timezone.utc),
                        cells=cells,
                    )
                    for c in p.cells:
                        c.placement_id = p.id
                    placements.append(p)

                # Also integrate active/completed tasks from yard_tasks (DROP, REHANDLE)
                # so that task destinations that are completed or in-progress are treated as occupied
                if self._table_exists(cur, "yard_tasks"):
                    existing_containers = {p.container_number for p in placements}
                    existing_occupied_cells = {(c.parking_spot_id, c.tier) for p in placements for c in p.cells}
                    task_cols = self._columns(cur, "yard_tasks")
                    task_scope_sql, task_scope_params = self._scope_filter(task_cols)
                    task_where = f" AND {task_scope_sql}" if task_scope_sql else ""
                    cur.execute(f"""
                        SELECT container_no, container_size, destination, updated_at
                        FROM yard_tasks
                        WHERE is_deleted = false
                          AND UPPER(COALESCE(status, '')) IN ('COMPLETED', 'IN_PROGRESS', 'IN_REVIEW', 'IN-REVIEW', 'ARRIVED_AT_DROPOFF', 'ARRIVED_AT_PICKUP')
                          AND destination IS NOT NULL AND TRIM(destination) <> '' AND UPPER(destination) <> 'GATE'
                          AND UPPER(COALESCE(type, '')) IN ('DROP', 'REHANDLE')
                          {task_where}
                        ORDER BY updated_at ASC
                    """, task_scope_params)
                    for t_cno, t_csize, t_dest, t_updated in cur.fetchall():
                        t_cno_norm = str(t_cno or "").strip().upper()
                        if not t_cno_norm or t_cno_norm in existing_containers:
                            continue
                        try:
                            c_sz = ContainerSize.from_input(t_csize or "40FT")
                        except Exception:
                            c_sz = ContainerSize.FT40

                        resolved = self._resolve_location_cells(t_dest, c_sz, by_key)
                        if resolved:
                            t_bay, t_stack, t_row, t_tier, t_cells = resolved
                            if any((c.parking_spot_id, c.tier) in existing_occupied_cells for c in t_cells):
                                continue
                            p = ContainerPlacement(
                                container_number=t_cno_norm, size=c_sz, bay=t_bay,
                                logical_stack=t_stack, row_code=t_row, tier=t_tier,
                                parking_location=str(t_dest), weight_kg=24000.0, cargo_type=CargoType.DRY,
                                weight_verified=True, cargo_verified=True, hold_verified=False,
                                hold_type=HoldType.NONE, etd=None, center_point=None,
                                placed_at=t_updated or datetime.now(timezone.utc),
                                cells=t_cells
                            )
                            for c in p.cells:
                                c.placement_id = p.id
                                existing_occupied_cells.add((c.parking_spot_id, c.tier))
                            existing_containers.add(t_cno_norm)
                            placements.append(p)
        return placements

    def load_reach_stackers_from_postgres(self):
        """Load only Reach Stackers with explicit capability and fresh GPS.

        The current YardOps contract is ``cfs_ai_stacker_source``. Equipment
        without a verified telemetry mapping, coordinates, capability flags, or
        sufficiently fresh telemetry is deliberately excluded from automatic
        assignment. Parking recommendations remain available without equipment.
        """
        from engine.models import ReachStacker, EquipmentStatus

        stackers = []
        now = datetime.now(timezone.utc)
        max_age = max(int(config.runtime.stacker_telemetry_max_age_seconds), 1)

        with self._db_connect() as conn:
            with conn.cursor() as cur:
                if self._table_exists(cur, "cfs_ai_stacker_source"):
                    source = "cfs_ai_stacker_source"
                    cols = self._columns(cur, source)
                    scope_sql, scope_params = self._scope_filter(cols)

                    current_contract = {
                        "equipment_id", "status", "supports_20ft", "supports_40ft",
                        "supports_45ft", "latitude", "longitude", "gps_timestamp"
                    }.issubset(cols)

                    if current_contract:
                        name_expr = "make_model" if "make_model" in cols else "equipment_id"
                        assigned_expr = "assigned_operator" if "assigned_operator" in cols else "NULL"
                        where = f" WHERE {scope_sql}" if scope_sql else ""
                        cur.execute(
                            f"""
                            SELECT equipment_id,{name_expr},status,{assigned_expr},
                                   supports_20ft,supports_40ft,supports_45ft,
                                   latitude,longitude,gps_timestamp
                            FROM {source}{where}
                            """,
                            scope_params,
                        )
                        rows = cur.fetchall()
                        for (sid, name, status_text, _assigned_operator, s20, s40, s45, lat, lon, gps_ts) in rows:
                            caps = []
                            if bool(s20): caps.append(ContainerSize.FT20)
                            if bool(s40): caps.append(ContainerSize.FT40)
                            if bool(s45): caps.append(ContainerSize.FT45)
                            if not caps or lat is None or lon is None or gps_ts is None:
                                continue

                            if gps_ts.tzinfo is None:
                                gps_ts = gps_ts.replace(tzinfo=timezone.utc)
                            if (now - gps_ts).total_seconds() > max_age:
                                logger.info(
                                    "Ignoring stacker %s because telemetry is stale (%ss > %ss)",
                                    sid, round((now - gps_ts).total_seconds()), max_age,
                                )
                                continue

                            st = str(status_text or "").strip().upper().replace("_", " ")
                            if st in {"ACTIVE", "IN SERVICE", "FREE", "AVAILABLE", "READY"}:
                                status_value = EquipmentStatus.FREE
                            elif st in {"BUSY", "ASSIGNED", "WORKING", "IN USE"}:
                                status_value = EquipmentStatus.BUSY
                            elif "MAINT" in st:
                                status_value = EquipmentStatus.MAINTENANCE
                            else:
                                status_value = EquipmentStatus.OFFLINE
                            if status_value == EquipmentStatus.OFFLINE:
                                continue

                            stackers.append(ReachStacker(
                                equipment_id=str(sid),
                                name=str(name or sid),
                                status=status_value,
                                spreader_capabilities=caps,
                                current_spreader_mode=caps[0],
                                current_coordinate=Coordinate(lat=float(lat), lon=float(lon)),
                                assigned_bay=None,
                                fuel_percent=100.0,
                            ))
                        return stackers

                    # Backward-compatible legacy view contract.
                    where = "status <> 'OFFLINE'" + (f" AND {scope_sql}" if scope_sql else "")
                    cur.execute(f"""
                        SELECT equipment_id,equipment_name,status,spreader_mode,spreader_capabilities,
                               current_latitude,current_longitude,assigned_bay,fuel_level_percent
                        FROM {source} WHERE {where}
                    """, scope_params)
                elif self._table_exists(cur, "stacker"):
                    source = "stacker"
                    cols = self._columns(cur, source)
                    scope_sql, scope_params = self._scope_filter(cols)
                    where = "status <> 'OFFLINE'" + (f" AND {scope_sql}" if scope_sql else "")
                    cur.execute(f"""
                        SELECT stacker_id,name,status,spreader_mode,spreader_capabilities,
                               current_latitude,current_longitude,assigned_bay,fuel_level_percent
                        FROM stacker WHERE {where}
                    """, scope_params)
                else:
                    raise RuntimeError("No cfs_ai_stacker_source view or stacker table is available")

                for r in cur.fetchall():
                    sid, name, status_text, spreader_mode, capabilities, lat, lon, bay, fuel = r
                    if lat is None or lon is None:
                        continue
                    status_value = EquipmentStatus(status_text) if status_text in EquipmentStatus._value2member_map_ else EquipmentStatus.FREE
                    caps = []
                    for x in capabilities or []:
                        try:
                            caps.append(ContainerSize.from_input(x))
                        except ValueError:
                            pass
                    if not caps:
                        continue
                    stackers.append(ReachStacker(
                        equipment_id=str(sid), name=str(name), status=status_value,
                        spreader_capabilities=caps,
                        current_spreader_mode=ContainerSize.from_input(spreader_mode),
                        current_coordinate=Coordinate(lat=float(lat), lon=float(lon)),
                        assigned_bay=bay, fuel_percent=float(fuel or 0),
                    ))
        return stackers

    def load_active_task_rules_from_postgres(self):
        """Load active task rules from cfs_yardops.task_rules table."""
        from engine.rule_evaluator import TaskRuleModel
        rules = []
        try:
            with self._parking_db_connect() as conn:
                with conn.cursor() as cur:
                    if not self._table_exists(cur, "task_rules"):
                        return []
                    cols = self._columns(cur, "task_rules")
                    scope_sql, scope_params = self._scope_filter(cols)
                    where_parts = ["(is_deleted IS FALSE OR is_deleted IS NULL)", "active IS TRUE"]
                    if scope_sql:
                        where_parts.append(scope_sql)
                    where_clause = " AND ".join(where_parts)
                    cur.execute(f"""
                        SELECT id, name, category, description,
                               container_types_json, container_sizes_json,
                               movement_categories_json, special_handling_json,
                               blocks_json, slots_json, parking_locations_json,
                               parking_locations_by_block_json, bay_name,
                               parking_location_name, ground_slots, priority,
                               active, is_deleted
                        FROM task_rules
                        WHERE {where_clause}
                    """, scope_params)
                    rows = cur.fetchall()
                    for r in rows:
                        row_dict = {
                            "id": r[0], "name": r[1], "category": r[2], "description": r[3],
                            "container_types_json": r[4], "container_sizes_json": r[5],
                            "movement_categories_json": r[6], "special_handling_json": r[7],
                            "blocks_json": r[8], "slots_json": r[9], "parking_locations_json": r[10],
                            "parking_locations_by_block_json": r[11], "bay_name": r[12],
                            "parking_location_name": r[13], "ground_slots": r[14], "priority": r[15],
                            "active": r[16], "is_deleted": r[17]
                        }
                        rules.append(TaskRuleModel.from_db_row(row_dict))
        except Exception as exc:
            logger.warning("Could not load task_rules from postgres: %s", exc)
        return rules


