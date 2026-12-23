-- Audit trail: who attempted what, and whether it worked. Append-only, like financial_event.
-- A chained integrity MAC (blueprint model rules) is added later together with the financial-event MAC.
CREATE TABLE audit_event(id TEXT PRIMARY KEY, shop_id TEXT NOT NULL, actor_id TEXT, action TEXT NOT NULL, target_type TEXT NOT NULL, target_id TEXT NOT NULL, outcome TEXT NOT NULL, reason TEXT, recorded_at TEXT NOT NULL, correlation_id TEXT NOT NULL);
CREATE TRIGGER audit_event_no_update BEFORE UPDATE ON audit_event BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER audit_event_no_delete BEFORE DELETE ON audit_event BEGIN SELECT RAISE(ABORT,'append-only'); END;
