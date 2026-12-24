-- T2 müşteri yüzü, 1. dilim: girişsiz takip bağlantısı.
-- Bağlantı anahtarının kendisi saklanmaz; yalnız SHA-256 özeti tutulur. Bağlantı süreli ve iptal edilebilirdir.
CREATE TABLE repairtwin_e1.customer_tracking_links (
    link_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    token_sha256 bytea NOT NULL UNIQUE CHECK (length(token_sha256) = 32),
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL REFERENCES repairtwin_e1.service_requests (request_id),
    created_by_staff_id text NOT NULL,
    created_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    revoked_at timestamptz,
    CHECK (expires_at > created_at),
    CHECK (revoked_at IS NULL OR revoked_at >= created_at),
    CONSTRAINT customer_tracking_link_creator FOREIGN KEY (company_id, branch_id, created_by_staff_id)
        REFERENCES repairtwin_e1.staff_memberships
);

CREATE INDEX customer_tracking_links_by_request ON repairtwin_e1.customer_tracking_links (company_id, branch_id, request_id);
