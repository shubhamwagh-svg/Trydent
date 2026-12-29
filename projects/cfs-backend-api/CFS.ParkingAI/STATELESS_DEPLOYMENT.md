# CFS.ParkingAI 3.1.2 - Stateless deployment

ParkingAI is a read-only decision service. CFS.YardOps remains the authoritative owner of reservation, task creation, and inventory mutation.

Runtime sources:
- `cfs_gate.public.cfs_ai_gate_container_source`
- `cfs_yardops.public.cfs_ai_inventory_source`
- `cfs_yardops.public.cfs_ai_inventory_cells_source` (authoritative physical footprint)
- `cfs_yardops.public.parking_spots`
- `cfs_yardops.public.cfs_ai_stacker_source`

Production-safe behavior:
- no recommendation/reservation persistence is required (`CFS_PERSISTENCE_ENABLED=false`)
- stale/missing equipment telemetry is excluded from automatic equipment assignment
- missing authoritative weight/cargo/hold data causes a 422 rather than guessed production values
- ParkingAI never writes Gate or YardOps operational state
- reserve/renew/commit/cancel APIs are deprecated and hidden from OpenAPI; YardOps owns those operations

For DEV, `REQUIRE_PARKING_POLICY=false` permits integration testing against the existing parking_spots schema. Before production go-live, authoritative reefer/hazmat/OOG/45FT/fire-lane/route/bearing policy metadata must be stored in the YardOps master data and enforced.
