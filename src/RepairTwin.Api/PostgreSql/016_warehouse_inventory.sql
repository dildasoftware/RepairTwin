INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'inventory.read');

CREATE TABLE repairtwin_e1.inventory_parts (
    company_id integer NOT NULL REFERENCES repairtwin_e1.companies,
    part_id integer NOT NULL CHECK (part_id > 0),
    sku text NOT NULL CHECK (char_length(sku) <= 32 AND sku ~ '[^[:space:]]'),
    name text NOT NULL CHECK (char_length(name) <= 120 AND name ~ '[^[:space:]]'),
    PRIMARY KEY (company_id, part_id),
    UNIQUE (company_id, sku)
);

CREATE TABLE repairtwin_e1.warehouse_stock (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    warehouse_id integer NOT NULL,
    part_id integer NOT NULL,
    on_hand integer NOT NULL CHECK (on_hand BETWEEN 0 AND 1000000),
    reserved integer NOT NULL DEFAULT 0 CHECK (reserved BETWEEN 0 AND on_hand),
    reorder_point integer CHECK (reorder_point BETWEEN 0 AND 1000000),
    PRIMARY KEY (company_id, branch_id, warehouse_id, part_id),
    FOREIGN KEY (company_id, branch_id, warehouse_id) REFERENCES repairtwin_e1.warehouses,
    FOREIGN KEY (company_id, part_id) REFERENCES repairtwin_e1.inventory_parts
);

INSERT INTO repairtwin_e1.inventory_parts (company_id, part_id, sku, name)
SELECT c.company_id, demo.part_id, demo.sku, demo.name
FROM repairtwin_e1.companies c
CROSS JOIN (VALUES (1, 'DEMO-FAN', 'Fan modülü'),
    (2, 'DEMO-CABLE', 'Bağlantı kablosu'), (3, 'DEMO-SEAL', 'Cihaz contası')) AS demo(part_id, sku, name)
WHERE c.company_id = 1
    AND EXISTS (SELECT 1 FROM repairtwin_e1.warehouses w
        WHERE w.company_id = c.company_id AND w.branch_id IN (1, 2) AND w.warehouse_id = 1 AND w.code = 'MAIN');

INSERT INTO repairtwin_e1.warehouse_stock (company_id, branch_id, warehouse_id, part_id, on_hand, reorder_point)
SELECT w.company_id, w.branch_id, w.warehouse_id, demo.part_id, demo.on_hand, demo.reorder_point
FROM (VALUES (1, 1, 8, 2), (1, 2, 0, 0), (2, 1, 3, 4), (2, 3, 6, NULL))
    AS demo(branch_id, part_id, on_hand, reorder_point)
JOIN repairtwin_e1.warehouses w ON w.company_id = 1 AND w.branch_id = demo.branch_id
    AND w.warehouse_id = 1 AND w.code = 'MAIN';
