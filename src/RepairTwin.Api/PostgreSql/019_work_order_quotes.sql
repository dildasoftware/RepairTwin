INSERT INTO repairtwin_e1.branch_role_permissions VALUES
    ('intake_operator', 'quote.read'), ('intake_operator', 'quote.submit'), ('intake_operator', 'quote.decide');

CREATE TABLE repairtwin_e1.service_quotes (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    quote_version integer NOT NULL CHECK (quote_version > 0),
    currency_code text NOT NULL DEFAULT 'TRY' CHECK (currency_code = 'TRY'),
    created_by text NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id, quote_version),
    FOREIGN KEY (company_id, branch_id, request_id) REFERENCES repairtwin_e1.work_order_assignments,
    FOREIGN KEY (company_id, branch_id, created_by) REFERENCES repairtwin_e1.staff_memberships
);

CREATE TABLE repairtwin_e1.service_quote_lines (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    quote_version integer NOT NULL,
    line_no integer NOT NULL CHECK (line_no BETWEEN 1 AND 100),
    kind integer NOT NULL CHECK (kind IN (1, 2)),
    description varchar(200) NOT NULL CHECK (description ~ '[^[:space:]]'),
    quantity integer NOT NULL CHECK (quantity BETWEEN 1 AND 10000),
    unit_price_minor bigint NOT NULL CHECK (unit_price_minor BETWEEN 0 AND 100000000),
    PRIMARY KEY (company_id, branch_id, request_id, quote_version, line_no),
    FOREIGN KEY (company_id, branch_id, request_id, quote_version) REFERENCES repairtwin_e1.service_quotes
);

CREATE TABLE repairtwin_e1.service_quote_decisions (
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    request_id integer NOT NULL,
    quote_version integer NOT NULL,
    approved boolean NOT NULL,
    channel integer NOT NULL CHECK (channel IN (1, 2, 3)),
    note varchar(500) CHECK (note IS NULL OR note ~ '[^[:space:]]'),
    recorded_by text NOT NULL,
    recorded_at timestamptz NOT NULL,
    PRIMARY KEY (company_id, branch_id, request_id, quote_version),
    FOREIGN KEY (company_id, branch_id, request_id, quote_version) REFERENCES repairtwin_e1.service_quotes,
    FOREIGN KEY (company_id, branch_id, recorded_by) REFERENCES repairtwin_e1.staff_memberships
);

CREATE FUNCTION repairtwin_e1.has_unapproved_latest_quote(target_company integer, target_branch integer, target_request integer)
RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT COALESCE((
        SELECT d.approved IS DISTINCT FROM true
        FROM repairtwin_e1.service_quotes q
        LEFT JOIN repairtwin_e1.service_quote_decisions d USING (company_id, branch_id, request_id, quote_version)
        WHERE q.company_id = target_company AND q.branch_id = target_branch AND q.request_id = target_request
        ORDER BY q.quote_version DESC LIMIT 1
    ), false);
$$;
