-- The shop's settings, by name (ADR 0018). A setting that was never saved has no row: the program then uses its first value.
-- Unlike money records a setting may change; who changed which names, and when, is in the audit trail.
CREATE TABLE shop_setting(
  shop_id TEXT NOT NULL REFERENCES shop(id),
  name TEXT NOT NULL,
  value TEXT NOT NULL,
  updated_at TEXT NOT NULL,
  actor_id TEXT NOT NULL REFERENCES app_user(id),
  command_id TEXT NOT NULL,
  PRIMARY KEY(shop_id, name));
