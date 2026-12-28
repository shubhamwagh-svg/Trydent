CREATE OR REPLACE VIEW public.cfs_ai_inventory_source AS
WITH active_hold AS
(
    SELECT DISTINCT ON (client_id, site_id, UPPER(container_no))
        client_id,
        site_id,
        UPPER(container_no) AS container_number,
        CASE
            WHEN UPPER(COALESCE(type, '')) LIKE '%SECUR%' THEN 'SECURITY'
            WHEN UPPER(COALESCE(type, '')) LIKE '%CUSTOM%' THEN 'CUSTOMS'
            WHEN UPPER(COALESCE(type, '')) LIKE '%REGUL%' THEN 'REGULATORY'
            ELSE 'SYSTEM'
        END::varchar AS hold_type
    FROM public.container_holds
    WHERE is_active = TRUE
    ORDER BY
        client_id,
        site_id,
        UPPER(container_no),
        CASE
            WHEN UPPER(COALESCE(type, '')) LIKE '%SECUR%' THEN 1
            WHEN UPPER(COALESCE(type, '')) LIKE '%CUSTOM%' THEN 2
            WHEN UPPER(COALESCE(type, '')) LIKE '%REGUL%' THEN 3
            ELSE 4
        END,
        since DESC NULLS LAST
)
SELECT
    cp.client_id,
    cp.site_id,
    UPPER(cp.container_number)::varchar AS container_number,
    cp.size::integer AS size_ft,
    NULL::varchar AS cargo_type,
    NULL::double precision AS gross_weight_kg,
    COALESCE(ah.hold_type, 'NONE')::varchar AS hold_type,
    NULL::timestamp with time zone AS etd_timestamp,
    COALESCE(
        NULLIF(cp.parking_location, ''),
        NULLIF(cp.parking_spot_name, ''),
        CONCAT_WS('-', cp.bay, cp.logical_stack_number::text, cp.row_code, cp.tier::text)
    )::varchar AS parking_location,
    cp.bay::varchar AS bay,
    cp.logical_stack_number::integer AS logical_stack,
    cp.row_code::varchar AS row_code,
    cp.tier::integer AS tier,
    cp.placed_at
FROM public.container_placements cp
LEFT JOIN active_hold ah
    ON ah.client_id = cp.client_id
   AND ah.site_id = cp.site_id
   AND ah.container_number = UPPER(cp.container_number)
WHERE cp.removed_at IS NULL
  AND cp.container_number IS NOT NULL
  AND TRIM(cp.container_number) <> ''
  AND cp.size IN (20, 40, 45)
  AND cp.tier >= 1
  AND cp.bay IS NOT NULL
  AND cp.logical_stack_number IS NOT NULL
  AND cp.row_code IS NOT NULL
UNION ALL
SELECT
    yt.client_id,
    yt.site_id,
    UPPER(yt.container_no)::varchar AS container_number,
    CASE WHEN UPPER(COALESCE(yt.container_size, '')) LIKE '%20%' THEN 20 ELSE 40 END::integer AS size_ft,
    NULL::varchar AS cargo_type,
    NULL::double precision AS gross_weight_kg,
    'NONE'::varchar AS hold_type,
    NULL::timestamp with time zone AS etd_timestamp,
    yt.destination::varchar AS parking_location,
    SPLIT_PART(yt.destination, '-', 1)::varchar AS bay,
    CASE 
        WHEN SPLIT_PART(yt.destination, '-', 2) ~ '^[0-9]+$' 
        THEN SPLIT_PART(yt.destination, '-', 2)::integer 
        ELSE 1 
    END AS logical_stack,
    SPLIT_PART(yt.destination, '-', 3)::varchar AS row_code,
    CASE 
        WHEN UPPER(SPLIT_PART(yt.destination, '-', 4)) IN ('G', 'GROUND', '0', '') THEN 1
        WHEN SPLIT_PART(yt.destination, '-', 4) ~ '^[0-9]+$' THEN SPLIT_PART(yt.destination, '-', 4)::integer + 1
        ELSE 1
    END AS tier,
    yt.updated_at AS placed_at
FROM public.yard_tasks yt
WHERE yt.is_deleted = FALSE
  AND UPPER(COALESCE(yt.status, '')) IN ('COMPLETED', 'IN_PROGRESS', 'ARRIVED_AT_DROPOFF', 'ARRIVED_AT_PICKUP')
  AND yt.destination IS NOT NULL AND TRIM(yt.destination) <> '' AND UPPER(yt.destination) <> 'GATE'
  AND UPPER(COALESCE(yt.type, '')) IN ('DROP', 'REHANDLE')
  AND NOT EXISTS (
      SELECT 1 FROM public.container_placements cp2 
      WHERE cp2.removed_at IS NULL AND UPPER(cp2.container_number) = UPPER(yt.container_no)
  )
  AND NOT EXISTS (
      SELECT 1 FROM public.yard_tasks yt_pickup
      WHERE yt_pickup.is_deleted = FALSE
        AND UPPER(yt_pickup.container_no) = UPPER(yt.container_no)
        AND UPPER(COALESCE(yt_pickup.type, '')) = 'PICKUP'
        AND UPPER(COALESCE(yt_pickup.status, '')) IN ('COMPLETED', 'IN_PROGRESS', 'ARRIVED_AT_PICKUP', 'PICKUP_DONE', 'ASSIGNED')
        AND yt_pickup.created_at >= yt.created_at
  );
