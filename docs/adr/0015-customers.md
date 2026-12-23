# ADR 0015 - Customer profiles

- **Status:** proposed by me on 2026-12-23; the owner chose who may do what, the fields and the code style
- **Date:** 2026-12-23

## Context
A partial payment or a sale on credit must point at a named customer profile (blueprint 7B), and issued documents keep their own copy of the customer's name (E10). The `customer` table has existed since migration 001. This step adds the profile itself: create, change, switch off, list, search. The money side (account entries, balance, debt collection) is NOT here: nothing can post to it before invoices and payments exist, so its append-only ledger arrives with them.

## Decision
- **Owner choices (2026-12-23):** a cashier may CREATE a customer (a credit sale must not be blocked at the till); only Manager and Owner may CHANGE or switch off an existing one; fields = code, name, phone, address, notes; codes are automatic ("C-0001", "C-0002") unless a person types one.
- **Two commands:** `CreateCustomer` (lowest role Cashier) and `UpdateCustomer` (lowest role Manager), so the permission table stays the one place that says who may do what. A cashier's try to update is refused and audited. Everyone signed in can list.
- **Notes are private.** The service leaves the notes out of the `ListCustomers` answer for a cashier (checked on the wire text, not only on the object); the screen also hides the field. A cashier's new-customer form never sends notes. Notes, names, phones and addresses never appear in audit lines, logs or error reports (tested; checked again in a real run).
- **Codes:** letters, digits, "-" and "_", 1 to 32 characters, unique per shop ignoring letter case (database index plus a clear refusal). Automatic code = highest "C-" number + 1, at least 4 digits, chosen inside the same transaction as the insert (the service is the single writer, so two creates cannot get the same number). A typed "C-0007" moves the counter on. The code never changes after creation.
- **Never deleted:** a customer is switched off (`active = 0`). Old documents keep pointing at it and it stays in the list marked "Désactivé" (E12). Refusing a switched-off customer on a NEW sale is enforced in the invoice step.
- **Limits:** name 1-120 characters; phone 6-20 characters of digits, spaces and + - ( ) .; address up to 200; notes up to 500 (line breaks allowed in notes only).
- **Reading over the pipe:** one new operation `ListCustomers`, additive, so the RPC version stays 1.

## Consequences
- The list loads every customer at once (fine for a few thousand).
- No balance, history or credit limit yet; the screen will gain those tabs with invoices and the cash/credit step.
- Changing a code, merging duplicates and importing customers are not offered.

## Found while testing
- A first test expected "invalid payload" for a create request that carried extra update fields; the extra fields are simply ignored and the name was valid, so the create succeeded. The test now checks each command with payloads that are broken for it.
- A mutation that made the duplicate-code check unreachable did not compile (warnings are errors); it was redone as a condition that never holds, and a test caught it.
