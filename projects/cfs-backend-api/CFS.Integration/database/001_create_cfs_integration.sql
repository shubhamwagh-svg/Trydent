CREATE SCHEMA IF NOT EXISTS public;

CREATE TABLE IF NOT EXISTS public.integration_partners (
    id uuid PRIMARY KEY,
    client_id uuid NULL,
    site_id uuid NULL,
    code varchar(100) NOT NULL UNIQUE,
    name varchar(200) NOT NULL,
    expected_sender varchar(100) NOT NULL,
    expected_receiver varchar(100) NOT NULL,
    api_key_sha256 varchar(64) NOT NULL,
    callback_url varchar(2048) NULL,
    webhook_auth_type varchar(30) NOT NULL,
    webhook_secret_name varchar(200) NULL,
    api_key_header_name varchar(100) NOT NULL,
    is_active boolean NOT NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL
);

CREATE TABLE IF NOT EXISTS public.partner_subscriptions (
    id uuid PRIMARY KEY,
    partner_id uuid NOT NULL REFERENCES public.integration_partners(id) ON DELETE CASCADE,
    event_type varchar(100) NOT NULL,
    enabled boolean NOT NULL,
    created_at timestamptz NOT NULL,
    CONSTRAINT uq_partner_subscription UNIQUE (partner_id, event_type)
);

CREATE TABLE IF NOT EXISTS public.inbound_messages (
    id uuid PRIMARY KEY,
    partner_id uuid NOT NULL REFERENCES public.integration_partners(id),
    external_message_id varchar(200) NOT NULL,
    message_type varchar(100) NOT NULL,
    payload_json jsonb NOT NULL,
    payload_sha256 varchar(64) NOT NULL,
    correlation_id varchar(100) NOT NULL,
    status varchar(30) NOT NULL,
    error text NULL,
    received_at timestamptz NOT NULL,
    processed_at timestamptz NULL,
    CONSTRAINT uq_inbound_message UNIQUE (partner_id, external_message_id)
);

CREATE TABLE IF NOT EXISTS public.gate_pass_records (
    id uuid PRIMARY KEY,
    partner_id uuid NOT NULL REFERENCES public.integration_partners(id),
    gate_pass_number varchar(100) NOT NULL,
    container_number varchar(20) NOT NULL,
    container_size varchar(10) NOT NULL,
    cargo_status varchar(30) NOT NULL,
    cycle_type varchar(30) NOT NULL,
    gate_type varchar(30) NOT NULL,
    gate_pass_status varchar(40) NOT NULL,
    received_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    CONSTRAINT uq_gate_pass UNIQUE (partner_id, gate_pass_number)
);

CREATE TABLE IF NOT EXISTS public.integration_outbox (
    id uuid PRIMARY KEY,
    destination varchar(200) NOT NULL,
    subject varchar(100) NOT NULL,
    message_id varchar(100) NOT NULL UNIQUE,
    payload_json jsonb NOT NULL,
    correlation_id varchar(100) NOT NULL,
    attempt_count integer NOT NULL DEFAULT 0,
    created_at timestamptz NOT NULL,
    published_at timestamptz NULL,
    next_attempt_at timestamptz NULL,
    last_error text NULL
);
CREATE INDEX IF NOT EXISTS ix_integration_outbox_pending
ON public.integration_outbox (published_at, next_attempt_at);

CREATE TABLE IF NOT EXISTS public.outbound_events (
    id uuid PRIMARY KEY,
    event_id varchar(100) NOT NULL UNIQUE,
    event_type varchar(100) NOT NULL,
    client_id uuid NULL,
    site_id uuid NULL,
    payload_json jsonb NOT NULL,
    occurred_at timestamptz NOT NULL,
    received_at timestamptz NOT NULL
);

CREATE TABLE IF NOT EXISTS public.webhook_deliveries (
    id uuid PRIMARY KEY,
    outbound_event_id uuid NOT NULL REFERENCES public.outbound_events(id),
    partner_id uuid NOT NULL REFERENCES public.integration_partners(id),
    event_id varchar(100) NOT NULL,
    event_type varchar(100) NOT NULL,
    payload_json jsonb NOT NULL,
    status varchar(30) NOT NULL,
    attempt_count integer NOT NULL DEFAULT 0,
    created_at timestamptz NOT NULL,
    next_attempt_at timestamptz NOT NULL,
    last_attempt_at timestamptz NULL,
    delivered_at timestamptz NULL,
    last_http_status integer NULL,
    last_error text NULL,
    CONSTRAINT uq_webhook_delivery UNIQUE (partner_id, event_id)
);
CREATE INDEX IF NOT EXISTS ix_webhook_deliveries_due
ON public.webhook_deliveries (status, next_attempt_at);

CREATE TABLE IF NOT EXISTS public.webhook_attempts (
    id uuid PRIMARY KEY,
    delivery_id uuid NOT NULL REFERENCES public.webhook_deliveries(id) ON DELETE CASCADE,
    attempt_number integer NOT NULL,
    attempted_at timestamptz NOT NULL,
    http_status integer NULL,
    duration_ms bigint NOT NULL,
    success boolean NOT NULL,
    error text NULL,
    CONSTRAINT uq_webhook_attempt UNIQUE (delivery_id, attempt_number)
);
