# CFS.ParkingAI 3.1.2 Validation Report

Stateless production-integration build for the current SmartYard Gate/YardOps schema.

Validated in release preparation:
- 55/55 regression tests pass.
- Python compilation passes for modified modules.
- Kubernetes YAML parses successfully.
- FastAPI liveness smoke test returns 200 and version 3.1.2.
- Generated OpenAPI contains the stateless recommendation/cascading surface and hides reservation/commit endpoints.
- Release secret scan found no pasted database password/private key material.

Schema adaptations included:
- YardOps `parking_spots.center` and `parking_spots.boundary` PostGIS columns.
- `cfs_ai_inventory_source` contract.
- `cfs_ai_stacker_source` contract created from `yard_equipment` + latest `yard_events` telemetry.
- Gate `cfs_ai_gate_container_source` contract.
- stale equipment telemetry excluded from automatic assignment.

Known deployment-data constraints:
- equipment assignment requires fresh telemetry within `STACKER_TELEMETRY_MAX_AGE_SECONDS` (default 120 seconds).
- production recommendation requires authoritative container weight/cargo/hold when the corresponding REQUIRE_* flags are enabled.
- DEV config disables the optional parking-policy overlay; production go-live should provide authoritative reefer/hazmat/OOG/45FT/route/fire-lane/bearing policy metadata in YardOps master data.


## v3.1.1 hotfix validation
- Optional parking-policy overlay is skipped when REQUIRE_PARKING_POLICY=false.
- Legacy 40/45-ft inventory rows that store the first odd physical stack are normalized to the canonical logical pair before occupancy validation.
- Incomplete physical pairs still fail closed.
- Regression suite: 55/55 passing.


## v3.1.2 occupancy contract
- Existing 40/45-ft placements prefer YardOps `placement_cells` through `cfs_ai_inventory_cells_source`.
- Legacy location reconstruction remains a fail-closed fallback only.
- No ParkingAI write permission is required.

- v3.1.2 requires SELECT on `cfs_ai_inventory_cells_source`; no direct access to `placement_cells` is required.
