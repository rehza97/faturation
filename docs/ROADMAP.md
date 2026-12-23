# Roadmap and progress

**v1 scope: local, one PC** (ADR 0008). Everything not built is tracked in [BACKLOG.md](BACKLOG.md) - update it at the end of every task.

Phases come from the blueprint (section 2). Tick items as they are finished **and tested**.

## Step 0 - Foundations (no features)
- [x] Shared build rules, strict warnings, mandatory XML docs
- [x] `.editorconfig` (naming and layout rules)
- [x] Project layout and enforced dependency rules (`Contracts` added)
- [x] Architecture, style, glossary, decision records, module READMEs
- [x] Platform project: paths, settings, logging, clock, French text, error reporting (checklist sections 1-2)
- [x] Cloud foundation: admin security, telemetry, releases, jobs, migration (see cloud/api)

## Foundation checklist
The cross-cutting must-haves (error reporting, sign-in, licensing, updates, backup) are tracked in [FOUNDATION_CHECKLIST.md](FOUNDATION_CHECKLIST.md).

## P0 - Feasibility  (decide before building on it)
- [x] Minimum Windows version decided: 10/11 only (ADR 0004)
- [x] SQLCipher package chosen: free community build (ADR 0005). Licence/version still to record before release
- [ ] TLS + SQLCipher prototype tested on the chosen minimum OS
- [x] Numbering (yearly series), retention (keep forever) and tax-as-settings decided (ADR 0009)
- [ ] Actual tax values and rounding rule confirmed with an accountant
- [ ] Quantity and tax-rate scale factors confirmed (default proposed in ADR 0009: x1000 and x100)

## P1 - Foundation (first thin slice: sign in -> create catalogue item -> see it)
- [ ] Paths, settings and logging (no secrets in logs)
- [ ] Database key protected by DPAPI
- [ ] Command pipeline: command ID, receipt, one transaction, audit, permission check
- [ ] Users, roles, password hashing
- [x] Service host with named pipe; App client (ADR 0013)
- [x] WPF shell: sign-in, main window, navigation (French) - sign-in, first-run, recovery code, home, users; navigation grows with each feature
- [x] First-run setup (shop + owner)

## P2 - Reference data and stock
- [x] Products and services, tax rate per product (ADR 0014)
- [x] Receive stock, correct stock with a reason, append-only stock history
- [x] Products screen with search; cashier read-only
- [x] Customer profiles: create, change, switch off, search; private notes (ADR 0015)
- [x] Next: P3 invoicing and payment (done, see below)

## P3 Invoicing - P4 Cash and credit - P5 Reports - P6 Cloud and licensing - P7 QA and deployment

### P3 (invoice and payment, ADR 0017)
- [x] Invoice with continuous yearly number, frozen lines, stock taken out, in one transaction
- [x] Payments (cash, card, bank), split payments, credit sale on a named customer's account, minimal drawer session
- [x] Till screen, invoice history, balance on the customer screen
- [ ] Next: cash drawer closing, counting, expenses and withdrawals (P4), then collecting a debt, backup/restore, licence screen

Detailed task lists for the later phases are added when the previous phase is done.


