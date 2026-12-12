INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('repair_technician', 'intake.repair.complete');

CREATE TABLE repairtwin_e1.service_request_repairs (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    request_version integer NOT NULL CHECK (request_version > 1),
    work_order_revision integer NOT NULL CHECK (work_order_revision > 0),
    completed_by text NOT NULL,
    repair_note varchar(2000) NOT NULL CHECK (length(btrim(repair_note)) > 0),
    completed_at timestamptz NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id, request_version),
    FOREIGN KEY (company_id, branch_id, request_id) REFERENCES repairtwin_e1.service_requests (company_id, branch_id, request_id),
    FOREIGN KEY (request_id) REFERENCES repairtwin_e1.service_request_inspections,
    FOREIGN KEY (company_id, branch_id, request_id, work_order_revision) REFERENCES repairtwin_e1.work_order_assignment_events,
    FOREIGN KEY (company_id, branch_id, completed_by) REFERENCES repairtwin_e1.staff_memberships
);
