CREATE EXTENSION IF NOT EXISTS "pgcrypto";

CREATE TABLE IF NOT EXISTS users (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    fullname VARCHAR(200) NOT NULL,
    email VARCHAR(255) NOT NULL UNIQUE,
    password_hash TEXT NOT NULL,
    role VARCHAR(32) NOT NULL DEFAULT 'tenant',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_users_role ON users(role);

CREATE TABLE IF NOT EXISTS houses (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    house_code VARCHAR(100) NOT NULL UNIQUE,
    owner_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    owner_fullname VARCHAR(200) NOT NULL,
    owner_email VARCHAR(255) NOT NULL,
    city VARCHAR(120) NOT NULL,
    state VARCHAR(120) NOT NULL,
    street VARCHAR(255) NOT NULL,
    rent_price NUMERIC(12, 2) NOT NULL DEFAULT 0,
    image TEXT,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE INDEX IF NOT EXISTS idx_houses_owner_id ON houses(owner_id);
CREATE INDEX IF NOT EXISTS idx_houses_city ON houses(LOWER(city));

CREATE TABLE IF NOT EXISTS bookings (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    house_id UUID NOT NULL REFERENCES houses(id) ON DELETE CASCADE,
    tenant_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    owner_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    house_code VARCHAR(100) NOT NULL,
    city VARCHAR(120) NOT NULL,
    state VARCHAR(120) NOT NULL,
    street VARCHAR(255) NOT NULL,
    image TEXT,
    booked_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    contract_init_day TIMESTAMPTZ,
    left_days INTEGER NOT NULL DEFAULT 30,
    rent_price NUMERIC(12, 2) NOT NULL DEFAULT 0,
    initial_amount_to_pay NUMERIC(12, 2) NOT NULL DEFAULT 0,
    approval_status VARCHAR(64) NOT NULL DEFAULT 'notApplied',
    owner_checked BOOLEAN NOT NULL DEFAULT FALSE,
    payment_status VARCHAR(64) NOT NULL DEFAULT 'unpaid',
    last_payment_date TIMESTAMPTZ,
    last_payment_status VARCHAR(64),
    maintenace_request TEXT,
    maintenace_request_status VARCHAR(64),
    notification TEXT,
    stripe_session_id VARCHAR(255)
);

CREATE INDEX IF NOT EXISTS idx_bookings_tenant_id ON bookings(tenant_id);
CREATE INDEX IF NOT EXISTS idx_bookings_owner_id ON bookings(owner_id);
CREATE INDEX IF NOT EXISTS idx_bookings_house_id ON bookings(house_id);
