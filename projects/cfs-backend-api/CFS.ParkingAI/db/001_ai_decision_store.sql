-- CFS Parking AI decision/reservation persistence.
-- Apply to cfs_yardops with a migration/DDL account before deploying the service.
-- The runtime account should receive only the least-privilege grants documented
-- in PRODUCTION_DEPLOYMENT_AZURE.md.

BEGIN;

CREATE TABLE IF NOT EXISTS cfs_ai_recommendations (
    recommendation_id UUID PRIMARY KEY,
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    container_number VARCHAR(20) NOT NULL,
    request_hash VARCHAR(64) NOT NULL,
    request_json JSONB NOT NULL,
    response_json JSONB NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    expires_at TIMESTAMPTZ NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_recommendations_scope_container
    ON cfs_ai_recommendations(client_id, site_id, container_number, created_at DESC);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_recommendations_scope_expiry
    ON cfs_ai_recommendations(client_id, site_id, expires_at);

CREATE TABLE IF NOT EXISTS cfs_ai_reservations (
    reservation_id UUID PRIMARY KEY,
    recommendation_id UUID NULL REFERENCES cfs_ai_recommendations(recommendation_id) ON DELETE SET NULL,
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    container_number VARCHAR(20) NOT NULL,
    parking_location VARCHAR(40) NOT NULL,
    size_ft INT NOT NULL CHECK (size_ft IN (20,40,45)),
    tier INT NOT NULL CHECK (tier >= 1),
    physical_spot_ids JSONB NOT NULL,
    idempotency_key VARCHAR(100),
    status VARCHAR(20) NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('ACTIVE','COMMITTED','CANCELLED','EXPIRED')),
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    expires_at TIMESTAMPTZ NOT NULL,
    committed_at TIMESTAMPTZ NULL,
    cancelled_at TIMESTAMPTZ NULL
);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_reservations_scope_status_expiry
    ON cfs_ai_reservations(client_id, site_id, status, expires_at);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_reservations_scope_container
    ON cfs_ai_reservations(client_id, site_id, container_number, created_at DESC);
CREATE UNIQUE INDEX IF NOT EXISTS uq_cfs_ai_reservation_idempotency
    ON cfs_ai_reservations(client_id, site_id, idempotency_key)
    WHERE idempotency_key IS NOT NULL;

-- Rows exist only while a reservation is ACTIVE. This unique constraint is the
-- database-level compare-and-swap protection against two replicas reserving the
-- same physical cell/tier in the same site concurrently.
CREATE TABLE IF NOT EXISTS cfs_ai_reservation_cells (
    reservation_id UUID NOT NULL REFERENCES cfs_ai_reservations(reservation_id) ON DELETE CASCADE,
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    parking_spot_id VARCHAR(100) NOT NULL,
    tier INT NOT NULL,
    PRIMARY KEY (reservation_id, parking_spot_id, tier),
    UNIQUE (client_id, site_id, parking_spot_id, tier)
);

-- AI-only overlay for operational/safety metadata that does not belong in the
-- existing YardOps parking_spots table. parking_spot_id is expected to be a
-- stable YardOps spot id inside a client/site. The composite key prevents
-- policy leakage across tenants even when source spot identifiers are reused.
CREATE TABLE IF NOT EXISTS cfs_ai_parking_spot_policy (
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    parking_spot_id VARCHAR(100) NOT NULL,
    is_reefer_equipped BOOLEAN,
    is_hazmat_approved BOOLEAN,
    is_oog_approved BOOLEAN NOT NULL DEFAULT FALSE,
    supports_45ft BOOLEAN NOT NULL DEFAULT FALSE,
    is_customs_exam_zone BOOLEAN NOT NULL DEFAULT FALSE,
    allowed_line_operators TEXT[] NOT NULL DEFAULT ARRAY[]::TEXT[],
    route_accessible BOOLEAN NOT NULL DEFAULT TRUE,
    sensor_online BOOLEAN NOT NULL DEFAULT TRUE,
    is_blocked BOOLEAN NOT NULL DEFAULT FALSE,
    ground_bearing_ok BOOLEAN NOT NULL DEFAULT TRUE,
    fire_lane_clear BOOLEAN NOT NULL DEFAULT TRUE,
    max_container_weight_kg NUMERIC(10,2) NOT NULL DEFAULT 45000,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (client_id, site_id, parking_spot_id)
);

CREATE TABLE IF NOT EXISTS cfs_ai_decision_audit (
    audit_id UUID PRIMARY KEY,
    client_id VARCHAR(64) NOT NULL,
    site_id VARCHAR(64) NOT NULL,
    correlation_id VARCHAR(100),
    decision_type VARCHAR(30) NOT NULL,
    container_number VARCHAR(20),
    parking_location VARCHAR(40),
    actor VARCHAR(200),
    payload JSONB NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT CURRENT_TIMESTAMP
);
CREATE INDEX IF NOT EXISTS ix_cfs_ai_decision_audit_scope_container
    ON cfs_ai_decision_audit(client_id, site_id, container_number, created_at DESC);

COMMIT;
