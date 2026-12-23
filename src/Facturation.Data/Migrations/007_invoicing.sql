-- Invoices, payments, customer account and the cash drawer (ADR 0017). Money is centimes, quantity is times 1000, tax rate is times 100.
-- Everything that records a fact about money is append-only: the database itself refuses to change or delete it. A mistake is fixed later by a credit note.

-- One counter per shop, kind and key: invoice numbers per year ("invoice", "2026") and customer codes ("customer", ""). Moved forward inside the same transaction that uses the number.
CREATE TABLE number_series(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  kind TEXT NOT NULL,
  series_key TEXT NOT NULL,
  next_number INTEGER NOT NULL CHECK(next_number >= 1),
  UNIQUE(shop_id, kind, series_key));

-- The cash drawer session. Opening one is a fact; closing it (a later step) fills closed_at, so this table is NOT append-only. Only one may be open per shop.
CREATE TABLE cash_session(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  opened_by TEXT NOT NULL REFERENCES app_user(id),
  opened_at TEXT NOT NULL,
  opening_float_minor INTEGER NOT NULL CHECK(opening_float_minor >= 0),
  closed_at TEXT,
  command_id TEXT NOT NULL);
CREATE UNIQUE INDEX cash_session_one_open ON cash_session(shop_id) WHERE closed_at IS NULL;

CREATE TABLE document(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  kind TEXT NOT NULL,
  series_key TEXT NOT NULL,
  number INTEGER NOT NULL,
  number_text TEXT NOT NULL,
  customer_id TEXT REFERENCES customer(id),
  buyer_name TEXT,
  buyer_code TEXT,
  seller_name TEXT NOT NULL,
  business_date TEXT NOT NULL,
  issued_at TEXT NOT NULL,
  issuer_id TEXT NOT NULL REFERENCES app_user(id),
  subtotal_minor INTEGER NOT NULL,
  tax_minor INTEGER NOT NULL,
  total_minor INTEGER NOT NULL CHECK(total_minor >= 0),
  command_id TEXT NOT NULL,
  UNIQUE(shop_id, kind, series_key, number));
-- The invoice list shows the newest first: this index hands the rows over already in that order.
CREATE INDEX document_newest_first ON document(shop_id, series_key DESC, number DESC);
CREATE INDEX document_customer ON document(customer_id) WHERE customer_id IS NOT NULL;

CREATE TABLE document_line(
  id TEXT PRIMARY KEY,
  document_id TEXT NOT NULL REFERENCES document(id),
  line_no INTEGER NOT NULL,
  item_id TEXT NOT NULL REFERENCES catalog_item(id),
  label TEXT NOT NULL,
  sku TEXT,
  quantity_scaled INTEGER NOT NULL CHECK(quantity_scaled > 0),
  unit_price_minor INTEGER NOT NULL CHECK(unit_price_minor >= 0),
  tax_rate_scaled INTEGER NOT NULL,
  tax_minor INTEGER NOT NULL,
  total_minor INTEGER NOT NULL,
  UNIQUE(document_id, line_no));

CREATE TABLE payment(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  customer_id TEXT REFERENCES customer(id),
  method TEXT NOT NULL CHECK(method IN ('Cash','Card','Bank')),
  amount_minor INTEGER NOT NULL CHECK(amount_minor > 0),
  received_at TEXT NOT NULL,
  actor_id TEXT NOT NULL REFERENCES app_user(id),
  session_id TEXT REFERENCES cash_session(id),
  command_id TEXT NOT NULL);

-- Which invoice a payment settles, and how much of it.
CREATE TABLE payment_allocation(
  id TEXT PRIMARY KEY,
  payment_id TEXT NOT NULL REFERENCES payment(id),
  document_id TEXT NOT NULL REFERENCES document(id),
  amount_minor INTEGER NOT NULL CHECK(amount_minor > 0));
CREATE INDEX payment_allocation_document ON payment_allocation(document_id);

-- What a named customer owes: + a sale, - a payment. The balance is the sum of the rows. Anonymous sales have no rows.
CREATE TABLE customer_account_entry(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  customer_id TEXT NOT NULL REFERENCES customer(id),
  kind TEXT NOT NULL CHECK(kind IN ('Sale','Payment')),
  signed_amount_minor INTEGER NOT NULL CHECK(signed_amount_minor <> 0),
  document_id TEXT REFERENCES document(id),
  payment_id TEXT REFERENCES payment(id),
  recorded_at TEXT NOT NULL,
  actor_id TEXT NOT NULL REFERENCES app_user(id),
  command_id TEXT NOT NULL);
CREATE INDEX customer_account_entry_customer ON customer_account_entry(customer_id);

-- Physical money in the drawer. A cash payment posts exactly one row, in the same transaction.
CREATE TABLE cash_movement(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  session_id TEXT NOT NULL REFERENCES cash_session(id),
  kind TEXT NOT NULL,
  signed_amount_minor INTEGER NOT NULL CHECK(signed_amount_minor <> 0),
  payment_id TEXT REFERENCES payment(id),
  recorded_at TEXT NOT NULL,
  actor_id TEXT NOT NULL REFERENCES app_user(id),
  command_id TEXT NOT NULL);
CREATE INDEX cash_movement_session ON cash_movement(session_id);

-- Stock taken out by a sale points at the invoice that caused it.
ALTER TABLE stock_movement ADD COLUMN document_id TEXT REFERENCES document(id);
CREATE INDEX stock_movement_document ON stock_movement(document_id) WHERE document_id IS NOT NULL;

CREATE TRIGGER document_no_update BEFORE UPDATE ON document BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER document_no_delete BEFORE DELETE ON document BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER document_line_no_update BEFORE UPDATE ON document_line BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER document_line_no_delete BEFORE DELETE ON document_line BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER payment_no_update BEFORE UPDATE ON payment BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER payment_no_delete BEFORE DELETE ON payment BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER payment_allocation_no_update BEFORE UPDATE ON payment_allocation BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER payment_allocation_no_delete BEFORE DELETE ON payment_allocation BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER customer_account_entry_no_update BEFORE UPDATE ON customer_account_entry BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER customer_account_entry_no_delete BEFORE DELETE ON customer_account_entry BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER cash_movement_no_update BEFORE UPDATE ON cash_movement BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER cash_movement_no_delete BEFORE DELETE ON cash_movement BEGIN SELECT RAISE(ABORT,'append-only'); END;

-- The customer code counter starts after the highest "C-number" code that already exists.
INSERT INTO number_series(id, shop_id, kind, series_key, next_number)
SELECT lower(hex(randomblob(16))), shop_id, 'customer', '', max(CAST(substr(customer_code, 3) AS INTEGER)) + 1
FROM customer
WHERE customer_code LIKE 'C-%' AND substr(customer_code, 3) NOT GLOB '*[^0-9]*' AND length(customer_code) BETWEEN 3 AND 14
GROUP BY shop_id;
