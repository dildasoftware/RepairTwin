CREATE TABLE repairtwin_e1.branch_roles (
    role_code text PRIMARY KEY
);

CREATE TABLE repairtwin_e1.branch_role_permissions (
    role_code text NOT NULL REFERENCES repairtwin_e1.branch_roles,
    permission_code text NOT NULL,
    PRIMARY KEY (role_code, permission_code)
);

CREATE TABLE repairtwin_e1.staff_membership_roles (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    staff_id text NOT NULL,
    role_code text NOT NULL REFERENCES repairtwin_e1.branch_roles,
    PRIMARY KEY (company_id, branch_id, staff_id, role_code),
    FOREIGN KEY (company_id, branch_id, staff_id) REFERENCES repairtwin_e1.staff_memberships
);

INSERT INTO repairtwin_e1.branch_roles VALUES ('intake_operator'), ('acceptance_auditor');
INSERT INTO repairtwin_e1.branch_role_permissions VALUES
    ('intake_operator', 'intake.create'), ('acceptance_auditor', 'intake.audit.read');

INSERT INTO repairtwin_e1.staff VALUES ('e1-auditor-1-1'), ('e1-auditor-1-2') ON CONFLICT DO NOTHING;
INSERT INTO repairtwin_e1.staff_memberships (company_id, branch_id, staff_id)
SELECT b.company_id, b.branch_id, demo.staff_id
FROM (VALUES (1, 'e1-auditor-1-1'), (2, 'e1-auditor-1-2')) AS demo(branch_id, staff_id)
JOIN repairtwin_e1.branches b ON b.company_id = 1 AND b.branch_id = demo.branch_id
ON CONFLICT DO NOTHING;

INSERT INTO repairtwin_e1.staff_membership_roles (company_id, branch_id, staff_id, role_code)
SELECT m.company_id, m.branch_id, m.staff_id, demo.role_code
FROM (VALUES
    (1, 'e1-staff-1-1', 'intake_operator'), (2, 'e1-staff-1-2', 'intake_operator'),
    (1, 'e1-auditor-1-1', 'acceptance_auditor'), (2, 'e1-auditor-1-2', 'acceptance_auditor')
) AS demo(branch_id, staff_id, role_code)
JOIN repairtwin_e1.staff_memberships m ON m.company_id = 1 AND m.branch_id = demo.branch_id AND m.staff_id = demo.staff_id;

CREATE FUNCTION repairtwin_e1.has_branch_permission(integer, integer, text, text)
RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT EXISTS (
        SELECT 1
        FROM repairtwin_e1.staff_memberships m
        JOIN repairtwin_e1.staff_membership_roles r USING (company_id, branch_id, staff_id)
        JOIN repairtwin_e1.branch_role_permissions p USING (role_code)
        WHERE m.company_id = $1 AND m.branch_id = $2 AND m.staff_id = $3 AND m.active AND p.permission_code = $4
    );
$$;
