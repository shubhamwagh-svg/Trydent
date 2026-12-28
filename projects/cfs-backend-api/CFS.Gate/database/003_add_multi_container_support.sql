BEGIN;
SET search_path TO public;

-- Adds normalized multi-container persistence while preserving the legacy
-- primary-container columns used by existing read endpoints.

CREATE TABLE IF NOT EXISTS visit_containers (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    visit_id uuid NOT NULL,
    client_id uuid NOT NULL,
    site_id uuid NOT NULL,
    container_number varchar(20) NOT NULL,
    container_number_confidence numeric(5,4),
    container_size varchar(10),
    position varchar(20),
    created_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT uq_visit_container UNIQUE(visit_id, container_number),
    CONSTRAINT fk_visit_container_visit FOREIGN KEY(visit_id, client_id, site_id)
        REFERENCES visits(id, client_id, site_id) ON DELETE CASCADE,
    CONSTRAINT ck_visit_container_conf CHECK(container_number_confidence IS NULL OR container_number_confidence BETWEEN 0 AND 1)
);

CREATE TABLE IF NOT EXISTS gate_event_containers (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    gate_event_id uuid NOT NULL,
    visit_id uuid NOT NULL,
    client_id uuid NOT NULL,
    site_id uuid NOT NULL,
    detected_container_number varchar(20) NOT NULL,
    detected_container_confidence numeric(5,4),
    detected_container_size varchar(10),
    position varchar(20),
    created_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT uq_gate_event_container UNIQUE(gate_event_id, detected_container_number),
    CONSTRAINT uq_gate_event_container_tenant UNIQUE(id, client_id, site_id),
    CONSTRAINT fk_gate_event_container_event FOREIGN KEY(gate_event_id, client_id, site_id)
        REFERENCES gate_events(id, client_id, site_id) ON DELETE CASCADE,
    CONSTRAINT fk_gate_event_container_visit FOREIGN KEY(visit_id, client_id, site_id)
        REFERENCES visits(id, client_id, site_id) ON DELETE CASCADE,
    CONSTRAINT ck_gate_event_container_conf CHECK(detected_container_confidence IS NULL OR detected_container_confidence BETWEEN 0 AND 1)
);

-- Backfill one normalized container for existing single-container visits/events.
INSERT INTO visit_containers (
    visit_id, client_id, site_id, container_number,
    container_number_confidence, container_size, position, created_at)
SELECT
    v.id, v.client_id, v.site_id, v.container_number,
    v.container_number_confidence, v.container_size, NULL, v.created_at
FROM visits v
ON CONFLICT (visit_id, container_number) DO NOTHING;

INSERT INTO gate_event_containers (
    gate_event_id, visit_id, client_id, site_id,
    detected_container_number, detected_container_confidence,
    detected_container_size, position, created_at)
SELECT
    e.id, e.visit_id, e.client_id, e.site_id,
    e.detected_container_number, e.detected_container_confidence,
    e.detected_container_size, NULL, e.received_at
FROM gate_events e
ON CONFLICT (gate_event_id, detected_container_number) DO NOTHING;

ALTER TABLE gate_event_images
    ADD COLUMN IF NOT EXISTS gate_event_container_id uuid;

-- Existing images belonged to the only container recorded on the old event model.
UPDATE gate_event_images image
SET gate_event_container_id = container.id
FROM gate_event_containers container
WHERE image.gate_event_container_id IS NULL
  AND container.gate_event_id = image.gate_event_id
  AND container.client_id = image.client_id
  AND container.site_id = image.site_id;

ALTER TABLE gate_event_images
    ALTER COLUMN gate_event_container_id SET NOT NULL;

ALTER TABLE gate_event_images
    DROP CONSTRAINT IF EXISTS uq_event_camera;

DROP INDEX IF EXISTS uq_event_camera;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1
        FROM pg_constraint
        WHERE conname = 'fk_image_event_container'
          AND conrelid = 'public.gate_event_images'::regclass
    ) THEN
        ALTER TABLE gate_event_images
            ADD CONSTRAINT fk_image_event_container
            FOREIGN KEY (gate_event_container_id, client_id, site_id)
            REFERENCES gate_event_containers(id, client_id, site_id)
            ON DELETE CASCADE;
    END IF;
END $$;

CREATE UNIQUE INDEX IF NOT EXISTS ux_gate_event_images_container_camera
    ON gate_event_images(gate_event_container_id, camera_id);

CREATE INDEX IF NOT EXISTS ix_visit_containers_number
    ON visit_containers(client_id, site_id, container_number);

CREATE INDEX IF NOT EXISTS ix_gate_event_containers_event
    ON gate_event_containers(gate_event_id);

CREATE INDEX IF NOT EXISTS ix_images_event_container
    ON gate_event_images(gate_event_container_id);

COMMIT;
