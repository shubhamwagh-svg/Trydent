CREATE OR REPLACE VIEW public.cfs_ai_gate_container_source AS
WITH latest_container AS
(
    SELECT DISTINCT ON (client_id, site_id, UPPER(container_no))
        client_id,
        site_id,
        UPPER(container_no) AS container_number,
        size_type,
        iso_code,
        line,
        full_empty,
        cargo_type,
        gross_weight_kg,
        hazardous,
        reefer,
        updated_at,
        created_at
    FROM public.inventory_containers
    WHERE container_no IS NOT NULL
      AND TRIM(container_no) <> ''
    ORDER BY
        client_id,
        site_id,
        UPPER(container_no),
        updated_at DESC NULLS LAST,
        created_at DESC NULLS LAST
),
active_hold AS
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
    FROM public.inventory_holds
    WHERE released_at IS NULL
      AND UPPER(COALESCE(status, 'ACTIVE')) NOT IN
          ('RELEASED', 'CLEARED', 'CLOSED', 'INACTIVE', 'CANCELLED', 'CANCELED')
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
        created_at DESC NULLS LAST
)
SELECT
    c.client_id,
    c.site_id,
    c.container_number,
    CASE
        WHEN UPPER(COALESCE(c.size_type, '')) ~ '(^|[^0-9])45([^0-9]|$)' THEN 45
        WHEN UPPER(COALESCE(c.size_type, '')) ~ '(^|[^0-9])40([^0-9]|$)' THEN 40
        WHEN UPPER(COALESCE(c.size_type, '')) ~ '(^|[^0-9])20([^0-9]|$)' THEN 20
        WHEN UPPER(LEFT(COALESCE(c.iso_code, ''), 1)) = 'L' THEN 45
        WHEN LEFT(COALESCE(c.iso_code, ''), 1) = '4' THEN 40
        WHEN LEFT(COALESCE(c.iso_code, ''), 1) = '2' THEN 20
        ELSE NULL
    END::integer AS size_ft,
    NULLIF(c.gross_weight_kg, 0)::double precision AS gross_weight_kg,
    CASE
        WHEN c.hazardous IS TRUE THEN 'HAZMAT'
        WHEN c.reefer IS TRUE THEN 'REEFER'
        WHEN UPPER(TRIM(COALESCE(c.full_empty, ''))) IN ('EMPTY', 'MTY', 'E') THEN 'EMPTY'
        WHEN UPPER(TRIM(COALESCE(c.cargo_type, ''))) IN ('OOG', 'OUT OF GAUGE', 'OUT-OF-GAUGE', 'ODC') THEN 'OOG'
        WHEN UPPER(TRIM(COALESCE(c.cargo_type, ''))) IN ('HAZMAT', 'HAZARDOUS', 'DANGEROUS GOODS', 'DG') THEN 'HAZMAT'
        WHEN UPPER(TRIM(COALESCE(c.cargo_type, ''))) IN ('REEFER', 'REFRIGERATED', 'RF') THEN 'REEFER'
        WHEN UPPER(TRIM(COALESCE(c.cargo_type, ''))) IN ('EMPTY', 'MTY') THEN 'EMPTY'
        WHEN UPPER(TRIM(COALESCE(c.cargo_type, ''))) IN ('DRY', 'GENERAL', 'GENERAL CARGO', 'GP', 'DC') THEN 'DRY'
        ELSE NULL
    END::varchar AS cargo_type,
    COALESCE(h.hold_type, 'NONE')::varchar AS hold_type,
    NULL::varchar AS imo_class,
    NULL::timestamp with time zone AS etd_timestamp,
    COALESCE(c.reefer, FALSE)::boolean AS is_reefer,
    (
        UPPER(TRIM(COALESCE(c.cargo_type, ''))) IN
        ('OOG', 'OUT OF GAUGE', 'OUT-OF-GAUGE', 'ODC')
    )::boolean AS is_oog,
    NULLIF(TRIM(c.line), '')::varchar AS line_operator
FROM latest_container c
LEFT JOIN active_hold h
    ON h.client_id = c.client_id
   AND h.site_id = c.site_id
   AND h.container_number = c.container_number;
