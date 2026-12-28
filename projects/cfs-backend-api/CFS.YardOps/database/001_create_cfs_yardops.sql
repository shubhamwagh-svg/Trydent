CREATE EXTENSION IF NOT EXISTS postgis;
CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" (
    "MigrationId" character varying(150) NOT NULL,
    "ProductVersion" character varying(32) NOT NULL,
    CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY ("MigrationId")
);

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE EXTENSION IF NOT EXISTS postgis;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE TABLE public.container_placements (
        id uuid NOT NULL,
        client_id uuid NOT NULL,
        site_id uuid NOT NULL,
        parking_spot_id uuid NOT NULL,
        parking_spot_name character varying(150) NOT NULL,
        container_number character varying(20) NOT NULL,
        size integer NOT NULL,
        tier integer NOT NULL,
        position character varying(10) NOT NULL,
        placement_point geometry (point, 4326) NOT NULL,
        placed_at timestamp with time zone NOT NULL,
        removed_at timestamp with time zone,
        removed_by_event_id text,
        CONSTRAINT "PK_container_placements" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE TABLE public.outbox_messages (
        id uuid NOT NULL,
        type text NOT NULL,
        payload text NOT NULL,
        occurred_at timestamp with time zone NOT NULL,
        processed_at timestamp with time zone,
        attempt_count integer NOT NULL,
        last_error text,
        CONSTRAINT "PK_outbox_messages" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE TABLE public.parking_spots (
        id uuid NOT NULL,
        client_id uuid NOT NULL,
        site_id uuid NOT NULL,
        source_row_number integer NOT NULL,
        name character varying(150) NOT NULL,
        boundary geometry (polygon, 4326) NOT NULL,
        center geometry (point, 4326),
        max_tier integer NOT NULL,
        is_active boolean NOT NULL,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_parking_spots" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE TABLE public.yard_events (
        id uuid NOT NULL,
        client_id uuid NOT NULL,
        site_id uuid NOT NULL,
        source_event_id character varying(150) NOT NULL,
        visit_id text NOT NULL,
        event_type text NOT NULL,
        event_status integer NOT NULL,
        device_id text NOT NULL,
        captured_at timestamp with time zone NOT NULL,
        event_timestamp timestamp with time zone NOT NULL,
        container_number text NOT NULL,
        container_confidence double precision NOT NULL,
        container_size integer NOT NULL,
        gps_point geometry (point, 4326) NOT NULL,
        altitude double precision,
        accuracy_meters double precision,
        fix_type text,
        satellites integer,
        hdop double precision,
        gps_timestamp timestamp with time zone,
        sensor_type text,
        sensor_id text,
        distance_mm double precision,
        pickup_detected boolean,
        drop_detected boolean,
        sensor_timestamp timestamp with time zone,
        parking_spot_id uuid,
        parking_spot_name text,
        placement_id uuid,
        created_at timestamp with time zone NOT NULL,
        CONSTRAINT "PK_yard_events" PRIMARY KEY (id)
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE TABLE public.placement_slots (
        id uuid NOT NULL,
        placement_id uuid NOT NULL,
        parking_spot_id uuid NOT NULL,
        tier integer NOT NULL,
        position integer NOT NULL,
        occupied_at timestamp with time zone NOT NULL,
        released_at timestamp with time zone,
        CONSTRAINT "PK_placement_slots" PRIMARY KEY (id),
        CONSTRAINT "FK_placement_slots_container_placements_placement_id" FOREIGN KEY (placement_id) REFERENCES public.container_placements (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE TABLE public.yard_event_images (
        id uuid NOT NULL,
        yard_event_id uuid NOT NULL,
        image_type text NOT NULL,
        camera_id text NOT NULL,
        captured_at timestamp with time zone NOT NULL,
        storage_key text NOT NULL,
        url text NOT NULL,
        content_type text NOT NULL,
        size_bytes bigint NOT NULL,
        CONSTRAINT "PK_yard_event_images" PRIMARY KEY (id),
        CONSTRAINT "FK_yard_event_images_yard_events_yard_event_id" FOREIGN KEY (yard_event_id) REFERENCES public.yard_events (id) ON DELETE CASCADE
    );
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE UNIQUE INDEX "IX_container_placements_client_id_site_id_container_number" ON public.container_placements (client_id, site_id, container_number) WHERE removed_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE INDEX "IX_outbox_messages_processed_at" ON public.outbox_messages (processed_at);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE INDEX "IX_parking_spots_boundary" ON public.parking_spots USING gist (boundary);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE UNIQUE INDEX "IX_parking_spots_client_id_site_id_source_row_number" ON public.parking_spots (client_id, site_id, source_row_number);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE UNIQUE INDEX "IX_placement_slots_parking_spot_id_tier_position" ON public.placement_slots (parking_spot_id, tier, position) WHERE released_at IS NULL;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE INDEX "IX_placement_slots_placement_id" ON public.placement_slots (placement_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE INDEX "IX_yard_event_images_yard_event_id" ON public.yard_event_images (yard_event_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    CREATE UNIQUE INDEX "IX_yard_events_client_id_site_id_source_event_id" ON public.yard_events (client_id, site_id, source_event_id);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261012114900_InitialCreate') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261012114900_InitialCreate', '9.0.1');
    END IF;
END $EF$;
COMMIT;

