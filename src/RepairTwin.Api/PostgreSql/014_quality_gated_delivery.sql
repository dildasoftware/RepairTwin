INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'intake.deliver');

ALTER TABLE repairtwin_e1.service_quality_checks ADD CONSTRAINT quality_decision_scope_with_result
    UNIQUE (company_id, branch_id, request_id, repair_version, passed);

CREATE TABLE repairtwin_e1.service_request_deliveries (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    request_version integer NOT NULL,
    repair_version integer NOT NULL,
    quality_passed boolean NOT NULL DEFAULT true CHECK (quality_passed),
    delivered_by text NOT NULL,
    delivered_at timestamptz NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id),
    CHECK (request_version > repair_version),
    CONSTRAINT delivery_requires_passed_quality FOREIGN KEY (company_id, branch_id, request_id, repair_version, quality_passed)
        REFERENCES repairtwin_e1.service_quality_checks (company_id, branch_id, request_id, repair_version, passed),
    FOREIGN KEY (company_id, branch_id, delivered_by) REFERENCES repairtwin_e1.staff_memberships
);
