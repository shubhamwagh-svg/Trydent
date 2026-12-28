BEGIN;
SET search_path TO public;

-- Non-destructive upgrade for databases created by the previous Gate schema.
-- Existing database-backed images remain readable via image_data.
-- New images are stored in S3 and persist s3_key + image_url only.
ALTER TABLE gate_event_images
    ADD COLUMN IF NOT EXISTS s3_key varchar(1024),
    ADD COLUMN IF NOT EXISTS image_url text;

ALTER TABLE gate_event_images
    ALTER COLUMN image_data DROP NOT NULL;

ALTER TABLE gate_event_images
    DROP CONSTRAINT IF EXISTS ck_image_size;

ALTER TABLE gate_event_images
    ADD CONSTRAINT ck_image_size
    CHECK (size_bytes BETWEEN 1 AND 10485760);

CREATE UNIQUE INDEX IF NOT EXISTS ux_gate_event_images_s3_key
    ON gate_event_images(s3_key)
    WHERE s3_key IS NOT NULL;

COMMIT;
