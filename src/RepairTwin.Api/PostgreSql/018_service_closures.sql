INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'intake.close');

CREATE TABLE repairtwin_e1.service_request_closures (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    request_version integer NOT NULL CHECK (request_version > 1),
    outcome integer NOT NULL CHECK (outcome IN (6, 7)),
    reason text NOT NULL CHECK (char_length(reason) <= 500 AND reason ~ '[^[:space:]]'),
    closed_by text NOT NULL,
    closed_at timestamptz NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id),
    FOREIGN KEY (company_id, branch_id, request_id) REFERENCES repairtwin_e1.service_requests (company_id, branch_id, request_id),
    FOREIGN KEY (company_id, branch_id, closed_by) REFERENCES repairtwin_e1.staff_memberships
);
