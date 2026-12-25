-- Purchases that can be reopened (ADR 0020), what each purchase did to the average cost, and the missing fields of a supplier's sheet.

ALTER TABLE party ADD COLUMN fax TEXT NOT NULL DEFAULT '';
ALTER TABLE party ADD COLUMN swift TEXT NOT NULL DEFAULT '';
ALTER TABLE party ADD COLUMN registered_on TEXT;

-- The purchase as it was before each change. The content is the whole document with its lines, as JSON.
CREATE TABLE purchase_version(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  document_id TEXT NOT NULL REFERENCES trade_document(id),
  replaced_change_no INTEGER NOT NULL,
  date TEXT NOT NULL,
  user_name TEXT NOT NULL DEFAULT '',
  content TEXT NOT NULL,
  UNIQUE(document_id, replaced_change_no));
CREATE TRIGGER purchase_version_no_delete BEFORE DELETE ON purchase_version BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER purchase_version_no_update BEFORE UPDATE ON purchase_version BEGIN SELECT RAISE(ABORT,'append-only'); END;

-- One row per article of a purchase: the stock and the costs just before, what came in, and the costs just after. When a purchase is changed or
-- cancelled, the rows from there on are worked out again, so the average cost is the one that would have been without the mistake.
CREATE TABLE purchase_cost(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  article_id TEXT NOT NULL REFERENCES catalog_item(id),
  document_id TEXT NOT NULL REFERENCES trade_document(id),
  place INTEGER NOT NULL,
  is_weighted INTEGER NOT NULL DEFAULT 0 CHECK(is_weighted IN (0,1)),
  stock_before_scaled INTEGER NOT NULL DEFAULT 0,
  cost_before_minor INTEGER NOT NULL DEFAULT 0,
  last_cost_before_minor INTEGER NOT NULL DEFAULT 0,
  quantity_scaled INTEGER NOT NULL DEFAULT 0,
  amount_minor INTEGER NOT NULL DEFAULT 0,
  unit_cost_minor INTEGER NOT NULL DEFAULT 0,
  cost_after_minor INTEGER NOT NULL DEFAULT 0,
  last_cost_after_minor INTEGER NOT NULL DEFAULT 0,
  UNIQUE(shop_id, article_id, place));
CREATE INDEX purchase_cost_document ON purchase_cost(shop_id, document_id);

-- A recorded document stays frozen, with one exception: a purchase whose present version was copied to purchase_version first.
DROP TRIGGER trade_line_no_delete;
CREATE TRIGGER trade_line_no_delete BEFORE DELETE ON trade_line WHEN NOT EXISTS(
  SELECT 1 FROM trade_document d WHERE d.id = OLD.document_id AND (d.kind IN ('Order','Quote')
    OR (d.kind = 'Purchase' AND d.cancelled = 0 AND EXISTS(SELECT 1 FROM purchase_version v WHERE v.document_id = d.id AND v.replaced_change_no = d.change_no))))
BEGIN SELECT RAISE(ABORT,'append-only'); END;
DROP TRIGGER trade_document_frozen;
CREATE TRIGGER trade_document_frozen BEFORE UPDATE ON trade_document WHEN OLD.kind NOT IN ('Order','Quote')
  AND (NEW.number IS NOT OLD.number OR NEW.party_id IS NOT OLD.party_id OR NEW.date IS NOT OLD.date OR NEW.discount_minor IS NOT OLD.discount_minor OR NEW.is_tax_included IS NOT OLD.is_tax_included OR NEW.paid_minor IS NOT OLD.paid_minor OR NEW.refunded IS NOT OLD.refunded OR NEW.source_number IS NOT OLD.source_number OR NEW.kind IS NOT OLD.kind)
  AND NOT (OLD.kind = 'Purchase' AND NEW.kind = 'Purchase' AND OLD.cancelled = 0 AND EXISTS(SELECT 1 FROM purchase_version v WHERE v.document_id = OLD.id AND v.replaced_change_no = OLD.change_no))
BEGIN SELECT RAISE(ABORT,'frozen'); END;
