-- CFS YardOps parking nomenclature redesign
-- Physical parking spots are 20FT footprints with odd stack numbers only.
-- 40FT logical stacks are fixed non-overlapping pairs: 1+3=>2, 5+7=>6, 9+11=>10, ...
-- IMPORTANT: this script intentionally refuses to run while legacy active placements exist.

BEGIN;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM public.container_placements
        WHERE removed_at IS NULL
    ) THEN
        RAISE EXCEPTION 'YardOps parking redesign cannot be applied while active legacy container placements exist. Pick/clear active containers before deploying this migration.';
    END IF;
END $$;

ALTER TABLE public.parking_spots ADD COLUMN IF NOT EXISTS bay varchar(20) NOT NULL DEFAULT 'LEGACY';
ALTER TABLE public.parking_spots ADD COLUMN IF NOT EXISTS row_code varchar(20) NOT NULL DEFAULT 'LEGACY';
ALTER TABLE public.parking_spots ADD COLUMN IF NOT EXISTS stack_number integer NOT NULL DEFAULT 1;

UPDATE public.parking_spots
SET
    bay = upper(split_part(name, '-', 1)),
    stack_number = split_part(name, '-', 2)::integer,
    row_code = upper(split_part(name, '-', 3))
WHERE name ~ '^[^-]+-[0-9]+-[^-]+$'
  AND split_part(name, '-', 2)::integer > 0
  AND mod(split_part(name, '-', 2)::integer, 2) = 1;

UPDATE public.parking_spots
SET
    bay = 'LEGACY',
    row_code = 'ROW' || source_row_number::text,
    stack_number = (GREATEST(source_row_number, 1) * 2) - 1,
    is_active = false
WHERE bay = 'LEGACY' AND row_code = 'LEGACY';

ALTER TABLE public.parking_spots
    DROP CONSTRAINT IF EXISTS ck_parking_spots_stack_odd;
ALTER TABLE public.parking_spots
    ADD CONSTRAINT ck_parking_spots_stack_odd CHECK (stack_number > 0 AND stack_number % 2 = 1);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_parking_spots_client_id_site_id_bay_row_code_stack_number"
    ON public.parking_spots(client_id, site_id, bay, row_code, stack_number);

ALTER TABLE public.container_placements ADD COLUMN IF NOT EXISTS bay varchar(20) NOT NULL DEFAULT 'LEGACY';
ALTER TABLE public.container_placements ADD COLUMN IF NOT EXISTS logical_stack_number integer NOT NULL DEFAULT 0;
ALTER TABLE public.container_placements ADD COLUMN IF NOT EXISTS parking_location varchar(150) NOT NULL DEFAULT 'LEGACY';
ALTER TABLE public.container_placements ADD COLUMN IF NOT EXISTS row_code varchar(20) NOT NULL DEFAULT 'LEGACY';
ALTER TABLE public.container_placements ALTER COLUMN position TYPE varchar(20);

UPDATE public.container_placements
SET parking_location = parking_spot_name
WHERE parking_location = 'LEGACY';

CREATE TABLE IF NOT EXISTS public.placement_cells (
    id uuid NOT NULL,
    placement_id uuid NOT NULL,
    parking_spot_id uuid NOT NULL,
    tier integer NOT NULL,
    occupied_at timestamptz NOT NULL,
    released_at timestamptz NULL,
    CONSTRAINT "PK_placement_cells" PRIMARY KEY (id),
    CONSTRAINT ck_placement_cells_tier_positive CHECK (tier > 0),
    CONSTRAINT "FK_placement_cells_container_placements_placement_id"
        FOREIGN KEY (placement_id)
        REFERENCES public.container_placements(id)
        ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS "IX_placement_cells_placement_id"
    ON public.placement_cells(placement_id);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_placement_cells_parking_spot_id_tier"
    ON public.placement_cells(parking_spot_id, tier)
    WHERE released_at IS NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
SELECT '20261021140500_RedesignParkingNomenclature', '9.0.1'
WHERE NOT EXISTS (
    SELECT 1 FROM "__EFMigrationsHistory"
    WHERE "MigrationId" = '20261021140500_RedesignParkingNomenclature'
);

COMMIT;
