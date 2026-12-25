-- Payments spread over chosen notes, credit notes, and the till of each person day by day (ADR 0021).

ALTER TABLE money_entry ADD COLUMN party_bank TEXT NOT NULL DEFAULT '';
ALTER TABLE money_entry ADD COLUMN piece_number TEXT NOT NULL DEFAULT '';
ALTER TABLE money_entry ADD COLUMN closing_id TEXT;
CREATE INDEX money_entry_date ON money_entry(shop_id, date);

-- Which part of a later payment pays which note. The part counts as long as its payment is not cancelled.
CREATE TABLE payment_share(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  money_id TEXT NOT NULL REFERENCES money_entry(id),
  document_id TEXT NOT NULL REFERENCES trade_document(id),
  amount_minor INTEGER NOT NULL CHECK(amount_minor > 0),
  UNIQUE(money_id, document_id));
CREATE INDEX payment_share_change ON payment_share(change_no, id);
CREATE INDEX payment_share_document ON payment_share(shop_id, document_id);
CREATE TRIGGER payment_share_no_delete BEFORE DELETE ON payment_share BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER payment_share_no_update BEFORE UPDATE ON payment_share BEGIN SELECT RAISE(ABORT,'append-only'); END;

-- A credit note is kept beside the invoices: same frozen content, its own numbers, and the invoice it corrects.
ALTER TABLE sale_invoice ADD COLUMN kind TEXT NOT NULL DEFAULT 'Invoice' CHECK(kind IN ('Invoice','CreditNote'));
ALTER TABLE sale_invoice ADD COLUMN source_number TEXT;
CREATE TRIGGER sale_invoice_kind_frozen BEFORE UPDATE ON sale_invoice WHEN (NEW.kind IS NOT OLD.kind OR NEW.source_number IS NOT OLD.source_number) BEGIN SELECT RAISE(ABORT,'frozen'); END;
CREATE TRIGGER trade_document_return_frozen BEFORE UPDATE ON trade_document WHEN OLD.kind = 'CustomerReturn'
  AND (NEW.vat_minor IS NOT OLD.vat_minor OR NEW.invoice_number IS NOT OLD.invoice_number OR NEW.invoice_date IS NOT OLD.invoice_date)
BEGIN SELECT RAISE(ABORT,'frozen'); END;

-- The money a person starts the day with.
CREATE TABLE till_float(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  date TEXT NOT NULL,
  user_name TEXT NOT NULL,
  amount_minor INTEGER NOT NULL CHECK(amount_minor > 0),
  active INTEGER NOT NULL DEFAULT 1 CHECK(active IN (0,1)));
CREATE INDEX till_float_change ON till_float(change_no, id);
CREATE UNIQUE INDEX till_float_once ON till_float(shop_id, date, user_name) WHERE active = 1;
CREATE TRIGGER till_float_no_delete BEFORE DELETE ON till_float BEGIN SELECT RAISE(ABORT,'append-only'); END;

-- The count at the end of the day: what should be in the drawer, and what was found.
CREATE TABLE till_closing(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  date TEXT NOT NULL,
  user_name TEXT NOT NULL,
  float_minor INTEGER NOT NULL DEFAULT 0,
  cash_minor INTEGER NOT NULL DEFAULT 0,
  counted_minor INTEGER NOT NULL DEFAULT 0 CHECK(counted_minor >= 0),
  remark TEXT NOT NULL DEFAULT '',
  closed_by TEXT NOT NULL DEFAULT '',
  closed_at TEXT NOT NULL,
  cancelled INTEGER NOT NULL DEFAULT 0 CHECK(cancelled IN (0,1)));
CREATE INDEX till_closing_change ON till_closing(change_no, id);
CREATE UNIQUE INDEX till_closing_once ON till_closing(shop_id, date, user_name) WHERE cancelled = 0;
CREATE TRIGGER till_closing_no_delete BEFORE DELETE ON till_closing BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER till_closing_frozen BEFORE UPDATE ON till_closing WHEN (NEW.date IS NOT OLD.date OR NEW.user_name IS NOT OLD.user_name OR NEW.float_minor IS NOT OLD.float_minor OR NEW.cash_minor IS NOT OLD.cash_minor OR NEW.counted_minor IS NOT OLD.counted_minor OR NEW.closed_by IS NOT OLD.closed_by OR NEW.closed_at IS NOT OLD.closed_at OR (OLD.cancelled = 1 AND NEW.cancelled = 0)) BEGIN SELECT RAISE(ABORT,'frozen'); END;
