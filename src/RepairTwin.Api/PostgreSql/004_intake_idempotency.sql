CREATE TABLE repairtwin_e1.service_request_idempotency (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    staff_id text NOT NULL,
    idempotency_key varchar(128) COLLATE "C" NOT NULL CHECK (idempotency_key ~ '^[A-Za-z0-9._:-]{1,128}$'),
    payload_hash bytea NOT NULL CHECK (octet_length(payload_hash) = 32),
    request_id integer NOT NULL UNIQUE,
    PRIMARY KEY (company_id, branch_id, staff_id, idempotency_key),
    CONSTRAINT idempotency_request_owner FOREIGN KEY (company_id, branch_id, request_id, staff_id)
        REFERENCES repairtwin_e1.service_requests (company_id, branch_id, request_id, received_by_staff_id)
);
