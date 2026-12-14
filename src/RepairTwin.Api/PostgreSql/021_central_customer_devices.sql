INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'customer.read');

CREATE TABLE repairtwin_e1.customers (
    company_id integer NOT NULL REFERENCES repairtwin_e1.companies,
    customer_id integer GENERATED ALWAYS AS IDENTITY CHECK (customer_id > 0),
    name varchar(100) NOT NULL CHECK (name ~ '[^[:space:]]'),
    phone varchar(32) CHECK (phone ~ '[^[:space:]]'),
    PRIMARY KEY (company_id, customer_id)
);

CREATE TABLE repairtwin_e1.customer_branch_links (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    customer_id integer NOT NULL,
    PRIMARY KEY (company_id, branch_id, customer_id),
    FOREIGN KEY (company_id, branch_id) REFERENCES repairtwin_e1.branches,
    FOREIGN KEY (company_id, customer_id) REFERENCES repairtwin_e1.customers
);

ALTER TABLE repairtwin_e1.devices
    ADD COLUMN customer_id integer,
    ADD COLUMN serial_number varchar(80) CHECK (serial_number ~ '[^[:space:]]'),
    ADD CONSTRAINT device_customer_branch_scope FOREIGN KEY (company_id, branch_id, customer_id)
        REFERENCES repairtwin_e1.customer_branch_links;

CREATE INDEX devices_customer_lookup
    ON repairtwin_e1.devices (company_id, branch_id, customer_id, device_id) WHERE customer_id IS NOT NULL;

CREATE INDEX service_requests_device_history
    ON repairtwin_e1.service_requests (company_id, branch_id, device_id, received_at DESC, request_id DESC);

WITH synthetic_devices AS (
    SELECT d.company_id, d.branch_id, d.device_id, seed.customer_name, seed.serial_number
    FROM repairtwin_e1.devices d
    JOIN (VALUES
        (1, 1, 'E1 Demo Device 1', 'Sentetik Müşteri 1', 'E2-DEMO-001'),
        (2, 2, 'E1 Demo Device 2', 'Sentetik Müşteri 2', 'E2-DEMO-002')
    ) seed(branch_id, device_id, model, customer_name, serial_number)
        ON seed.branch_id = d.branch_id AND seed.device_id = d.device_id AND seed.model = d.model
    WHERE d.company_id = 1
), new_customers AS (
    INSERT INTO repairtwin_e1.customers (company_id, name)
    SELECT company_id, customer_name FROM synthetic_devices ORDER BY branch_id
    RETURNING company_id, customer_id, name
), new_links AS (
    INSERT INTO repairtwin_e1.customer_branch_links (company_id, branch_id, customer_id)
    SELECT d.company_id, d.branch_id, c.customer_id
    FROM synthetic_devices d
    JOIN new_customers c ON c.company_id = d.company_id AND c.name = d.customer_name
    RETURNING company_id, branch_id, customer_id
)
UPDATE repairtwin_e1.devices device SET customer_id = link.customer_id, serial_number = seed.serial_number
FROM synthetic_devices seed
JOIN new_links link ON link.company_id = seed.company_id AND link.branch_id = seed.branch_id
WHERE device.company_id = seed.company_id AND device.branch_id = seed.branch_id AND device.device_id = seed.device_id;
