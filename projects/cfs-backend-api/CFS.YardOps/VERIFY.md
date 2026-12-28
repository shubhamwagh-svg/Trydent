# Verification checklist

Run from the solution root in a .NET 9 SDK environment:

```powershell
dotnet restore .\CFS.YardOps.sln
dotnet build .\CFS.YardOps.sln -c Release
dotnet test .\CFS.YardOps.sln -c Release --no-build
```

Database migration precheck:

```sql
SELECT count(*) AS active_legacy_placements
FROM public.container_placements
WHERE removed_at IS NULL;
```

The count must be `0` before applying `20261021140500_RedesignParkingNomenclature`.

After migration, import `docs/Geofences.sample.csv` (or the real site CSV using the same Bay/Stack/Row schema), then verify:

- physical stacks are odd only;
- 20FT at physical 1 returns `A-1-A-1` (for Bay A / Row A / Tier 1);
- 40FT observed in stack 1 or 3 returns logical `A-2-A-1`;
- 40FT observed in stack 5 or 7 returns logical `A-6-A-1`;
- a 40FT placement consumes two `placement_cells`;
- unsupported higher-tier placement is rejected;
- PICK is rejected if either physical footprint has an occupied tier above;
- all existing API endpoints remain present.
