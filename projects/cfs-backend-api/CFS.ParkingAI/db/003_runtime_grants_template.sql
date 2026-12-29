-- TEMPLATE: least-privilege grants for stateless CFS Parking AI.
-- Replace cfs_parking_ai_reader with your real runtime role if different.
-- Run each section while connected to the named database.

-- =====================================================================
-- DATABASE: cfs_yardops
-- =====================================================================
GRANT CONNECT ON DATABASE cfs_yardops TO cfs_parking_ai_reader;
GRANT USAGE ON SCHEMA public TO cfs_parking_ai_reader;
GRANT SELECT ON TABLE public.cfs_ai_inventory_source TO cfs_parking_ai_reader;
GRANT SELECT ON TABLE public.cfs_ai_inventory_cells_source TO cfs_parking_ai_reader;
GRANT SELECT ON TABLE public.cfs_ai_stacker_source TO cfs_parking_ai_reader;
GRANT SELECT ON TABLE public.parking_spots TO cfs_parking_ai_reader;

-- No INSERT / UPDATE / DELETE grants are required by ParkingAI.

-- =====================================================================
-- DATABASE: cfs_gate
-- =====================================================================
GRANT CONNECT ON DATABASE cfs_gate TO cfs_parking_ai_reader;
GRANT USAGE ON SCHEMA public TO cfs_parking_ai_reader;
GRANT SELECT ON TABLE public.cfs_ai_gate_container_source TO cfs_parking_ai_reader;
