INSERT INTO repairtwin_e1.branch_roles VALUES ('quality_inspector');
INSERT INTO repairtwin_e1.branch_role_permissions VALUES
    ('quality_inspector', 'intake.quality.read'), ('quality_inspector', 'intake.quality.record'),
    ('intake_operator', 'intake.quality.read');

INSERT INTO repairtwin_e1.staff_membership_roles (company_id, branch_id, staff_id, role_code)
SELECT company_id, branch_id, staff_id, 'quality_inspector'
FROM repairtwin_e1.staff_memberships
WHERE company_id = 1 AND ((branch_id = 1 AND staff_id = 'e1-auditor-1-1') OR
    (branch_id = 2 AND staff_id = 'e1-auditor-1-2'));

CREATE TABLE repairtwin_e1.service_quality_checks (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    repair_version integer NOT NULL,
    checked_by text NOT NULL,
    checked_at timestamptz NOT NULL,
    passed boolean NOT NULL,
    note varchar(1000),
    PRIMARY KEY (company_id, branch_id, request_id, repair_version),
    FOREIGN KEY (company_id, branch_id, request_id, repair_version) REFERENCES repairtwin_e1.service_request_repairs,
    FOREIGN KEY (company_id, branch_id, checked_by) REFERENCES repairtwin_e1.staff_memberships,
    CHECK (passed OR NULLIF(btrim(note), '') IS NOT NULL)
);

CREATE TABLE repairtwin_e1.service_quality_check_items (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    repair_version integer NOT NULL,
    kind integer NOT NULL CHECK (kind IN (1, 2, 3)),
    label varchar(100) NOT NULL CHECK (length(btrim(label)) > 0),
    passed boolean NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id, repair_version, kind),
    FOREIGN KEY (company_id, branch_id, request_id, repair_version) REFERENCES repairtwin_e1.service_quality_checks
);
