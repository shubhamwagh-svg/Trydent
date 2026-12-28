-- Migration: Relax ck_departure constraint to allow standalone GATE_OUT without prior GATE_IN
ALTER TABLE visits DROP CONSTRAINT IF EXISTS ck_departure;
ALTER TABLE visits ADD CONSTRAINT ck_departure CHECK(departed_at IS NULL OR arrived_at IS NULL OR departed_at >= arrived_at);
