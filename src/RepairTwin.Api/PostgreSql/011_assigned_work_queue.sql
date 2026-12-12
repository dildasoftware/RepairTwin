INSERT INTO repairtwin_e1.branch_roles VALUES ('repair_technician');
INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('repair_technician', 'work_order.assigned.read');

CREATE INDEX work_order_technician_queue
    ON repairtwin_e1.work_order_assignments (company_id, branch_id, technician_id, request_id);

INSERT INTO repairtwin_e1.staff_membership_roles (company_id, branch_id, staff_id, role_code)
SELECT company_id, branch_id, staff_id, 'repair_technician'
FROM repairtwin_e1.branch_technicians
WHERE company_id = 1 AND ((branch_id = 1 AND staff_id = 'e2-technician-1-1') OR
    (branch_id = 2 AND staff_id = 'e2-technician-1-2'));
