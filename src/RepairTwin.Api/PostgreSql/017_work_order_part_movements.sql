INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'inventory.allocate');

CREATE TABLE repairtwin_e1.work_order_part_allocations (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    warehouse_id integer NOT NULL,
    part_id integer NOT NULL,
    reserved integer NOT NULL CHECK (reserved BETWEEN 0 AND 1000000),
    used integer NOT NULL CHECK (used BETWEEN 0 AND 1000000),
    PRIMARY KEY (company_id, branch_id, request_id, warehouse_id, part_id),
    FOREIGN KEY (company_id, branch_id, request_id) REFERENCES repairtwin_e1.work_order_assignments,
    FOREIGN KEY (company_id, branch_id, warehouse_id, part_id) REFERENCES repairtwin_e1.warehouse_stock
);

CREATE TABLE repairtwin_e1.work_order_part_movements (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    operation_id uuid NOT NULL,
    request_version integer NOT NULL CHECK (request_version > 0),
    warehouse_id integer NOT NULL,
    part_id integer NOT NULL,
    kind integer NOT NULL CHECK (kind BETWEEN 2 AND 4),
    quantity integer NOT NULL CHECK (quantity BETWEEN 1 AND 1000000),
    staff_id text NOT NULL,
    occurred_at timestamptz NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id, operation_id),
    FOREIGN KEY (company_id, branch_id, request_id, warehouse_id, part_id) REFERENCES repairtwin_e1.work_order_part_allocations,
    FOREIGN KEY (company_id, branch_id, staff_id) REFERENCES repairtwin_e1.staff_memberships
);
