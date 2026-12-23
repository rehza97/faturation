# Facturation.Data - the encrypted database

**Purpose:** save and load Core objects in the SQLCipher database. Owns the SQL.

**Depends on:** Core. **Used by:** Service (and tests).

## Layout
- `ShopDatabase.cs` - opens the encrypted file (WAL, foreign keys, busy timeout) and applies migrations.
- `Keys/` - the database key: made at first start, locked with Windows DPAPI (`db.key`), plus a recovery code and `recovery.wrap` for a replacement PC. Start with `DatabaseKeyStore.cs`; the reasons are in `docs/adr/0010-database-key-custody.md`. If the database exists but the key is unreadable, it stops and changes nothing.
- `Migrations/NNN_name.sql` - numbered scripts, each applied exactly once, in order. **Never edit a script that has shipped; add a new one.**
- `Repositories/` - one class per aggregate; parameterised SQL only. Today: `CommandReceiptRepository` (retry memory), `AuditRepository` (append-only audit trail), `CatalogRepository` (products), `StockRepository` (stock ledger and balance, ADR 0014), `CustomerRepository` (customer profiles, ADR 0015), `NumberSeriesRepository` (invoice numbers per year, customer codes), `DocumentRepository` (invoices and their frozen lines, newest first), `PaymentRepository`, `CustomerAccountRepository` (what a customer owes), `CashSessionRepository` (drawer session and cash movements) (ADR 0017). Every money table is append-only: triggers refuse changes and deletes. Both list one page at a time and search inside the database with the `fold` function (lower case, no accents; ADR 0016).
- `Unit/UnitOfWork.cs` - the transaction wrapper used by the command pipeline: commit saves everything, dispose without commit undoes everything.
- `Backup/` - consistent snapshots of the live database.

## Never
- Contain business rules (those are in Core).
- Build SQL by joining strings with user input.
- Be called by the App.

## Tests
`tests/Facturation.Tests/Data` - against a real temporary encrypted file, never a mock.
