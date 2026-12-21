# ADR 0006 - Product policies: licence plans, expiry, offline grace, error reports, updates

- **Status:** accepted by the project owner on 2026-12-20, including the three points that were marked *(confirmed)*
- **Date:** 2026-12-20

## Context
Four behaviours decide how the app feels to a shop and how we support it. They must be configurable by the admin, not hard-coded.

## Decisions

### 1. Licence plans are defined by the admin
The admin panel creates **licence plans** (types). A plan holds:

| Setting | Meaning |
|---|---|
| Name | e.g. "Starter", "Pro" |
| Seats | how many PCs may be activated |
| Term | duration (e.g. 12 months) or perpetual |
| **Expiry mode** | what happens after the term ends and the post-expiry grace days pass (see 2) |
| Post-expiry grace days | days after the end date before the expiry mode applies |
| **Offline grace days** | how long a PC may run without reaching the cloud (see 3) |
| Update entitlement | updates released up to the end date; security fixes always allowed |

Each licence points to one plan. The values are copied into the **signed entitlement**, so the PC enforces them offline and cannot edit them (E76).

### 2. Expiry mode: all three are supported, chosen per plan
| Mode | After expiry (+ grace) |
|---|---|
| `warn_only` | Everything works. A permanent banner asks to renew. |
| `block_selling` | New sales/invoices are refused. Everything needed to wind down still works: collect debts, refunds and returns, stock work, close the drawer, reports, backup/export. |
| `read_only` | Nothing is written except closing an open drawer, backup/restore and licence activation. Viewing and exporting still work. |

**Never, in any mode:** delete or hide data (E77), block backup or export, block closing an open drawer, block renewal/activation.

### 3. Offline grace is per plan
"Days since the last successful online verification." When it runs out the PC applies the plan's expiry mode ("verification overdue"). It is a different clock from the subscription end date. A visible counter shows days left once fewer than 7 remain. *(confirmed: two separate clocks)*

### 4. Error reports are always on
- Always sent; the licence contract states it. No opt-out setting.
- A report contains: the error and stack, the **recent user steps** (breadcrumbs), and the **values involved in the failing action**.
- **Secrets are always redacted** and never leave the PC: passwords, keys, tokens, activation secrets, pairing codes, photo bytes.
- Personal values (customer name, phone, amounts) are kept so the bug can be reproduced, but only the `owner` and `support` admin roles can see them, and they are deleted after **90 days**. *(confirmed)* Implemented in the cloud: secrets-only redaction, a `context` field, owner/support-only viewing with an audit entry per view, 90-day retention.
- If the PC is offline or locked, reports wait in a local queue and upload later.
- Local data-protection law (Algeria: law 18-07) should be checked when the contract text is written.

### 5. Updates are owner-approved
- At PC start the app/service checks for updates (when online) and shows a **notification**.
- Only the **owner** can approve. Cashiers see nothing, or only "an update is pending".
- Installing never happens mid-session: not while a cash drawer is open or a command is running. The host updates first, then clients.
- A backup is taken before any migration; failure stops and rolls back (E63, E129).
- *(confirmed)* a **mandatory** release may be postponed at most **7 days**, after which the plan's expiry mode does NOT apply (the release is never blocked outright) but the owner gets a blocking reminder at every start.

## Consequences
- Cloud: add a `license_plans` table and admin pages; extend the entitlement with `expiry_mode`, `grace_days`, `offline_grace_days`.
- Telemetry: the schema gains a `context` field (values) and secret-only redaction replaces the current blanket masking of numbers and emails.
- Desktop: one `LicenseState` object drives every screen's behaviour, so the rules live in one place.
