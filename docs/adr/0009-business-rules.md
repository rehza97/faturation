# ADR 0009 - Business rules decided for v1: taxes, numbering, retention, plan edits

- **Status:** accepted by the project owner on 2026-12-21 (the values marked *to confirm* need the shop's accountant)
- **Date:** 2026-12-21

## Decisions

### 1. Taxes are settings, not code
Tax rates and the stamp-duty (droit de timbre) rule are **configuration**. They are never hard-coded, so a change in the law is a settings
change, not a new release. Starting values to confirm with an accountant: VAT (TVA) standard 19%, reduced 9%, exempt 0%; stamp duty on
cash-paid invoices (rate and thresholds *to confirm*). Rates used on an issued document are copied onto it and never change afterwards.

### 2. Invoice numbering
One **continuous series per year, never reused**, e.g. `2026-000123`. No gaps: a cancelled or discarded document keeps its number and is
corrected with a credit note (blueprint 7). Draft documents have no number. The counter is incremented inside the same transaction as the
issue, so two simultaneous issues can never share a number.

### 3. Retention: keep forever
Invoices, payments, stock movements, audit entries and financial events are **never deleted automatically**. (The owner chose this over a
10-year limit.) Consequence: the database only grows, so backup size and restore time must be monitored, and the diagnostic data
(logs, error reports, 90 days) is the only data with an expiry.

### 4. Number storage (scale factors) - default, owner may change
Money: whole centimes (already built). Quantities: whole thousandths (3 decimals, so 1.250 kg is 1250). Tax rates: hundredths of a percent
(19.00% is 1900). Rounding rule for a line and for the document total: *to confirm* (proposal: round each line half-up to the centime,
document total is the sum of the rounded lines).

### 5. Licence plan edits do NOT change existing licences
A licence **keeps the terms it was sold with**. Editing a plan only affects licences created afterwards. Changing an existing licence is a
deliberate admin action ("apply current plan terms"), written to the audit log, which bumps the entitlement version.

## Consequences
- **Done (2026-12-21, migration 0004):** the licence stores the terms it was sold with (plan name, seats, term, expiry mode, post-expiry
  grace, offline grace, updates rule) and signs from that copy. `POST /admin/licenses/{id}/apply-plan-terms` (owner only, audited with the
  old/new values) copies the plan's current terms and bumps `entitlement_version`; the sold end date is kept. Renewing uses the licence's own
  term. Existing licences were filled from their plan by the migration, so nothing changed for them.
- Tax configuration, the numbering counter and the stamp-duty rule become part of the shop settings in phase P2/P3.
