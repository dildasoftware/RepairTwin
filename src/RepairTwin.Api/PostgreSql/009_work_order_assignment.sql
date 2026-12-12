CREATE TABLE repairtwin_e1.work_order_assignments (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    technician_id integer NOT NULL,
    technician_name varchar(100) NOT NULL CHECK (length(btrim(technician_name)) > 0),
    priority integer NOT NULL CHECK (priority BETWEEN 1 AND 3),
    revision integer NOT NULL CHECK (revision > 0),
    updated_by text NOT NULL,
    updated_at timestamptz NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id),
    FOREIGN KEY (company_id, branch_id, request_id) REFERENCES repairtwin_e1.service_requests (company_id, branch_id, request_id),
    FOREIGN KEY (company_id, branch_id, technician_id) REFERENCES repairtwin_e1.branch_technicians,
    FOREIGN KEY (company_id, branch_id, updated_by) REFERENCES repairtwin_e1.staff_memberships
);

CREATE TABLE repairtwin_e1.work_order_assignment_events (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    revision integer NOT NULL CHECK (revision > 0),
    technician_id integer NOT NULL,
    technician_name varchar(100) NOT NULL CHECK (length(btrim(technician_name)) > 0),
    priority integer NOT NULL CHECK (priority BETWEEN 1 AND 3),
    staff_id text NOT NULL,
    occurred_at timestamptz NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id, revision),
    FOREIGN KEY (company_id, branch_id, request_id) REFERENCES repairtwin_e1.work_order_assignments,
    FOREIGN KEY (company_id, branch_id, technician_id) REFERENCES repairtwin_e1.branch_technicians,
    FOREIGN KEY (company_id, branch_id, staff_id) REFERENCES repairtwin_e1.staff_memberships
);
