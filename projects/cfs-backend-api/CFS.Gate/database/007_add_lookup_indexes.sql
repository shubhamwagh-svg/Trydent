-- CFS Gate: lookup indexes for the gate-out checks and the visit / image lists.
--
-- Why: pg_stat_user_tables on the live cfs_gate showed whole-table reads on every call
-- (visits: 4.0M seq scans / 26B rows read; gate_events: 2.0M / 13B; visit_containers: 775K / 5.2B).
-- The main source is YardOps' GateOutStatusReader, which matches containers with
-- REGEXP_REPLACE(UPPER(TRIM(container_number)), '\s+', '', 'g') = ANY(...) and visit numbers with
-- UPPER(TRIM(visit_number)) = ANY(...): no index covered those expressions.
--
-- Measured on a live-sized copy (9.1K visits, 10.7K gate events), before -> after:
--   gate-out by container (1,000 containers)  61-87 ms -> 16-32 ms
--   gate-out by visit number (500 visits)     72-99 ms -> 3-11 ms
--   newest 200 visits of a site               1.5-2.1 ms -> 0.1-0.3 ms
--
-- The expressions must stay exactly as GateOutStatusReader writes them, or Postgres will not use the indexes.
-- CONCURRENTLY: no table lock while building, so gate-in / gate-out keep working. It cannot run inside a
-- transaction: run this file as is (no BEGIN / COMMIT), e.g. psql -f 007_add_lookup_indexes.sql.
-- Safe to run again (IF NOT EXISTS).

SET search_path TO public;

-- Gate-out by container number (GateOutStatusReader, 4 sources)
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_visits_container_norm_departed
    ON public.visits ((REGEXP_REPLACE(UPPER(TRIM(container_number)), '\s+', '', 'g')))
    WHERE departed_at IS NOT NULL;

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_visit_containers_container_norm
    ON public.visit_containers ((REGEXP_REPLACE(UPPER(TRIM(container_number)), '\s+', '', 'g')));

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_gate_events_container_norm_gate_out
    ON public.gate_events ((REGEXP_REPLACE(UPPER(TRIM(detected_container_number)), '\s+', '', 'g')))
    WHERE event_type = 'GATE_OUT';

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_gate_event_containers_container_norm
    ON public.gate_event_containers ((REGEXP_REPLACE(UPPER(TRIM(detected_container_number)), '\s+', '', 'g')));

-- Gate-out by visit number (GateOutStatusReader) and its "has a GATE_OUT event" check
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_visits_visit_number_norm
    ON public.visits ((UPPER(TRIM(visit_number))));

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_gate_events_visit_type
    ON public.gate_events (visit_id, event_type);

-- Images of an event (gate_event_images had only its primary key)
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_gate_event_images_gate_event_id
    ON public.gate_event_images (gate_event_id);

-- Visit list, newest first (GET /gate/visits: client / site, ORDER BY created_at DESC)
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_visits_site_created
    ON public.visits (client_id, site_id, created_at DESC);

-- Gate events site + type + captured_at (counts, event-time search, reports)
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_gate_events_site_type_captured
    ON public.gate_events (client_id, site_id, event_type, captured_at DESC);

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_gate_events_site_captured
    ON public.gate_events (client_id, site_id, captured_at DESC);

-- Active inventory holds normalized lookup (InventoryDwellSqlHelper active_holds CTE)
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_inventory_holds_site_container_norm
    ON public.inventory_holds (client_id, site_id, (UPPER(REGEXP_REPLACE(container_no, '[^A-Za-z0-9]', '', 'g'))))
    WHERE status = 'Active';

ANALYZE public.visits, public.visit_containers, public.gate_events, public.gate_event_containers, public.gate_event_images, public.inventory_holds;
