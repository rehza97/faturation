# ADR 0017 - Invoice and payment

- **Status:** proposed by me on 2026-12-23; the owner chose the five points under "Owner choices"
- **Date:** 2026-12-23

## Context
This is the first step that moves money. A sale must give an invoice that nobody can change, with a number that is never skipped or reused, take the goods out of stock, record how it was paid, charge a named customer's account for anything unpaid, and put cash payments in the drawer, all or nothing (blueprint rules 1 to 7, tests E10 E13 to E20 E22 E23). The load test of ADR 0016 also left three speed follow-ups that belong to this step.

## Owner choices (2026-12-23)
- **Drawer:** a minimal session now (open with a float; a cash payment adds one movement). Closing, counting, expenses, withdrawals and discrepancy come next.
- **Stamp duty:** left out of Beta 0.1 and marked IMPORTANT in the backlog.
- **Drafts:** the basket lives on the screen; "Encaisser" sends ONE command with every line and payment. No drafts stored in the service.
- **Prices include tax (TTC).** Nothing is added on top.
- **Payment at the sale only.** Collecting a debt later is the first thing after the drawer.
- Already decided before: stock may go below zero (a sale is never refused for that), one continuous number per year, money in centimes.

## Decision
- **One command, one transaction.** `IssueInvoice` (lowest role Cashier) carries customer, lines and payments. The handler checks everything first and writes only after the last check passed: the invoice number, the invoice and its frozen lines, one negative `Sale` stock movement per stock-tracked product (the same product on two lines is added up first), the payments and what each settles, the customer account entries, and one cash movement per cash payment. Any refusal leaves nothing behind (tested by comparing the row counts before and after), and a failure in the middle rolls everything back (tested with a trigger that breaks the last insert).
- **Numbers.** `number_series` holds one counter per shop, kind and key; invoices use key = year, so `2026-000123`. The number is taken inside the sale's transaction, so a refused or failed sale gives it back (no gap) and 40 sales sent from 8 threads got 1 to 40 exactly once (E17). A clock whose YEAR is earlier than the last invoice's year is refused with `clock_rollback` (E22); the first invoice of a new year starts at 000001.
- **Frozen.** Each line stores the name, SKU, quantity, price and tax rate as sold; the invoice stores the customer's name and code and the shop's legal name. Changing the product or the customer later changes nothing on it (E10). The database itself refuses UPDATE and DELETE on invoices, lines, payments, allocations, account entries, cash movements and stock movements (triggers; a test tries each one, E20). A correction will be a credit note, a later step.
- **The service does the arithmetic.** `InvoiceCalculator` (Core, no database) works in `decimal`: line total = quantity x price rounded half-up to the centime; line tax = total x rate / (100 % + rate) rounded half-up; invoice total and tax = sums of the rounded lines, so the printed lines always add up. Limits: 1 to 200 lines, quantity above 0 and up to 1 000 000, one line or the whole invoice up to 1 000 000 000,00 DA (anything above is `total_overflow`, E15), rate 0 to 100 %. The screen sends the product, the quantity and the price it showed; if the catalogue price is different the sale is refused with `price_changed`, so an old screen cannot sell at an old price. The screen shows only amounts the service worked out (`PreviewInvoice` runs the same calculator and writes nothing).
- **Payments.** `Cash`, `Card`, `Bank`; up to 10 per sale. Anything not paid needs a named, active customer (E23): an anonymous sale must be paid in full. Paying more than the total is refused (`overpaid`); on the screen a cash amount above what is due is recorded as the amount due and the change is shown. A cash payment needs an open drawer session (`no_open_session`, nothing written) and adds exactly one `cash_movement` in the same transaction.
- **Customer account.** For a named customer the sale adds `+total` and each payment adds `-amount`, so the balance is the sum of the rows (indexed). The customers screen shows it.
- **Drawer.** `OpenCashSession` (lowest role Manager), one open session per shop (also enforced by a partial unique index), float 0 to 10 000 000,00 DA. A cashier can sell but not open the drawer; the refusal is audited.
- **Reading.** Four new pipe operations, all additive (RPC version stays 1): `ListInvoices` (paged, newest first, search by number or customer name ignoring case and accents), `GetInvoice` (with lines), `GetCashSession`, `GetCustomerBalance`, plus `PreviewInvoice`. Any signed-in role may read them.
- **Speed follow-ups from ADR 0016, done here:** an empty search is a plain `count(*)` with the name index; a text search reads the table once (window function) instead of twice; customer codes come from a counter (`number_series`, kind `customer`; a typed `C-0007` moves it on; migration 007 seeds it from existing codes), so creating a customer no longer reads every customer. The invoice list uses an index that already holds the newest-first order. Every new query has an `EXPLAIN QUERY PLAN` test.

## Measured (development PC, encrypted database, 100 000 products + 100 000 customers + 100 000 invoices of 3 lines)
| | before (ADR 0016) | now |
|---|---|---|
| first page of 100 products | 180 ms | 53 ms |
| last page of products | 235 ms | 120 ms |
| text search matching one product | 1 252 ms | 491 ms |
| text search matching every product | 354 ms | 477 ms |
| first page of 100 customers | 162 ms | 45 ms |
| customer search by phone part | 453 ms | 561 ms |
| till scan (barcode or SKU) | 0.11 ms | 0.10 ms |
| create a customer | 553 ms (at 500 000) | 9 ms (at 100 000) |
| first page of 100 invoices | - | 100 ms |
| last page of invoices | - | 192 ms |
| invoice search by number | - | 1 030 ms |
| invoice search by customer name (10 000 matches) | - | 585 ms |
| balance of a customer with 10 000 entries | - | 39 ms |
| issue a real sale (full safe-save) | - | 4 ms |
| database quick integrity check | 1.9 s | 4.7 s |

Adding the 100 000 invoices (600 000 rows) took 90 s. A page of 200 invoices is far below the 1 MB limit (tested: under 200 KB with long names).

## Consequences / honest limits
- **The target "a text search at most 300 ms at 100 000 rows" was NOT met** (about 480 ms). Searching for words is still a scan that folds each name; the search matching everything and the phone search did not get faster. The empty search and the first pages did. Invoice search by number takes a second at 100 000 invoices: it needs a fast path for numbers (a prefix match on the indexed number). Both are in the backlog. The 500 000 tier was not re-run for products or invoices.
- Nothing prints; no change is recorded when a customer overpays; the stamp duty is missing; the 19 % default and the rounding rule are not confirmed by an accountant (all IMPORTANT in the backlog).
- The business date is the Windows local date; only a move to an earlier year is detected (E22 is partly met).
- The financial-event chain and the sync outbox are still not written by any command.
- The migration SQL that seeds the customer counter from existing codes was written but not run on a database that already had customers; the tested fallback is a loop that skips a code that already exists.

## Found while testing
- With eight menu buttons the top bar overflowed and the user name, which was allowed to wrap, grew into a bar half the window high. The name moved to the bottom bar, the buttons are smaller, and the real run was repeated.
- A window-function search returns the match count with each row; a page past the last match has no rows, so that case runs a separate count.
- Seven deliberate breaks of the handler, the rules and the migration (no stock movement, a reused number, cash without a session, an anonymous debt, a missing trigger, no price check, duplicate lines not added up) were each caught by at least one test; the files were restored.
