BEGIN;

SET search_path TO public;

CREATE TABLE IF NOT EXISTS public.gate_passes (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    client_id uuid NOT NULL,
    site_id uuid NOT NULL,
    gate_pass_number varchar(50) NOT NULL,
    container_number varchar(20) NOT NULL,
    container_size varchar(10),
    cargo_status varchar(30),
    cycle_type varchar(30),
    gate_type varchar(20) NOT NULL,
    status varchar(30) NOT NULL,
    partner_id uuid NULL,
    partner_code varchar(50),
    sender varchar(150),
    receiver varchar(150),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    CONSTRAINT uq_gate_pass UNIQUE(client_id, site_id, gate_pass_number)
);

CREATE TABLE IF NOT EXISTS public.gate_command_inbox (
    message_id varchar(200) PRIMARY KEY,
    correlation_id varchar(100) NULL,
    subject varchar(100) NULL,
    processed_at timestamptz NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS ix_gate_passes_container ON public.gate_passes(client_id, site_id, container_number);
CREATE INDEX IF NOT EXISTS ix_gate_passes_status ON public.gate_passes(client_id, site_id, status);
CREATE INDEX IF NOT EXISTS ix_gate_command_inbox_processed_at ON public.gate_command_inbox(processed_at DESC);

COMMIT;
