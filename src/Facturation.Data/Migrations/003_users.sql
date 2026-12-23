-- Sign-in state and safer usernames. Users are never deleted: deactivating keeps their history (blueprint model rules).
ALTER TABLE app_user ADD COLUMN failed_count INTEGER NOT NULL DEFAULT 0;
ALTER TABLE app_user ADD COLUMN lockout_level INTEGER NOT NULL DEFAULT 0;
ALTER TABLE app_user ADD COLUMN locked_until TEXT;
ALTER TABLE app_user ADD COLUMN deactivated_at TEXT;
-- "Amine" and "amine" are the same person at a counter.
CREATE UNIQUE INDEX app_user_username_nocase ON app_user(shop_id, lower(username));
