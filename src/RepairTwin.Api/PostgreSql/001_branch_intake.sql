CREATE TABLE repairtwin_e1.companies (
    company_id integer PRIMARY KEY,
    name text NOT NULL
);

CREATE TABLE repairtwin_e1.branches (
    company_id integer NOT NULL REFERENCES repairtwin_e1.companies,
    branch_id integer NOT NULL,
    name text NOT NULL,
    PRIMARY KEY (company_id, branch_id)
);

CREATE TABLE repairtwin_e1.staff (
    staff_id text PRIMARY KEY
);

CREATE TABLE repairtwin_e1.staff_memberships (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    staff_id text NOT NULL REFERENCES repairtwin_e1.staff,
    active boolean NOT NULL DEFAULT true,
    PRIMARY KEY (company_id, branch_id, staff_id),
    CONSTRAINT staff_membership_branch FOREIGN KEY (company_id, branch_id) REFERENCES repairtwin_e1.branches
);

CREATE TABLE repairtwin_e1.devices (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    device_id integer NOT NULL,
    model text NOT NULL,
    PRIMARY KEY (company_id, branch_id, device_id),
    FOREIGN KEY (company_id, branch_id) REFERENCES repairtwin_e1.branches
);

CREATE TABLE repairtwin_e1.service_requests (
    request_id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    device_id integer NOT NULL,
    received_by_staff_id text NOT NULL,
    fault_description varchar(2000) NOT NULL CHECK (length(btrim(fault_description)) > 0),
    received_at timestamptz NOT NULL,
    appearance integer CHECK (appearance BETWEEN 1 AND 4),
    accessories varchar(300),
    condition_note varchar(700),
    CHECK (appearance IS NOT NULL OR (accessories IS NULL AND condition_note IS NULL)),
    CHECK (appearance <> 4 OR (condition_note IS NOT NULL AND length(btrim(condition_note)) > 0)),
    CONSTRAINT service_request_device_scope FOREIGN KEY (company_id, branch_id, device_id)
        REFERENCES repairtwin_e1.devices,
    CONSTRAINT service_request_staff_membership FOREIGN KEY (company_id, branch_id, received_by_staff_id)
        REFERENCES repairtwin_e1.staff_memberships
);

INSERT INTO repairtwin_e1.companies VALUES (1, 'E1 Demo Company');
INSERT INTO repairtwin_e1.branches VALUES (1, 1, 'E1 Branch 1'), (1, 2, 'E1 Branch 2');
INSERT INTO repairtwin_e1.staff VALUES ('e1-staff-1-1'), ('e1-staff-1-2');
INSERT INTO repairtwin_e1.staff_memberships (company_id, branch_id, staff_id)
VALUES (1, 1, 'e1-staff-1-1'), (1, 2, 'e1-staff-1-2');
INSERT INTO repairtwin_e1.devices VALUES (1, 1, 1, 'E1 Demo Device 1'), (1, 2, 2, 'E1 Demo Device 2');
