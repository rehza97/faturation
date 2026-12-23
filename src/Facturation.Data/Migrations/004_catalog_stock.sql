-- Products and stock (ADR 0014). Quantities are integers scaled by 1000; money is centimes; tax rate is scaled by 100.
ALTER TABLE catalog_item ADD COLUMN created_at TEXT;
ALTER TABLE catalog_item ADD COLUMN updated_at TEXT;
-- "LAIT" and "lait" are the same code at a counter. Only products that HAVE a code are checked.
CREATE UNIQUE INDEX catalog_item_sku_nocase ON catalog_item(shop_id, lower(sku)) WHERE sku IS NOT NULL;
CREATE UNIQUE INDEX catalog_item_barcode_nocase ON catalog_item(shop_id, lower(barcode)) WHERE barcode IS NOT NULL;

CREATE TABLE stock_location(id TEXT PRIMARY KEY, shop_id TEXT NOT NULL REFERENCES shop(id), name TEXT NOT NULL, active INTEGER NOT NULL DEFAULT 1);

-- The ledger: every change of stock is one row, forever. Never edited, never deleted.
CREATE TABLE stock_movement(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  item_id TEXT NOT NULL REFERENCES catalog_item(id),
  location_id TEXT NOT NULL REFERENCES stock_location(id),
  actor_id TEXT NOT NULL REFERENCES app_user(id),
  kind TEXT NOT NULL,
  condition TEXT NOT NULL DEFAULT 'Available',
  signed_qty_scaled INTEGER NOT NULL CHECK(signed_qty_scaled <> 0),
  reason TEXT,
  recorded_at TEXT NOT NULL,
  command_id TEXT NOT NULL);
CREATE INDEX stock_movement_item ON stock_movement(item_id);
CREATE TRIGGER stock_movement_no_update BEFORE UPDATE ON stock_movement BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER stock_movement_no_delete BEFORE DELETE ON stock_movement BEGIN SELECT RAISE(ABORT,'append-only'); END;

-- A running total of the ledger, kept in the same transaction as each movement. Never edited by hand; a test proves it equals the ledger.
CREATE TABLE stock_balance(
  item_id TEXT NOT NULL REFERENCES catalog_item(id),
  location_id TEXT NOT NULL REFERENCES stock_location(id),
  condition TEXT NOT NULL DEFAULT 'Available',
  quantity_scaled INTEGER NOT NULL,
  row_version INTEGER NOT NULL DEFAULT 1,
  PRIMARY KEY(item_id, location_id, condition));
