-- What the owner allowed or took away for one person. Only differences from the role are stored, so a right added by a later version follows the role.
CREATE TABLE user_right (
    user_id TEXT NOT NULL REFERENCES app_user(id),
    right_key TEXT NOT NULL,
    allowed INTEGER NOT NULL CHECK (allowed IN (0, 1)),
    PRIMARY KEY (user_id, right_key)
) WITHOUT ROWID;
-- 1 while the person still uses a secret that the owner chose for them: they must choose their own first.
ALTER TABLE app_user ADD COLUMN must_change INTEGER NOT NULL DEFAULT 0;
