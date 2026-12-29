CREATE OR REPLACE VIEW public.cfs_ai_stacker_source AS

WITH latest_telemetry AS
(
    SELECT DISTINCT ON (client_id, site_id, device_id)
        client_id,
        site_id,
        device_id,
        ST_Y(gps_point::geometry) AS latitude,
        ST_X(gps_point::geometry) AS longitude,
        altitude,
        accuracy_meters,
        fix_type,
        satellites,
        hdop,
        gps_timestamp,
        created_at
    FROM public.yard_events
    WHERE device_id IS NOT NULL
      AND TRIM(device_id) <> ''
      AND gps_point IS NOT NULL
    ORDER BY client_id, site_id, device_id, gps_timestamp DESC NULLS LAST, created_at DESC NULLS LAST
)
SELECT
    ye.client_id,
    ye.site_id,
    ye.equipment_id,
    ye.type AS equipment_type,
    ye.make_model,
    ye.status,
    ye.assigned_operator,
    ye.telemetry_device_id,
    ye.supports_20ft,
    ye.supports_40ft,
    ye.supports_45ft,
    lt.latitude,
    lt.longitude,
    lt.altitude,
    lt.accuracy_meters,
    lt.fix_type,
    lt.satellites,
    lt.hdop,
    lt.gps_timestamp,
    ye.updated_at AS equipment_updated_at
FROM public.yard_equipment ye
LEFT JOIN latest_telemetry lt
       ON lt.client_id = ye.client_id
      AND lt.site_id = ye.site_id
      AND lt.device_id = ye.telemetry_device_id
WHERE UPPER(COALESCE(ye.type, '')) LIKE '%REACH%';
