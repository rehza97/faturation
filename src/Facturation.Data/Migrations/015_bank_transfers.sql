-- The two lines of a move between two bank accounts name the same transfer, so cancelling one cancels the other.
ALTER TABLE bank_line ADD COLUMN transfer_id TEXT;

-- Moves made before: written by one command (same change number), one after the other, with opposite amounts on two accounts.
UPDATE bank_line SET transfer_id = id
WHERE money_id IS NULL AND cancelled = 0 AND amount_minor < 0 AND EXISTS(
  SELECT 1 FROM bank_line o WHERE o.shop_id = bank_line.shop_id AND o.number = bank_line.number + 1 AND o.change_no = bank_line.change_no
    AND o.money_id IS NULL AND o.cancelled = 0 AND o.amount_minor = -bank_line.amount_minor AND o.account_id <> bank_line.account_id);
UPDATE bank_line SET transfer_id = (
  SELECT o.id FROM bank_line o WHERE o.shop_id = bank_line.shop_id AND o.number = bank_line.number - 1 AND o.transfer_id = o.id AND o.change_no = bank_line.change_no)
WHERE money_id IS NULL AND cancelled = 0 AND amount_minor > 0;

CREATE INDEX bank_line_transfer ON bank_line(shop_id, transfer_id) WHERE transfer_id IS NOT NULL;
CREATE TRIGGER bank_line_transfer_frozen BEFORE UPDATE ON bank_line WHEN NEW.transfer_id IS NOT OLD.transfer_id BEGIN SELECT RAISE(ABORT,'frozen'); END;
