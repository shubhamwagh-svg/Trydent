# CFS.ParkingAI 3.1.2

Stateless SmartYard parking/cascading decision service. Reads existing CFS.Gate and CFS.YardOps PostgreSQL data and returns recommendations. CFS.YardOps remains the authoritative owner of reservations, tasks and inventory mutations.

See `STATELESS_DEPLOYMENT.md` and `PRODUCTION_DEPLOYMENT_AZURE.md`.
# CFS.ParkingAI — SmartYard Parking Decision Service v3.0.1

Production-hardened Python/FastAPI microservice for **container parking recommendation, reach-stacker selection, and cascading/rehandle planning** in the CFS SmartYard platform.

The engine is deterministic and explainable rather than a black-box trained ML model. It applies physical yard rules and safety constraints first, then ranks feasible locations with an operational cost model.

## What the service does

For an inbound/drop/rehandle container it:

1. refreshes an authoritative parking/inventory snapshot;
2. resolves/validates size, gross weight, cargo classification and hold status;
3. builds legal 20FT, 40FT, or explicitly approved 45FT footprints;
4. rejects candidates failing H01–H22 hard constraints;
5. scores remaining candidates using travel, rehandle risk, departure accessibility, congestion, 40FT fragmentation, and energy;
6. assigns the nearest capable/free reach stacker when trustworthy equipment telemetry is available;
7. returns ranked candidates with `rank`, lower-is-better cost and a YardOps-friendly `ai_score` (higher is better);
8. persists the recommendation and supports atomic, renewable short-lived reservation locks in PostgreSQL.

For an outbound buried container it:

1. detects blockers above the target;
2. orders blockers top-down;
3. generates non-overlapping temporary buffer recommendations;
4. withholds automated blocker relocation when blocker weight/cargo/hold metadata is not authoritative;
5. persists per-blocker recommendations so YardOps can reserve them before creating `CASCADING` / `REHANDLE` tasks.

## Ownership boundary

**CFS.YardOps remains authoritative for inventory, tasks, placement commits, equipment and operational execution.**

Parking AI owns only:

- recommendations;
- temporary cell reservations;
- decision audit history;
- AI-specific parking safety-policy metadata.

Recommended flow:

```text
YardOps -> Parking AI /recommend
        <- recommendation_id + ranked candidates
YardOps -> Parking AI /reserve
        <- reservation_id
YardOps -> authoritative DROP/REHANDLE task + physical move/inventory transaction
YardOps -> Parking AI /commit (reservation_id + yardops_task_id)
           only after inventory confirms the reserved destination
```

If the YardOps transaction fails, call `/cancel` instead of `/commit`.

## Data sources in the current CFS architecture

```text
cfs_gate
  ├─ parking_spots                       surveyed geometry (read only)
  └─ cfs_ai_gate_container_source/visits container metadata (read only)

cfs_yardops
  ├─ cfs_ai_inventory_source             authoritative active inventory view
  ├─ cfs_ai_stacker_source               equipment/telemetry view
  ├─ cfs_ai_recommendations              AI-owned
  ├─ cfs_ai_reservations                 AI-owned
  ├─ cfs_ai_reservation_cells            AI-owned atomic cell locks
  ├─ cfs_ai_decision_audit               AI-owned
  └─ cfs_ai_parking_spot_policy          reviewed safety policy overlay

CFS.Admin
  └─ RS256 JWT/public key only; Parking AI does NOT read the Admin database
```

Production defaults to direct, read-only Gate/YardOps adapters. Existing Gate/YardOps APIs remain an optional compatibility fallback while source views are being introduced. Parking AI does not connect to the Admin or Integration databases: Admin is consumed through its signed JWT/public key, and Integration does not own parking decision facts.

## Production safety controls included

- PostgreSQL-backed recommendation/reservation/audit coordination.
- Cross-replica unique physical-cell locks.
- Idempotency keys for reservation retries.
- Client/site isolation on persisted state, direct DB reads and inbound authentication.
- CFS.Admin RS256 JWT verification using **public key only**.
- Internal `X-Service-Key` authentication for YardOps-to-AI calls.
- Mutating reservation/commit/cancel and integration-management endpoints require service-key or management permission.
- No source-code password/API-key defaults.
- Production disables CSV/demo inventory fallbacks.
- Atomic yard snapshot publication; failed refreshes cannot mix new geometry with stale inventory.
- Stale authoritative state fails readiness.
- Production fails readiness until every active parking spot has a reviewed safety-policy row.
- Production requires authoritative weight, cargo classification and hold status when not supplied explicitly.
- Unknown supporting weight rejects automated upper-tier placement.
- 45FT placement requires explicit 45FT capability.
- All H01–H22 constraints are executable.
- Cascading buffer candidates do not overlap earlier buffer footprints.
- Non-root, read-only container filesystem, seccomp, dropped Linux capabilities.
- Startup/readiness/liveness probes, HPA, preferred pod anti-affinity and optional PDB.
- Correlation IDs and decision audit records.
- Swagger/OpenAPI is disabled in the production ConfigMap; a generated OpenAPI file is packaged under `openapi/` for APIM import.

## Cost function

Lower is better:

```text
25% travel distance
30% rehandle / burial risk
15% departure accessibility
12% congestion
10% 40FT fragmentation
 8% energy
```

Therefore **nearest does not automatically mean best**.

## Main endpoints

| Endpoint | Purpose |
|---|---|
| `GET /health/live` | Process liveness |
| `GET /health/ready` | Authoritative-state + persistence readiness |
| `POST /api/v2/planning/locations/recommend` | Ranked parking recommendation |
| `POST /api/v2/planning/locations/reserve` | Atomic short-lived reservation |
| `POST /api/v2/planning/locations/renew` | Extend an active lock while the physical move is executing |
| `POST /api/v2/planning/locations/commit` | Close lock only after YardOps inventory confirms the destination |
| `POST /api/v2/planning/locations/cancel` | Release AI reservation |
| `POST /api/v2/planning/containers/pick` | Blocker detection + cascading plan |
| `POST /api/v2/planning/scenarios/analyze` | Scenario decision endpoint |
| `GET /api/v2/planning/yard/status` | Snapshot and policy coverage |
| `GET /api/v2/planning/yard/spots` | GeoJSON surveyed spots |
| `GET /api/v2/equipment/stackers` | Synchronized stacker state |
| `POST /api/v2/integration/sync/all` | Management-only forced refresh |

## Example recommendation request

```json
{
  "container_number": "MSCU1234567",
  "size": 40,
  "cargo_type": "DRY",
  "weight_kg": 22000,
  "hold_type": "NONE",
  "origin": { "lat": 18.90394102, "lon": 73.04664697 },
  "top_k": 3
}
```

## Local tests

```powershell
python -m pip install -r requirements.txt
python -m tests.run_all_tests
```

Offline demo mode:

```powershell
$env:APP_ENVIRONMENT="Development"
$env:AUTH_ENABLED="false"
$env:CFS_PERSISTENCE_ENABLED="false"
$env:SMARTYARD_API_SYNC_ENABLED="false"
$env:ALLOW_CSV_FALLBACK="true"
$env:ALLOW_SEED_INVENTORY="true"
$env:REQUIRE_PARKING_POLICY="false"
$env:ENABLE_DOCS="true"
uvicorn api.server:app --host 0.0.0.0 --port 8088
```

Open `http://localhost:8088/docs` only in Development.

## Deployment and integration

- `PRODUCTION_DEPLOYMENT_AZURE.md` — exact Azure/AKS/APIM steps for your current environment.
- `INTEGRATION_GUIDE.md` — recommend → reserve → YardOps commit/cancel and cascading integration.
- `db/002_source_views_template.sql` — stable source-view contracts to map to your actual Gate/YardOps tables.
- `tools/parking_policy_admin.py` — export/import operations-reviewed parking policy.
- `VALIDATION_REPORT.md` — what was validated offline and what must still be acceptance-tested against Azure/PostgreSQL.

## Important deployment note

The original uploaded project contained plaintext credentials. They are not retained in this package. **Rotate any credentials that were present in the original source before deployment.**


## v3.1.2 authoritative occupancy mapping
Existing YardOps placements now prefer `cfs_ai_inventory_cells_source`, backed by active `placement_cells`, for the physical footprint. Logical-location reconstruction is used only when no authoritative cell mapping exists.
