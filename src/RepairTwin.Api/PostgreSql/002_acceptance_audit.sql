ALTER TABLE repairtwin_e1.service_requests
    ADD CONSTRAINT service_request_acceptance_key UNIQUE (company_id, branch_id, request_id, received_by_staff_id);

CREATE TABLE repairtwin_e1.service_request_acceptance_audit (
    request_id integer PRIMARY KEY,
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    staff_id text NOT NULL,
    occurred_at timestamptz NOT NULL,
    CONSTRAINT acceptance_audit_request_owner FOREIGN KEY (company_id, branch_id, request_id, staff_id)
        REFERENCES repairtwin_e1.service_requests (company_id, branch_id, request_id, received_by_staff_id)
);
