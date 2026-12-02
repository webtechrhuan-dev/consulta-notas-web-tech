-- Aplicar manualmente após revisar o banco Neon. Não é destrutiva e não altera dados existentes.
CREATE TABLE IF NOT EXISTS users (
    id uuid PRIMARY KEY,
    email varchar(320) NOT NULL UNIQUE,
    password_hash text NOT NULL,
    is_admin boolean NOT NULL DEFAULT false,
    is_active boolean NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL
);
CREATE TABLE IF NOT EXISTS clients (
    id uuid PRIMARY KEY,
    document varchar(14) NOT NULL UNIQUE,
    legal_name varchar(200) NOT NULL,
    created_at timestamptz NOT NULL
);
CREATE TABLE IF NOT EXISTS consultations (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES users(id),
    client_id uuid NOT NULL REFERENCES clients(id),
    access_key_last4 varchar(4) NOT NULL,
    status_code varchar(10) NOT NULL,
    reason varchar(500) NOT NULL,
    created_at timestamptz NOT NULL
);
CREATE TABLE IF NOT EXISTS user_clients (
    user_id uuid NOT NULL REFERENCES users(id),
    client_id uuid NOT NULL REFERENCES clients(id),
    granted_at timestamptz NOT NULL,
    PRIMARY KEY (user_id, client_id)
);
CREATE INDEX IF NOT EXISTS ix_consultations_user_created ON consultations(user_id, created_at);
CREATE INDEX IF NOT EXISTS ix_user_clients_client ON user_clients(client_id);
