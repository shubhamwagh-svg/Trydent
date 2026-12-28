"""Offline administration tool for the production parking-safety policy overlay.

This tool is intentionally NOT exposed as an HTTP endpoint. Operations can export
all surveyed spots to CSV, review/complete safety fields, then import the reviewed
file with an explicit confirmation flag.
"""
from __future__ import annotations

import argparse
import csv
import sys
from pathlib import Path
from typing import Dict, Iterable

from config import config
from db.repository import YardOpsRepository

BOOL_FIELDS = [
    "is_reefer_equipped",
    "is_hazmat_approved",
    "is_oog_approved",
    "supports_45ft",
    "is_customs_exam_zone",
    "route_accessible",
    "sensor_online",
    "is_blocked",
    "ground_bearing_ok",
    "fire_lane_clear",
]
FIELDNAMES = [
    "client_id", "site_id", "parking_spot_id", "spot_name", "bay", "row_code", "stack_number",
    *BOOL_FIELDS, "allowed_line_operators", "max_container_weight_kg",
]


def _parse_bool(value: str, field: str, row_no: int) -> bool:
    v = (value or "").strip().lower()
    if v in {"true", "1", "yes", "y"}:
        return True
    if v in {"false", "0", "no", "n"}:
        return False
    raise ValueError(f"Row {row_no}: {field} must be true/false and may not be blank")


def export_policy(path: Path) -> None:
    if not config.tenant.configured:
        raise RuntimeError("CFS_CLIENT_ID and CFS_SITE_ID are required")
    repo = YardOpsRepository()
    spots = repo.load_parking_spots_from_postgres()
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("w", newline="", encoding="utf-8") as f:
        writer = csv.DictWriter(f, fieldnames=FIELDNAMES)
        writer.writeheader()
        for s in spots:
            # Values known from the source are populated. Safety fields not
            # guaranteed by surveyed geometry are left blank for explicit review.
            writer.writerow({
                "client_id": config.tenant.client_id,
                "site_id": config.tenant.site_id,
                "parking_spot_id": s.id,
                "spot_name": s.name,
                "bay": s.bay,
                "row_code": s.row_code,
                "stack_number": s.stack_number,
                "is_reefer_equipped": str(bool(s.is_reefer_equipped)).lower(),
                "is_hazmat_approved": str(bool(s.is_hazmat_approved)).lower(),
                "is_oog_approved": "",
                "supports_45ft": "",
                "is_customs_exam_zone": "",
                "route_accessible": "",
                "sensor_online": "",
                "is_blocked": "",
                "ground_bearing_ok": "",
                "fire_lane_clear": "",
                "allowed_line_operators": "",
                "max_container_weight_kg": "",
            })
    print(f"Exported {len(spots)} surveyed spots to {path}")
    print("Complete every blank safety field with the site operations team before importing.")


def _validated_rows(path: Path) -> Iterable[Dict[str, object]]:
    with path.open("r", newline="", encoding="utf-8-sig") as f:
        reader = csv.DictReader(f)
        missing = [x for x in FIELDNAMES if x not in (reader.fieldnames or [])]
        if missing:
            raise ValueError(f"CSV is missing columns: {', '.join(missing)}")
        for row_no, row in enumerate(reader, start=2):
            if row["client_id"].strip() != config.tenant.client_id or row["site_id"].strip() != config.tenant.site_id:
                raise ValueError(f"Row {row_no}: client/site does not match configured deployment scope")
            if not row["parking_spot_id"].strip():
                raise ValueError(f"Row {row_no}: parking_spot_id is required")
            parsed: Dict[str, object] = dict(row)
            for field in BOOL_FIELDS:
                parsed[field] = _parse_bool(row[field], field, row_no)
            try:
                max_weight = float(row["max_container_weight_kg"])
            except Exception as exc:
                raise ValueError(f"Row {row_no}: max_container_weight_kg must be a number") from exc
            if max_weight <= 0 or max_weight > 100000:
                raise ValueError(f"Row {row_no}: max_container_weight_kg is outside the allowed review range")
            parsed["max_container_weight_kg"] = max_weight
            parsed["allowed_line_operators"] = [x.strip().upper() for x in row["allowed_line_operators"].split(",") if x.strip()]
            yield parsed


def import_policy(path: Path, confirm_reviewed: bool) -> None:
    if not confirm_reviewed:
        raise RuntimeError("Refusing import without --confirm-reviewed")
    if not config.db.configured or not config.tenant.configured:
        raise RuntimeError("CFS_DB_* plus CFS_CLIENT_ID/CFS_SITE_ID are required")
    rows = list(_validated_rows(path))
    if not rows:
        raise RuntimeError("Policy CSV contains no data rows")

    import psycopg2
    with psycopg2.connect(
        host=config.db.host, port=config.db.port, dbname=config.db.dbname,
        user=config.db.user, password=config.db.password, sslmode=config.db.sslmode,
        connect_timeout=config.db.connect_timeout_seconds,
        application_name="cfs-parking-ai-policy-admin",
    ) as conn:
        with conn.cursor() as cur:
            cur.execute("SELECT to_regclass('public.cfs_ai_parking_spot_policy')")
            if cur.fetchone()[0] is None:
                raise RuntimeError("cfs_ai_parking_spot_policy is missing; apply db/001_ai_decision_store.sql first")
            for r in rows:
                cur.execute(
                    """
                    INSERT INTO cfs_ai_parking_spot_policy
                    (client_id,site_id,parking_spot_id,is_reefer_equipped,is_hazmat_approved,is_oog_approved,
                     supports_45ft,is_customs_exam_zone,allowed_line_operators,route_accessible,sensor_online,
                     is_blocked,ground_bearing_ok,fire_lane_clear,max_container_weight_kg,updated_at)
                    VALUES (%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s,NOW())
                    ON CONFLICT (client_id,site_id,parking_spot_id) DO UPDATE SET
                      is_reefer_equipped=EXCLUDED.is_reefer_equipped,
                      is_hazmat_approved=EXCLUDED.is_hazmat_approved,
                      is_oog_approved=EXCLUDED.is_oog_approved,
                      supports_45ft=EXCLUDED.supports_45ft,
                      is_customs_exam_zone=EXCLUDED.is_customs_exam_zone,
                      allowed_line_operators=EXCLUDED.allowed_line_operators,
                      route_accessible=EXCLUDED.route_accessible,
                      sensor_online=EXCLUDED.sensor_online,
                      is_blocked=EXCLUDED.is_blocked,
                      ground_bearing_ok=EXCLUDED.ground_bearing_ok,
                      fire_lane_clear=EXCLUDED.fire_lane_clear,
                      max_container_weight_kg=EXCLUDED.max_container_weight_kg,
                      updated_at=NOW()
                    """,
                    (
                        r["client_id"], r["site_id"], r["parking_spot_id"],
                        r["is_reefer_equipped"], r["is_hazmat_approved"], r["is_oog_approved"],
                        r["supports_45ft"], r["is_customs_exam_zone"], r["allowed_line_operators"],
                        r["route_accessible"], r["sensor_online"], r["is_blocked"],
                        r["ground_bearing_ok"], r["fire_lane_clear"], r["max_container_weight_kg"],
                    ),
                )
        conn.commit()
    print(f"Imported/updated {len(rows)} reviewed parking-policy rows.")


def main() -> int:
    parser = argparse.ArgumentParser(description="CFS Parking AI safety-policy administration")
    sub = parser.add_subparsers(dest="command", required=True)
    exp = sub.add_parser("export", help="Export surveyed spots to a safety-review CSV")
    exp.add_argument("--out", default="parking_policy_review.csv")
    imp = sub.add_parser("import", help="Import an operations-reviewed safety-policy CSV")
    imp.add_argument("--file", required=True)
    imp.add_argument("--confirm-reviewed", action="store_true")
    args = parser.parse_args()
    if args.command == "export":
        export_policy(Path(args.out))
    else:
        import_policy(Path(args.file), args.confirm_reviewed)
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except Exception as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        raise SystemExit(2)
