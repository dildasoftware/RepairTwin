INSERT INTO repairtwin_e1.branch_role_permissions VALUES ('intake_operator', 'operations.read');

CREATE VIEW repairtwin_e1.current_service_request_stage AS
SELECT r.company_id, r.branch_id, r.request_id, r.device_id, r.received_at,
    COALESCE(closed.outcome, CASE
        WHEN delivered.request_id IS NOT NULL THEN 4
        WHEN rework.request_id IS NOT NULL THEN 5
        WHEN repair.request_version IS NOT NULL THEN 3
        WHEN inspected.request_id IS NOT NULL THEN 2
        ELSE 1 END) AS status,
    repair.request_version AS repair_version
FROM repairtwin_e1.service_requests r
LEFT JOIN repairtwin_e1.service_request_closures closed USING (company_id, branch_id, request_id)
LEFT JOIN repairtwin_e1.service_request_deliveries delivered USING (company_id, branch_id, request_id)
LEFT JOIN repairtwin_e1.service_request_inspections inspected USING (company_id, branch_id, request_id)
LEFT JOIN repairtwin_e1.service_request_reworks rework
    ON rework.company_id = r.company_id AND rework.branch_id = r.branch_id AND rework.request_id = r.request_id
    AND rework.request_version = r.version
LEFT JOIN LATERAL (
    SELECT p.request_version FROM repairtwin_e1.service_request_repairs p
    WHERE p.company_id = r.company_id AND p.branch_id = r.branch_id AND p.request_id = r.request_id
    ORDER BY p.request_version DESC LIMIT 1
) repair ON TRUE;
