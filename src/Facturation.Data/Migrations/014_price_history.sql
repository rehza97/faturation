-- What the prices of an article were and what they became. One row for each command that changed them; never changed or removed afterwards.
CREATE TABLE price_change(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  article_id TEXT NOT NULL REFERENCES catalog_item(id),
  date TEXT NOT NULL,
  user_name TEXT NOT NULL DEFAULT '',
  source TEXT NOT NULL DEFAULT '',
  price_before_minor INTEGER NOT NULL,
  price_after_minor INTEGER NOT NULL,
  discount_before_scaled INTEGER NOT NULL,
  discount_after_scaled INTEGER NOT NULL,
  tax_rate_before_scaled INTEGER NOT NULL,
  tax_rate_after_scaled INTEGER NOT NULL,
  cost_before_minor INTEGER NOT NULL,
  cost_after_minor INTEGER NOT NULL);
CREATE INDEX price_change_change ON price_change(change_no, id);
CREATE TRIGGER price_change_no_update BEFORE UPDATE ON price_change BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER price_change_no_delete BEFORE DELETE ON price_change BEGIN SELECT RAISE(ABORT,'append-only'); END;
