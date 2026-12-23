-- Customer profiles (ADR 0015). The table exists since 001; this adds the optional fields and a case-insensitive unique code.
ALTER TABLE customer ADD COLUMN address TEXT;
ALTER TABLE customer ADD COLUMN notes TEXT;
ALTER TABLE customer ADD COLUMN created_at TEXT;
ALTER TABLE customer ADD COLUMN updated_at TEXT;
-- "C-0001" and "c-0001" are the same code at a counter.
CREATE UNIQUE INDEX customer_code_nocase ON customer(shop_id, lower(customer_code));
