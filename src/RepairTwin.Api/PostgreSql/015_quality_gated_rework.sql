INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'intake.rework');

CREATE TABLE repairtwin_e1.service_request_reworks (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    request_version integer NOT NULL,
    repair_version integer NOT NULL,
    quality_passed boolean NOT NULL DEFAULT false CHECK (NOT quality_passed),
    returned_by text NOT NULL,
    returned_at timestamptz NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id, request_version),
    UNIQUE (company_id, branch_id, request_id, repair_version),
    CHECK (request_version > repair_version),
    CONSTRAINT rework_requires_failed_quality FOREIGN KEY (company_id, branch_id, request_id, repair_version, quality_passed)
        REFERENCES repairtwin_e1.service_quality_checks (company_id, branch_id, request_id, repair_version, passed),
    FOREIGN KEY (company_id, branch_id, returned_by) REFERENCES repairtwin_e1.staff_memberships
);
