BEGIN;

CREATE EXTENSION IF NOT EXISTS pgcrypto;
SET search_path TO public;

CREATE TABLE IF NOT EXISTS gate_devices (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    client_id uuid NOT NULL,
    site_id uuid NOT NULL,
    device_id varchar(100) NOT NULL,
    name varchar(150) NOT NULL,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT uq_gate_device UNIQUE(client_id, site_id, device_id)
);

CREATE TABLE IF NOT EXISTS visits (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    client_id uuid NOT NULL,
    site_id uuid NOT NULL,
    visit_number varchar(50) NOT NULL,
    -- Legacy primary-container columns are retained for compatibility with existing read endpoints.
    container_number varchar(20) NOT NULL,
    container_number_confidence numeric(5,4),
    container_size varchar(10),
    truck_number varchar(30) NOT NULL,
    truck_number_confidence numeric(5,4),
    driver_name varchar(150),
    driver_external_id varchar(50),
    arrived_at timestamptz,
    departed_at timestamptz,
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT uq_visit UNIQUE(client_id, site_id, visit_number),
    CONSTRAINT uq_visit_tenant UNIQUE(id, client_id, site_id),
    CONSTRAINT ck_container_conf CHECK(container_number_confidence IS NULL OR container_number_confidence BETWEEN 0 AND 1),
    CONSTRAINT ck_truck_conf CHECK(truck_number_confidence IS NULL OR truck_number_confidence BETWEEN 0 AND 1),
    CONSTRAINT ck_departure CHECK(departed_at IS NULL OR arrived_at IS NULL OR departed_at >= arrived_at)
);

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

CREATE TABLE IF NOT EXISTS gate_events (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    visit_id uuid NOT NULL,
    client_id uuid NOT NULL,
    site_id uuid NOT NULL,
    event_type varchar(10) NOT NULL,
    source_event_id varchar(120) NOT NULL,
    device_id varchar(100) NOT NULL,
    captured_at timestamptz NOT NULL,
    received_at timestamptz NOT NULL DEFAULT now(),
    created_by_user_id uuid,
    -- Legacy primary-container columns are retained for compatibility with existing read endpoints.
    detected_container_number varchar(20) NOT NULL,
    detected_container_confidence numeric(5,4),
    detected_container_size varchar(10),
    detected_truck_number varchar(30) NOT NULL,
    detected_truck_confidence numeric(5,4),
    CONSTRAINT uq_visit_event UNIQUE(client_id, site_id, visit_id, event_type),
    CONSTRAINT uq_source_event UNIQUE(client_id, site_id, source_event_id),
    CONSTRAINT uq_event_tenant UNIQUE(id, client_id, site_id),
    CONSTRAINT fk_event_visit FOREIGN KEY(visit_id, client_id, site_id)
        REFERENCES visits(id, client_id, site_id) ON DELETE CASCADE,
    CONSTRAINT fk_event_device FOREIGN KEY(client_id, site_id, device_id)
        REFERENCES gate_devices(client_id, site_id, device_id),
    CONSTRAINT ck_event_type CHECK(event_type IN ('GATE_IN','GATE_OUT')),
    CONSTRAINT ck_event_container_conf CHECK(detected_container_confidence IS NULL OR detected_container_confidence BETWEEN 0 AND 1),
    CONSTRAINT ck_event_truck_conf CHECK(detected_truck_confidence IS NULL OR detected_truck_confidence BETWEEN 0 AND 1)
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

CREATE TABLE IF NOT EXISTS gate_event_images (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    gate_event_id uuid NOT NULL,
    gate_event_container_id uuid NOT NULL,
    visit_id uuid NOT NULL,
    client_id uuid NOT NULL,
    site_id uuid NOT NULL,
    image_type varchar(20) NOT NULL,
    camera_id varchar(100) NOT NULL,
    captured_at timestamptz NOT NULL,
    s3_key varchar(1024) NOT NULL,
    image_url text NOT NULL,
    content_type varchar(100) NOT NULL DEFAULT 'image/jpeg',
    image_data bytea NULL,
    size_bytes integer NOT NULL,
    width integer NOT NULL,
    height integer NOT NULL,
    sha256 bytea NOT NULL,
    created_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT uq_container_camera UNIQUE(gate_event_container_id, camera_id),
    CONSTRAINT uq_image_s3_key UNIQUE(s3_key),
    CONSTRAINT fk_image_event FOREIGN KEY(gate_event_id, client_id, site_id)
        REFERENCES gate_events(id, client_id, site_id) ON DELETE CASCADE,
    CONSTRAINT fk_image_event_container FOREIGN KEY(gate_event_container_id, client_id, site_id)
        REFERENCES gate_event_containers(id, client_id, site_id) ON DELETE CASCADE,
    CONSTRAINT fk_image_visit FOREIGN KEY(visit_id, client_id, site_id)
        REFERENCES visits(id, client_id, site_id) ON DELETE CASCADE,
    CONSTRAINT ck_image_type CHECK(image_type IN ('FRONT','REAR','LEFT','RIGHT','OVERVIEW','TRUCK','OTHER')),
    CONSTRAINT ck_image_size CHECK(size_bytes BETWEEN 1 AND 10485760),
    CONSTRAINT ck_image_dimensions CHECK(width > 0 AND height > 0),
    CONSTRAINT ck_sha256 CHECK(octet_length(sha256) = 32)
);

CREATE INDEX IF NOT EXISTS ix_visits_container ON visits(client_id, site_id, container_number);
CREATE INDEX IF NOT EXISTS ix_visit_containers_number ON visit_containers(client_id, site_id, container_number);
CREATE INDEX IF NOT EXISTS ix_visits_truck ON visits(client_id, site_id, truck_number);
CREATE INDEX IF NOT EXISTS ix_events_time ON gate_events(client_id, site_id, captured_at DESC);
CREATE INDEX IF NOT EXISTS ix_gate_event_containers_event ON gate_event_containers(gate_event_id);
CREATE INDEX IF NOT EXISTS ix_images_event ON gate_event_images(gate_event_id);
CREATE INDEX IF NOT EXISTS ix_images_event_container ON gate_event_images(gate_event_container_id);

CREATE OR REPLACE FUNCTION public.set_updated_at()
RETURNS trigger
LANGUAGE plpgsql
AS $$
BEGIN
    NEW.updated_at = now();
    RETURN NEW;
END;
$$;

DROP TRIGGER IF EXISTS trg_visits_updated_at ON visits;
CREATE TRIGGER trg_visits_updated_at
    BEFORE UPDATE ON visits
    FOR EACH ROW EXECUTE FUNCTION public.set_updated_at();

DROP TRIGGER IF EXISTS trg_devices_updated_at ON gate_devices;
CREATE TRIGGER trg_devices_updated_at
    BEFORE UPDATE ON gate_devices
    FOR EACH ROW EXECUTE FUNCTION public.set_updated_at();

COMMIT;
