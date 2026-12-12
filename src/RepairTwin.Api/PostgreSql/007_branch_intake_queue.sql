INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'intake.queue.read');

CREATE INDEX branch_intake_queue_order
    ON repairtwin_e1.service_requests (company_id, branch_id, received_at DESC, request_id DESC);
