-- The shop as the screens use it (ADR 0019): clients and suppliers, every kind of document, money, bank, expenses, counts and the activity log.
-- Money is centimes, quantity is times 1000, a rate is hundredths of a percent, a moment is local time as text.
-- Every row has a change number that only grows: a screen reads "everything after" and stays up to date with little traffic.
-- Nothing that records a fact is ever deleted. A mistake is cancelled: the row stays, marked, and the stock and the account get an opposite entry.

CREATE TABLE shop_change(shop_id TEXT PRIMARY KEY REFERENCES shop(id), last_no INTEGER NOT NULL);
INSERT INTO shop_change(shop_id, last_no) SELECT id, 1 FROM shop;

-- Articles: what the price list, the shelves and the purchases need.
ALTER TABLE catalog_item ADD COLUMN family TEXT NOT NULL DEFAULT '';
ALTER TABLE catalog_item ADD COLUMN class2 TEXT NOT NULL DEFAULT '';
ALTER TABLE catalog_item ADD COLUMN class3 TEXT NOT NULL DEFAULT '';
ALTER TABLE catalog_item ADD COLUMN notes TEXT NOT NULL DEFAULT '';
ALTER TABLE catalog_item ADD COLUMN kind INTEGER NOT NULL DEFAULT 0;
ALTER TABLE catalog_item ADD COLUMN unit TEXT NOT NULL DEFAULT 'U';
ALTER TABLE catalog_item ADD COLUMN location TEXT NOT NULL DEFAULT '';
ALTER TABLE catalog_item ADD COLUMN is_favourite INTEGER NOT NULL DEFAULT 0;
ALTER TABLE catalog_item ADD COLUMN discount_scaled INTEGER NOT NULL DEFAULT 0;
ALTER TABLE catalog_item ADD COLUMN cost_minor INTEGER NOT NULL DEFAULT 0;
ALTER TABLE catalog_item ADD COLUMN last_cost_minor INTEGER NOT NULL DEFAULT 0;
ALTER TABLE catalog_item ADD COLUMN alert_level_scaled INTEGER NOT NULL DEFAULT 0;
ALTER TABLE catalog_item ADD COLUMN opening_stock_scaled INTEGER NOT NULL DEFAULT 0;
ALTER TABLE catalog_item ADD COLUMN change_no INTEGER NOT NULL DEFAULT 1;
CREATE INDEX catalog_item_change ON catalog_item(change_no, id);
-- Prices were tax-inclusive until now (ADR 0017); from here on they are before tax (ADR 0018).
UPDATE catalog_item SET
  price_minor = CAST(round(price_minor * 10000.0 / (10000 + tax_rate_scaled)) AS INTEGER),
  kind = CASE WHEN stock_tracked = 1 THEN 0 ELSE 1 END,
  opening_stock_scaled = IFNULL((SELECT SUM(b.quantity_scaled) FROM stock_balance b WHERE b.item_id = catalog_item.id), 0);
CREATE VIEW article_view AS
  SELECT c.*, IFNULL((SELECT SUM(b.quantity_scaled) FROM stock_balance b WHERE b.item_id = c.id AND b.condition = 'Available'), 0) AS stock_scaled FROM catalog_item c;

CREATE TABLE party(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  is_supplier INTEGER NOT NULL DEFAULT 0 CHECK(is_supplier IN (0,1)),
  code TEXT NOT NULL DEFAULT '',
  name TEXT NOT NULL DEFAULT '',
  activity TEXT NOT NULL DEFAULT '',
  category TEXT NOT NULL DEFAULT '',
  address TEXT NOT NULL DEFAULT '',
  city TEXT NOT NULL DEFAULT '',
  phone TEXT NOT NULL DEFAULT '',
  mobile TEXT NOT NULL DEFAULT '',
  email TEXT NOT NULL DEFAULT '',
  bank TEXT NOT NULL DEFAULT '',
  trade_register TEXT NOT NULL DEFAULT '',
  tax_number TEXT NOT NULL DEFAULT '',
  tax_article TEXT NOT NULL DEFAULT '',
  statistics_number TEXT NOT NULL DEFAULT '',
  is_flat_rate INTEGER NOT NULL DEFAULT 0 CHECK(is_flat_rate IN (0,1)),
  partner_id TEXT REFERENCES party(id),
  credit_limit_minor INTEGER NOT NULL DEFAULT 0,
  opening_balance_minor INTEGER NOT NULL DEFAULT 0,
  balance_minor INTEGER NOT NULL DEFAULT 0,
  due_date TEXT,
  active INTEGER NOT NULL DEFAULT 0 CHECK(active IN (0,1)),
  credit_code_hash TEXT);
CREATE INDEX party_change ON party(change_no, id);

CREATE UNIQUE INDEX party_code ON party(shop_id, is_supplier, lower(code)) WHERE active = 1;
CREATE UNIQUE INDEX party_name ON party(shop_id, is_supplier, lower(name)) WHERE active = 1;
CREATE VIEW party_view AS SELECT p.*, p.credit_code_hash IS NOT NULL AS has_credit_code FROM party p;
-- The customers known so far keep their identifier. What they still owed becomes their opening balance.
INSERT INTO party(id, shop_id, change_no, is_supplier, code, name, address, phone, category, is_flat_rate, active, opening_balance_minor, balance_minor)
SELECT c.id, c.shop_id, 1, 0, c.customer_code,
  c.display_name || CASE WHEN EXISTS(SELECT 1 FROM customer o WHERE o.shop_id = c.shop_id AND lower(o.display_name) = lower(c.display_name) AND o.id < c.id) THEN ' (' || c.customer_code || ')' ELSE '' END,
  IFNULL(c.address, ''), IFNULL(c.phone, ''), 'Public', 1, c.active,
  -IFNULL((SELECT SUM(e.signed_amount_minor) FROM customer_account_entry e WHERE e.customer_id = c.id), 0),
  -IFNULL((SELECT SUM(e.signed_amount_minor) FROM customer_account_entry e WHERE e.customer_id = c.id), 0)
FROM customer c;

CREATE TABLE bank_account(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  bank TEXT NOT NULL DEFAULT '',
  number TEXT NOT NULL,
  address TEXT NOT NULL DEFAULT '',
  active INTEGER NOT NULL DEFAULT 0 CHECK(active IN (0,1)));
CREATE INDEX bank_account_change ON bank_account(change_no, id);

CREATE UNIQUE INDEX bank_account_number ON bank_account(shop_id, bank, number) WHERE active = 1;

CREATE TABLE trade_document(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  kind TEXT NOT NULL,
  number TEXT NOT NULL,
  party_id TEXT REFERENCES party(id),
  date TEXT NOT NULL,
  user_name TEXT NOT NULL DEFAULT '',
  invoice_number TEXT,
  invoice_date TEXT,
  discount_minor INTEGER NOT NULL DEFAULT 0,
  vat_minor INTEGER NOT NULL DEFAULT 0,
  is_tax_included INTEGER NOT NULL DEFAULT 0 CHECK(is_tax_included IN (0,1)),
  stamp_minor INTEGER NOT NULL DEFAULT 0,
  paid_minor INTEGER NOT NULL DEFAULT 0,
  mode INTEGER NOT NULL DEFAULT 0,
  party_bank TEXT NOT NULL DEFAULT '',
  piece_number TEXT NOT NULL DEFAULT '',
  account_id TEXT REFERENCES bank_account(id),
  balance_before_minor INTEGER NOT NULL DEFAULT 0,
  due_date TEXT,
  refunded INTEGER NOT NULL DEFAULT 0 CHECK(refunded IN (0,1)),
  source_number TEXT,
  carrier TEXT NOT NULL DEFAULT '',
  remark TEXT NOT NULL DEFAULT '',
  cancelled INTEGER NOT NULL DEFAULT 0 CHECK(cancelled IN (0,1)),
  command_id TEXT NOT NULL,
  UNIQUE(shop_id, kind, number));
CREATE INDEX trade_document_change ON trade_document(change_no, id);

CREATE INDEX trade_document_party ON trade_document(shop_id, party_id) WHERE party_id IS NOT NULL;
CREATE INDEX trade_document_invoice ON trade_document(shop_id, invoice_number) WHERE invoice_number IS NOT NULL;
CREATE INDEX trade_document_source ON trade_document(shop_id, source_number) WHERE source_number IS NOT NULL;

CREATE TABLE trade_line(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  document_id TEXT NOT NULL DEFAULT '' REFERENCES trade_document(id),
  line_no INTEGER NOT NULL DEFAULT 0,
  article_id TEXT NOT NULL REFERENCES catalog_item(id),
  label TEXT NOT NULL DEFAULT '',
  quantity_scaled INTEGER NOT NULL DEFAULT 0,
  price_minor INTEGER NOT NULL DEFAULT 0,
  cost_minor INTEGER NOT NULL DEFAULT 0,
  tax_rate_scaled INTEGER NOT NULL DEFAULT 0,
  delivered INTEGER NOT NULL DEFAULT 0 CHECK(delivered IN (0,1)),
  UNIQUE(shop_id, document_id, line_no));
CREATE INDEX trade_line_change ON trade_line(change_no, id);

CREATE INDEX trade_line_article ON trade_line(shop_id, article_id);

CREATE TABLE sale_invoice(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  number TEXT NOT NULL,
  date TEXT NOT NULL,
  party_id TEXT REFERENCES party(id),
  seller_name TEXT NOT NULL DEFAULT '',
  buyer_name TEXT NOT NULL DEFAULT '',
  buyer_address TEXT NOT NULL DEFAULT '',
  buyer_city TEXT NOT NULL DEFAULT '',
  buyer_trade_register TEXT NOT NULL DEFAULT '',
  buyer_tax_number TEXT NOT NULL DEFAULT '',
  buyer_tax_article TEXT NOT NULL DEFAULT '',
  buyer_statistics_number TEXT NOT NULL DEFAULT '',
  net_minor INTEGER NOT NULL DEFAULT 0,
  vat_minor INTEGER NOT NULL DEFAULT 0,
  stamp_minor INTEGER NOT NULL DEFAULT 0,
  total_minor INTEGER NOT NULL DEFAULT 0,
  cancelled INTEGER NOT NULL DEFAULT 0 CHECK(cancelled IN (0,1)),
  UNIQUE(shop_id, number));
CREATE INDEX sale_invoice_change ON sale_invoice(change_no, id);

CREATE TABLE expense(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  number INTEGER NOT NULL DEFAULT 0,
  date TEXT NOT NULL,
  user_name TEXT NOT NULL DEFAULT '',
  type TEXT NOT NULL DEFAULT '',
  recipient TEXT NOT NULL DEFAULT '',
  amount_minor INTEGER NOT NULL DEFAULT 0,
  mode INTEGER NOT NULL DEFAULT 0,
  remark TEXT NOT NULL DEFAULT '',
  active INTEGER NOT NULL DEFAULT 0 CHECK(active IN (0,1)),
  UNIQUE(shop_id, number));
CREATE INDEX expense_change ON expense(change_no, id);

CREATE TABLE money_entry(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  kind TEXT NOT NULL,
  date TEXT NOT NULL,
  user_name TEXT NOT NULL DEFAULT '',
  mode INTEGER NOT NULL DEFAULT 0,
  party_id TEXT REFERENCES party(id),
  name TEXT NOT NULL DEFAULT '',
  amount_minor INTEGER NOT NULL DEFAULT 0,
  number TEXT NOT NULL,
  remark TEXT NOT NULL DEFAULT '',
  balance_before_minor INTEGER NOT NULL DEFAULT 0,
  document_id TEXT REFERENCES trade_document(id),
  expense_id TEXT REFERENCES expense(id),
  cancelled INTEGER NOT NULL DEFAULT 0 CHECK(cancelled IN (0,1)),
  command_id TEXT NOT NULL);
CREATE INDEX money_entry_change ON money_entry(change_no, id);

CREATE INDEX money_entry_document ON money_entry(shop_id, document_id) WHERE document_id IS NOT NULL;
CREATE INDEX money_entry_expense ON money_entry(shop_id, expense_id) WHERE expense_id IS NOT NULL;
CREATE INDEX money_entry_party ON money_entry(shop_id, party_id) WHERE party_id IS NOT NULL;

CREATE TABLE bank_line(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  number INTEGER NOT NULL DEFAULT 0,
  date TEXT NOT NULL,
  account_id TEXT REFERENCES bank_account(id),
  mode INTEGER NOT NULL DEFAULT 0,
  piece_number TEXT NOT NULL DEFAULT '',
  name TEXT NOT NULL DEFAULT '',
  amount_minor INTEGER NOT NULL DEFAULT 0,
  money_id TEXT REFERENCES money_entry(id),
  cancelled INTEGER NOT NULL DEFAULT 0 CHECK(cancelled IN (0,1)),
  UNIQUE(shop_id, number));
CREATE INDEX bank_line_change ON bank_line(change_no, id);

CREATE INDEX bank_line_account ON bank_line(shop_id, account_id);
CREATE INDEX bank_line_money ON bank_line(shop_id, money_id) WHERE money_id IS NOT NULL;

CREATE TABLE stock_count(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  article_id TEXT NOT NULL REFERENCES catalog_item(id),
  date TEXT NOT NULL,
  user_name TEXT NOT NULL DEFAULT '',
  before_scaled INTEGER NOT NULL DEFAULT 0,
  after_scaled INTEGER NOT NULL DEFAULT 0,
  cost_minor INTEGER NOT NULL DEFAULT 0,
  reason TEXT NOT NULL DEFAULT '',
  remark TEXT NOT NULL DEFAULT '');
CREATE INDEX stock_count_change ON stock_count(change_no, id);

CREATE TABLE shop_name(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  kind TEXT NOT NULL,
  name TEXT NOT NULL DEFAULT '',
  active INTEGER NOT NULL DEFAULT 0 CHECK(active IN (0,1)));
CREATE INDEX shop_name_change ON shop_name(change_no, id);

CREATE UNIQUE INDEX shop_name_once ON shop_name(shop_id, kind, name) WHERE active = 1;

CREATE TABLE activity(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  date TEXT NOT NULL,
  user_name TEXT NOT NULL DEFAULT '',
  theme TEXT NOT NULL DEFAULT '',
  what TEXT NOT NULL DEFAULT '');
CREATE INDEX activity_change ON activity(change_no, id);

-- The account of a client or supplier: every change of a balance is one row, forever. The balance on the party row is their running total.
CREATE TABLE party_entry(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  party_id TEXT NOT NULL REFERENCES party(id),
  signed_amount_minor INTEGER NOT NULL CHECK(signed_amount_minor <> 0),
  reason TEXT NOT NULL,
  recorded_at TEXT NOT NULL,
  actor_id TEXT NOT NULL REFERENCES app_user(id),
  command_id TEXT NOT NULL);
CREATE INDEX party_entry_party ON party_entry(shop_id, party_id);
INSERT INTO party_entry(id, shop_id, party_id, signed_amount_minor, reason, recorded_at, actor_id, command_id)
SELECT lower(hex(randomblob(16))), p.shop_id, p.id, p.balance_minor, 'Opening', strftime('%Y-%m-%dT%H:%M:%fZ', 'now'), (SELECT u.id FROM app_user u WHERE u.shop_id = p.shop_id ORDER BY u.created_at LIMIT 1), 'migration-009'
FROM party p WHERE p.balance_minor <> 0;

-- Stock moved by one of these documents points at it.
ALTER TABLE stock_movement ADD COLUMN trade_document_id TEXT REFERENCES trade_document(id);

-- What the database itself refuses, whatever the program does.
CREATE TRIGGER party_no_delete BEFORE DELETE ON party BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER bank_account_no_delete BEFORE DELETE ON bank_account BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER trade_document_no_delete BEFORE DELETE ON trade_document BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER sale_invoice_no_delete BEFORE DELETE ON sale_invoice BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER expense_no_delete BEFORE DELETE ON expense BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER money_entry_no_delete BEFORE DELETE ON money_entry BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER bank_line_no_delete BEFORE DELETE ON bank_line BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER stock_count_no_delete BEFORE DELETE ON stock_count BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER activity_no_delete BEFORE DELETE ON activity BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER party_entry_no_delete BEFORE DELETE ON party_entry BEGIN SELECT RAISE(ABORT,'append-only'); END;
-- Only an order or a quote may get new lines.
CREATE TRIGGER trade_line_no_delete BEFORE DELETE ON trade_line WHEN (SELECT kind FROM trade_document WHERE id = OLD.document_id) NOT IN ('Order','Quote') BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER stock_count_no_update BEFORE UPDATE ON stock_count BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER activity_no_update BEFORE UPDATE ON activity BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER party_entry_no_update BEFORE UPDATE ON party_entry BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER trade_document_frozen BEFORE UPDATE ON trade_document WHEN OLD.kind NOT IN ('Order','Quote') AND (NEW.number IS NOT OLD.number OR NEW.party_id IS NOT OLD.party_id OR NEW.date IS NOT OLD.date OR NEW.discount_minor IS NOT OLD.discount_minor OR NEW.is_tax_included IS NOT OLD.is_tax_included OR NEW.paid_minor IS NOT OLD.paid_minor OR NEW.refunded IS NOT OLD.refunded OR NEW.source_number IS NOT OLD.source_number OR NEW.kind IS NOT OLD.kind) BEGIN SELECT RAISE(ABORT,'frozen'); END;
CREATE TRIGGER trade_document_invoiced BEFORE UPDATE ON trade_document WHEN OLD.kind = 'Sale' AND OLD.invoice_number IS NOT NULL AND (NEW.invoice_number IS NOT OLD.invoice_number OR NEW.invoice_date IS NOT OLD.invoice_date OR NEW.vat_minor IS NOT OLD.vat_minor OR NEW.stamp_minor IS NOT OLD.stamp_minor) BEGIN SELECT RAISE(ABORT,'frozen'); END;
CREATE TRIGGER trade_document_stays_cancelled BEFORE UPDATE ON trade_document WHEN OLD.cancelled = 1 AND NEW.cancelled = 0 BEGIN SELECT RAISE(ABORT,'frozen'); END;
CREATE TRIGGER trade_line_frozen BEFORE UPDATE ON trade_line WHEN (NEW.document_id IS NOT OLD.document_id OR NEW.article_id IS NOT OLD.article_id OR NEW.label IS NOT OLD.label OR NEW.quantity_scaled IS NOT OLD.quantity_scaled OR NEW.price_minor IS NOT OLD.price_minor OR NEW.cost_minor IS NOT OLD.cost_minor OR NEW.tax_rate_scaled IS NOT OLD.tax_rate_scaled) BEGIN SELECT RAISE(ABORT,'frozen'); END;
CREATE TRIGGER sale_invoice_frozen BEFORE UPDATE ON sale_invoice WHEN (NEW.number IS NOT OLD.number OR NEW.date IS NOT OLD.date OR NEW.party_id IS NOT OLD.party_id OR NEW.seller_name IS NOT OLD.seller_name OR NEW.buyer_name IS NOT OLD.buyer_name OR NEW.buyer_address IS NOT OLD.buyer_address OR NEW.buyer_city IS NOT OLD.buyer_city OR NEW.buyer_trade_register IS NOT OLD.buyer_trade_register OR NEW.buyer_tax_number IS NOT OLD.buyer_tax_number OR NEW.buyer_tax_article IS NOT OLD.buyer_tax_article OR NEW.buyer_statistics_number IS NOT OLD.buyer_statistics_number OR NEW.net_minor IS NOT OLD.net_minor OR NEW.vat_minor IS NOT OLD.vat_minor OR NEW.stamp_minor IS NOT OLD.stamp_minor OR NEW.total_minor IS NOT OLD.total_minor) BEGIN SELECT RAISE(ABORT,'frozen'); END;
CREATE TRIGGER money_entry_frozen BEFORE UPDATE ON money_entry WHEN (NEW.kind IS NOT OLD.kind OR NEW.date IS NOT OLD.date OR NEW.party_id IS NOT OLD.party_id OR NEW.amount_minor IS NOT OLD.amount_minor OR NEW.document_id IS NOT OLD.document_id OR NEW.expense_id IS NOT OLD.expense_id OR NEW.number IS NOT OLD.number) BEGIN SELECT RAISE(ABORT,'frozen'); END;
CREATE TRIGGER bank_line_frozen BEFORE UPDATE ON bank_line WHEN (NEW.number IS NOT OLD.number OR NEW.date IS NOT OLD.date OR NEW.account_id IS NOT OLD.account_id OR NEW.amount_minor IS NOT OLD.amount_minor OR NEW.money_id IS NOT OLD.money_id) BEGIN SELECT RAISE(ABORT,'frozen'); END;
