CREATE TABLE repairtwin_e1.warehouses (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    warehouse_id integer NOT NULL,
    code text NOT NULL,
    name text NOT NULL,
    PRIMARY KEY (company_id, branch_id, warehouse_id),
    CONSTRAINT warehouse_branch_scope FOREIGN KEY (company_id, branch_id) REFERENCES repairtwin_e1.branches,
    CONSTRAINT warehouse_branch_code UNIQUE (company_id, branch_id, code),
    CONSTRAINT warehouse_positive_id CHECK (warehouse_id > 0),
    CONSTRAINT warehouse_code_not_blank CHECK (code ~ '[^[:space:]]'),
    CONSTRAINT warehouse_name_not_blank CHECK (name ~ '[^[:space:]]')
);

INSERT INTO repairtwin_e1.warehouses (company_id, branch_id, warehouse_id, code, name)
SELECT b.company_id, b.branch_id, 1, 'MAIN', demo.name
FROM (VALUES (1, 'E1 Branch 1 Main Warehouse'), (2, 'E1 Branch 2 Main Warehouse')) AS demo(branch_id, name)
JOIN repairtwin_e1.branches b ON b.company_id = 1 AND b.branch_id = demo.branch_id;
