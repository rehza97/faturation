-- Photos of goods that came back or were damaged (ADR 0023). The picture stands apart from its row, so lists never load pictures.

CREATE TABLE proof_photo(
  id TEXT PRIMARY KEY,
  shop_id TEXT NOT NULL REFERENCES shop(id),
  change_no INTEGER NOT NULL,
  date TEXT NOT NULL,
  user_name TEXT NOT NULL DEFAULT '',
  article_id TEXT NOT NULL REFERENCES catalog_item(id),
  document_id TEXT REFERENCES trade_document(id),
  count_id TEXT REFERENCES stock_count(id),
  CHECK(document_id IS NULL OR count_id IS NULL));
CREATE INDEX proof_photo_change ON proof_photo(change_no, id);
CREATE INDEX proof_photo_waiting ON proof_photo(shop_id, date) WHERE document_id IS NULL AND count_id IS NULL;

CREATE TABLE proof_photo_content(
  photo_id TEXT PRIMARY KEY REFERENCES proof_photo(id),
  jpeg BLOB NOT NULL);

-- A photo waits until the return or the count it belongs to is recorded. From then on it is proof: it neither changes nor goes away.
CREATE TRIGGER proof_photo_frozen BEFORE UPDATE ON proof_photo
WHEN OLD.document_id IS NOT NULL OR OLD.count_id IS NOT NULL OR NEW.article_id IS NOT OLD.article_id OR NEW.date IS NOT OLD.date OR NEW.user_name IS NOT OLD.user_name
BEGIN SELECT RAISE(ABORT,'frozen'); END;
CREATE TRIGGER proof_photo_no_delete BEFORE DELETE ON proof_photo WHEN OLD.document_id IS NOT NULL OR OLD.count_id IS NOT NULL
BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER proof_photo_content_no_update BEFORE UPDATE ON proof_photo_content BEGIN SELECT RAISE(ABORT,'append-only'); END;
CREATE TRIGGER proof_photo_content_no_delete BEFORE DELETE ON proof_photo_content
WHEN EXISTS(SELECT 1 FROM proof_photo p WHERE p.id = OLD.photo_id AND (p.document_id IS NOT NULL OR p.count_id IS NOT NULL))
BEGIN SELECT RAISE(ABORT,'append-only'); END;
