# CFS.YardOps (.NET 9)

Production-oriented Yard Operations microservice derived from the architectural conventions in CFS.Gate and the supplied YardOps PostGIS guide.

## Projects
- `CFS.YardOps.Api` - FastEndpoints HTTP API, JWT auth, Swagger, CORS, health checks.
- `CFS.YardOps.Application` - CQRS/MediatR handlers, FluentValidation, parking import, PICK/DROP orchestration, stack rules.
- `CFS.YardOps.Domain` - domain entities and enums.
- `CFS.YardOps.Infrastructure` - EF Core/Npgsql/PostGIS, Azure Blob Storage, Azure Service Bus outbox publisher.
- `CFS.YardOps.Test` - stack/capacity unit tests.

## Authoritative spatial design
Parking spots are stored as SRID 4326 PostGIS polygons. Incoming GPS points are NTS points where X=longitude and Y=latitude. Matching uses `ST_Covers` through `Boundary.Covers(point)` and a GiST index.

## Container stacking model
Each parking spot has 3 tiers (`T1`..`T3`). Each tier has two 20-foot horizontal slots (`A`,`B`).
- 40FT occupies A+B on one tier (`FULL`).
- 20FT occupies A or B.
- T2/T3 placements require matching support below for every occupied half-slot.
- DROP chooses the lowest supported free location.
- PICK is rejected if any higher active placement overlaps the picked container footprint.
- Filtered unique indexes prevent two concurrent placements from reserving the same active `(parkingSpot,tier,position)`.

Examples:
- T1: one 40FT -> A+B occupied.
- T2: two 20FT -> one in A, one in B.
- T3: one 40FT -> A+B if both T2 halves are occupied.

## Main endpoints
- `POST /api/yard-events` - receives STACKER PICK/DROP payload.
- `POST /api/parking-spots/import` - multipart CSV replacement for current site.
- `GET /api/parking-spots`
- `GET /api/parking-spots/{parkingSpotId}/occupancy`
- `GET /api/containers/{containerNumber}/location`

Tenant scope comes from Admin JWT (`client_id`, `site_id/site_ids`) and optionally `X-Site-Id`, consistent with Gate-style token-first authorization.

## CSV import
The supplied Geofences CSV contains 544 rows. Import uses `Latitude/Longitude 1..4` as the polygon corners. `Latitude/Longitude 5` is treated as a center point only. Duplicate `Name` values are allowed because the supplied CSV contains duplicates; `SourceRowNumber` is the site-scoped unique import identity.

Replacement is transactional at the application level: existing site parking spots are removed and new rows inserted. To prevent destroying live location truth, replacement is rejected while the site has active container placements.

## PICK/DROP behavior
DROP:
1. Validate request and tenant context.
2. Create SRID 4326 GPS point.
3. Resolve exactly one active parking polygon with `ST_Covers`.
4. Allocate the lowest supported slot/tier.
5. Upload images to Azure Blob Storage.
6. Persist event + placement + slots + outbox atomically via SaveChanges.
7. Background publisher sends `ContainerDropped` to Azure Service Bus.

PICK:
1. Find the container's active placement.
2. Reject if another container exists above the same footprint.
3. Release placement slots and close the placement.
4. Persist event + outbox.
5. Publish `ContainerPicked` through Service Bus.

Requests are idempotent using a deterministic SHA-256 source ID based on device, visit, status, event timestamp, and container number.

## Database / PostGIS
Enable PostGIS first:
```sql
CREATE EXTENSION IF NOT EXISTS postgis;
```
Then generate the initial EF migration:
```powershell
dotnet tool install --global dotnet-ef
dotnet ef migrations add InitialCreate --project src/CFS.YardOps.Infrastructure --startup-project src/CFS.YardOps.Api
dotnet ef database update --project src/CFS.YardOps.Infrastructure --startup-project src/CFS.YardOps.Api
```

## Local Visual Studio
1. Open `CFS.YardOps.sln`.
2. Set `CFS.YardOps.Api` as startup project.
3. Configure PostgreSQL/PostGIS, Azure Blob, Azure Service Bus, and JWT values using User Secrets or environment variables. Replace the bundled development public key with the Admin service public key for non-development environments.
4. Run the EF migration.
5. Press F5. Swagger opens automatically.

Never commit production connection strings, storage keys, or Service Bus keys.

## Deployment
- Dockerfile included for .NET 9 Linux.
- Kubernetes deployment/service sample in `k8s/`.
- Use Azure Key Vault / AKS Workload Identity or Kubernetes secrets for production configuration.
- Use at least two API replicas. The database uniqueness rules are the final concurrency guard.

## Important verification note
The creation environment used for this deliverable did not have the .NET SDK installed, so an actual `dotnet build/test` could not be executed here. The solution is structured for .NET 9 and should be built in Visual Studio/CI immediately after download; see `VERIFY.md`.

## Parking nomenclature (2026 redesign)

The YardOps parking model uses one PostGIS polygon per physical 20FT footprint.

- Physical stack numbers are positive odd numbers only: `1, 3, 5, 7, 9, ...`.
- 20FT container location: `Bay-PhysicalStack-Row-Tier`, e.g. `A-1-A-1`.
- 40FT containers use fixed, non-overlapping pairs:
  - physical `1 + 3` => logical stack `2`
  - physical `5 + 7` => logical stack `6`
  - physical `9 + 11` => logical stack `10`
  - physical `13 + 15` => logical stack `14`
- 40FT location: `Bay-LogicalStack-Row-Tier`, e.g. `A-6-A-1`.
- Tier 1 is ground level. Higher tiers require all physical footprint cells directly below to be occupied.
- A 40FT placement creates two `placement_cells`; a 20FT placement creates one.
- Picking is blocked if any physical footprint cell has a container above it.

### Geofence import

Use `docs/Geofences.sample.csv` as the import format. Preferred columns are:

`Bay,Stack,Row,Latitude 1,Longitude 1,...,Latitude 5,Longitude 5,MaxTier`

`Stack` is the physical 20FT stack and must be odd. The service generates the canonical physical spot name (`A-1-A`) instead of trusting a manually entered name. For backward compatibility, an old CSV with a `Name` value in `Bay-Stack-Row` format can still be parsed.

### Database upgrade

The EF migration `20261021140500_RedesignParkingNomenclature` and the equivalent SQL script `database/002_redesign_parking_nomenclature.sql` implement the schema update.

Production safety rule: the upgrade intentionally fails if legacy active container placements exist, because legacy A/B slot occupancy cannot be mapped safely to the new physical-cell model. Pick/clear those active containers first, apply the migration, then import the new Bay/Stack/Row geofence CSV.

The legacy `placement_slots` table is intentionally left in the database for historical/audit safety. New code uses `placement_cells` only.
