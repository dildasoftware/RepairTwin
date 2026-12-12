CREATE TABLE repairtwin_e1.branch_technicians (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    technician_id integer GENERATED ALWAYS AS IDENTITY CHECK (technician_id > 0),
    staff_id text NOT NULL,
    display_name varchar(100) NOT NULL CHECK (length(btrim(display_name)) > 0),
    PRIMARY KEY (company_id, branch_id, technician_id),
    UNIQUE (company_id, branch_id, staff_id),
    CONSTRAINT technician_staff_scope FOREIGN KEY (company_id, branch_id, staff_id) REFERENCES repairtwin_e1.staff_memberships
);

INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'work_order.plan');

INSERT INTO repairtwin_e1.staff (staff_id)
SELECT demo.staff_id FROM (VALUES (1, 'e2-technician-1-1'), (2, 'e2-technician-1-2')) demo(branch_id, staff_id)
JOIN repairtwin_e1.branches b ON b.company_id = 1 AND b.branch_id = demo.branch_id
ON CONFLICT DO NOTHING;

INSERT INTO repairtwin_e1.staff_memberships (company_id, branch_id, staff_id)
SELECT b.company_id, b.branch_id, demo.staff_id
FROM (VALUES (1, 'e2-technician-1-1'), (2, 'e2-technician-1-2')) demo(branch_id, staff_id)
JOIN repairtwin_e1.branches b ON b.company_id = 1 AND b.branch_id = demo.branch_id
ON CONFLICT DO NOTHING;

INSERT INTO repairtwin_e1.branch_technicians (company_id, branch_id, staff_id, display_name)
SELECT m.company_id, m.branch_id, m.staff_id, demo.display_name
FROM (VALUES (1, 'e2-technician-1-1', 'Sentetik Teknisyen 1'), (2, 'e2-technician-1-2', 'Sentetik Teknisyen 2'))
    demo(branch_id, staff_id, display_name)
JOIN repairtwin_e1.staff_memberships m ON m.company_id = 1 AND m.branch_id = demo.branch_id AND m.staff_id = demo.staff_id
ORDER BY m.branch_id;
