CREATE OR REPLACE VIEW public.cfs_ai_inventory_cells_source AS
SELECT
    cp.client_id,
    cp.site_id,
    UPPER(TRIM(cp.container_number))::varchar AS container_number,
    cp.id AS placement_id,
    pc.parking_spot_id,
    pc.tier,
    ps.name::varchar AS parking_spot_name,
    ps.bay::varchar AS bay,
    ps.row_code::varchar AS row_code,
    ps.stack_number
FROM public.container_placements cp
JOIN public.placement_cells pc
  ON pc.placement_id = cp.id
 AND pc.released_at IS NULL
JOIN public.parking_spots ps
  ON ps.id = pc.parking_spot_id
WHERE cp.removed_at IS NULL
  AND cp.container_number IS NOT NULL
  AND TRIM(cp.container_number) <> '';
