ALTER TABLE repairtwin_e1.service_requests
    ADD COLUMN version integer NOT NULL DEFAULT 1 CHECK (version > 0),
    ADD CONSTRAINT service_request_inspection_scope UNIQUE (company_id, branch_id, request_id);

CREATE TABLE repairtwin_e1.service_request_inspections (
    request_id integer PRIMARY KEY,
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    started_by_staff_id text NOT NULL,
    started_at timestamptz NOT NULL,
    FOREIGN KEY (company_id, branch_id, request_id)
        REFERENCES repairtwin_e1.service_requests (company_id, branch_id, request_id),
    FOREIGN KEY (company_id, branch_id, started_by_staff_id)
        REFERENCES repairtwin_e1.staff_memberships (company_id, branch_id, staff_id)
);

INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'intake.inspect');
