-- T2, 2. dilim: müşterinin takip bağlantısından teklif onayı veya reddi.
-- Müşteri kararında kaydı yazan personel yoktur; karar hangi bağlantıyla verildiyse o bağlantıya bağlanır.
ALTER TABLE repairtwin_e1.service_quote_decisions DROP CONSTRAINT service_quote_decisions_channel_check;
ALTER TABLE repairtwin_e1.service_quote_decisions ALTER COLUMN recorded_by DROP NOT NULL;
ALTER TABLE repairtwin_e1.service_quote_decisions
    ADD COLUMN tracking_link_id bigint REFERENCES repairtwin_e1.customer_tracking_links (link_id),
    ADD CONSTRAINT service_quote_decisions_channel_check CHECK (channel IN (1, 2, 3, 4)),
    ADD CONSTRAINT service_quote_decision_source CHECK (
        (channel = 4 AND recorded_by IS NULL AND tracking_link_id IS NOT NULL) OR
        (channel <> 4 AND recorded_by IS NOT NULL AND tracking_link_id IS NULL));
