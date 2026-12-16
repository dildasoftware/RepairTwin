CREATE TABLE repairtwin_e1.staff_credentials (
    staff_id text PRIMARY KEY REFERENCES repairtwin_e1.staff,
    password_hash text NOT NULL CHECK (length(password_hash) BETWEEN 40 AND 512),
    failed_attempts integer NOT NULL DEFAULT 0 CHECK (failed_attempts >= 0),
    locked_until timestamptz,
    changed_at timestamptz NOT NULL
);

CREATE TABLE repairtwin_e1.staff_sessions (
    session_id uuid PRIMARY KEY,
    token_hash bytea NOT NULL UNIQUE CHECK (octet_length(token_hash) = 32),
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    staff_id text NOT NULL,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    revoked_at timestamptz,
    CONSTRAINT staff_session_membership FOREIGN KEY (company_id, branch_id, staff_id)
        REFERENCES repairtwin_e1.staff_memberships (company_id, branch_id, staff_id),
    CONSTRAINT staff_session_lifetime CHECK (expires_at > created_at),
    CONSTRAINT staff_session_revocation CHECK (revoked_at IS NULL OR revoked_at >= created_at)
);

CREATE INDEX staff_sessions_by_member ON repairtwin_e1.staff_sessions (company_id, branch_id, staff_id);
