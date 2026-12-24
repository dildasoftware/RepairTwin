-- ADR-001 3. dilim, son parça: şube yöneticisinin personel ve rol yönetimi, parola değiştirme.
INSERT INTO repairtwin_e1.branch_roles VALUES ('branch_manager');
INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('branch_manager', 'staff.manage');

INSERT INTO repairtwin_e1.staff (staff_id)
SELECT demo.staff_id FROM (VALUES (1, 'e3-manager-1-1'), (2, 'e3-manager-1-2')) demo(branch_id, staff_id)
JOIN repairtwin_e1.branches b ON b.company_id = 1 AND b.branch_id = demo.branch_id
ON CONFLICT DO NOTHING;

INSERT INTO repairtwin_e1.staff_memberships (company_id, branch_id, staff_id)
SELECT b.company_id, b.branch_id, demo.staff_id
FROM (VALUES (1, 'e3-manager-1-1'), (2, 'e3-manager-1-2')) demo(branch_id, staff_id)
JOIN repairtwin_e1.branches b ON b.company_id = 1 AND b.branch_id = demo.branch_id
ON CONFLICT DO NOTHING;

INSERT INTO repairtwin_e1.staff_membership_roles (company_id, branch_id, staff_id, role_code)
SELECT m.company_id, m.branch_id, m.staff_id, 'branch_manager'
FROM repairtwin_e1.staff_memberships m
WHERE m.company_id = 1 AND ((m.branch_id = 1 AND m.staff_id = 'e3-manager-1-1') OR (m.branch_id = 2 AND m.staff_id = 'e3-manager-1-2'));

-- Yönetim işlemlerinin denetim kaydı. Parola ve oturum anahtarı yazılmaz.
CREATE TABLE repairtwin_e1.staff_admin_events (
    event_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    occurred_at timestamptz NOT NULL,
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    actor_staff_id text NOT NULL,
    target_staff_id text NOT NULL,
    action text NOT NULL CHECK (action IN ('staff_added', 'roles_changed', 'deactivated', 'reactivated', 'password_reset')),
    roles text[],
    CONSTRAINT staff_admin_event_actor FOREIGN KEY (company_id, branch_id, actor_staff_id) REFERENCES repairtwin_e1.staff_memberships,
    CONSTRAINT staff_admin_event_target FOREIGN KEY (company_id, branch_id, target_staff_id) REFERENCES repairtwin_e1.staff_memberships
);

CREATE INDEX staff_admin_events_by_branch ON repairtwin_e1.staff_admin_events (company_id, branch_id, occurred_at);

ALTER TABLE repairtwin_e1.staff_auth_events DROP CONSTRAINT staff_auth_events_event_kind_check;
ALTER TABLE repairtwin_e1.staff_auth_events ADD CONSTRAINT staff_auth_events_event_kind_check
    CHECK (event_kind IN ('sign_in_succeeded', 'sign_in_rejected', 'account_locked', 'signed_out', 'password_changed', 'password_change_rejected'));
