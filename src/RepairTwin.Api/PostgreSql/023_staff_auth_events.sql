-- ADR-001 3. dilim (API kısmı): giriş ve çıkış denetim kaydı.
-- Denenen personel kodu bilinmeyen bir kullanıcı da olabileceği için yabancı anahtar yoktur.
-- Parola ve oturum anahtarı bu tabloya yazılmaz.
CREATE TABLE repairtwin_e1.staff_auth_events (
    event_id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    occurred_at timestamptz NOT NULL,
    event_kind text NOT NULL CHECK (event_kind IN ('sign_in_succeeded', 'sign_in_rejected', 'account_locked', 'signed_out')),
    company_id integer NOT NULL,
    branch_id integer NOT NULL,
    staff_id text NOT NULL CHECK (length(staff_id) BETWEEN 1 AND 128),
    client_address inet
);

CREATE INDEX staff_auth_events_by_member ON repairtwin_e1.staff_auth_events (company_id, branch_id, staff_id, occurred_at);
