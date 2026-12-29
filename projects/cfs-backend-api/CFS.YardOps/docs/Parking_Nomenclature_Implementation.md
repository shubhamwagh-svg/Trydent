# CFS YardOps Parking Nomenclature

## Canonical model

Each parking polygon is one physical 20FT ground footprint and has:

- Bay
- odd physical Stack number
- Row
- MaxTier
- PostGIS Polygon + center Point

Physical spot identity example: `A-5-A`.

Container location adds the vertical tier:

- 20FT: `A-5-A-1`
- 40FT over physical 5 + 7: `A-6-A-1`

## Fixed 40FT pairs

| Physical 20FT stacks | 40FT logical stack |
|---|---:|
| 1 + 3 | 2 |
| 5 + 7 | 6 |
| 9 + 11 | 10 |
| 13 + 15 | 14 |

Valid 40FT logical stacks therefore satisfy `stack % 4 == 2`.

## Persistence

`parking_spots` stores physical 20FT footprints. `container_placements` stores the business location and logical stack. `placement_cells` stores authoritative physical occupancy.

The partial unique index on `(parking_spot_id, tier) WHERE released_at IS NULL` prevents concurrent requests from occupying the same physical cell.

## Deployment order

1. Back up the YardOps PostgreSQL database.
2. Ensure no legacy active placements remain (`removed_at IS NULL`).
3. Deploy/apply `20261021140500_RedesignParkingNomenclature`.
4. Import the new geofence CSV with explicit Bay/Stack/Row values.
5. Verify List Parking Spots returns odd physical stack numbers.
6. Test 20FT DROP/PICK.
7. Test 40FT DROP on physical 1 or 3 and verify location `...-2-...`.
8. Test the next 40FT pair 5/7 and verify location `...-6-...`.
9. Verify stacking support and blocked-pick behavior.
10. Deploy to production.
