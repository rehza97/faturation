# Backlog - everything NOT built yet

**This file is the single list of what is missing.** Rule: at the end of every piece of work, add what was left out, tick what was
finished, and say honestly what is built but not verified. The per-phase task lists are in `ROADMAP.md` and
`FOUNDATION_CHECKLIST.md`; this file also holds the loose ends that do not fit there.

Tags: **v1** = needed before the first shop uses it - **v2** = multi-PC / later - **verify** = built but not proven yet - **IMPORTANT** = the owner asked to come back to this later (listed first, in section 0).
Scope decision: v1 is local, one PC (`docs/adr/0008-v1-single-pc-scope.md`).

*Last updated: 2026-12-23 (after customers)*

Status report: `docs/report/status-report.pdf` (LaTeX, 6 pages: 1 plain-words page + 5 technical; rebuild steps in `docs/report/README.md`). Its hand-written tables
(all sections) must be reviewed whenever this file changes meaningfully.

---

## 0. IMPORTANT - come back to these (marked by the owner on 2026-12-23)
Left over from users and sign-in (ADR 0012). Nothing here is broken today; each item is a gap or an unproven point to close before the first shop uses the software.

**Missing features (all v1)**
- [ ] **IMPORTANT** Owner can unlock a locked account (today a lock only ends when its time runs out).
- [ ] **IMPORTANT** Owner can reset another user's password or PIN.
- [ ] **IMPORTANT** "Forgot the owner password" path. Today the recovery code (ADR 0010) is the only way back; decide the safe procedure.
- [ ] **IMPORTANT** Per-PC limit against guessing many different names (today the lockout is per account only).
- [ ] **IMPORTANT** Re-make old password hashes at sign-in when the rounds change (`PasswordHasher.NeedsRehash` exists, nothing calls it yet).
- [ ] **IMPORTANT** Force a new user to change the first PIN or password at their first sign-in.
- [ ] **IMPORTANT** Count wrong current-secret attempts in `ChangePassword` toward the lockout (today the refused command is rolled back, so they are not counted).

**Built but not proven (verify)**
- [x] No screen and no link between the App and the Service: DONE 2026-12-23 (ADR 0013). The real App was driven by UI Automation against a real console Service: first-run, recovery code, add cashiers, lockout, restart. Still unproven: a real person at a real counter, a small or touch screen, the installed Windows service together with the App (needs administrator).
- [ ] **IMPORTANT** Equal answer time for unknown names versus wrong secrets holds by construction (one hash each) but was never measured.
- [ ] **IMPORTANT** Real Windows service test (`service-test.ps1`, run as administrator) not re-run after the sign-in step.
- [ ] **IMPORTANT** Hash speed measured on the development PC only; a cheap shop PC may be 2 to 4 times slower. The owner chose to KEEP 100 000 rounds (about 0.27 s here) on 2026-12-23: do not change it unless a real shop PC makes sign-in feel slow.

**Left over from the App-to-Service link and screens (ADR 0013), marked by the owner on 2026-12-23**
- [ ] **IMPORTANT** No real person has used the screens yet, and no small or touch screen was tried (only driven by UI Automation on the development PC).
- [ ] **IMPORTANT** The pipe permissions for a second Windows user were checked by reading the rules, not with a real second account (E04).
- [ ] **IMPORTANT** The installed Windows service together with the App was never run (needs an administrator); `service-test.ps1` was not re-run since step 3.
- [ ] **IMPORTANT** The "update needed" screen only tells the person to update; there is no updater yet.

**Left over from products and stock (ADR 0014), marked by the owner on 2026-12-23**
- [ ] **IMPORTANT** Real catalogue size not tried: the screen was seen with 2 products and the tests with 150 random movements; the list loads everything at once.
- [ ] **IMPORTANT** No touch or small screen, no real barcode scanner, no label printing, and no person has used the products screen.
- [ ] **IMPORTANT** The 19 % default tax and the rounding rule (6a, 6b) are only proposals until the accountant confirms them.
- [ ] **IMPORTANT** The negative-stock policy can only be changed in code (`StockSettings`); no screen for it yet.

**Left over from customers (ADR 0015), marked by the owner on 2026-12-23**
- [ ] **IMPORTANT** Real customer list size not tried (4 customers seen on screen); the list loads everything at once.
- [ ] **IMPORTANT** Accented and Arabic names were not typed on a real keyboard; no touch or small screen; no person has used the customers screen.
- [ ] **IMPORTANT** Customer balance, statement and purchase history do not exist yet (they need invoices and payments).
- [ ] **IMPORTANT** Buyer fields for formal invoices (national ID, tax number) must be confirmed with the accountant before invoices are issued (blueprint 7B).

---

## A. Decisions waiting for the owner
Answered on 2026-12-21: minimum Windows = **10/11 only** (ADR 0004); SQLCipher = **free community build**, release still blocked until
version + licence are recorded (ADR 0005); screens = **plain WPF** (ADR 0003); **all cloud parts stay in v1** (ADR 0008).

Answered on 2026-12-21 (second round, ADR 0009): taxes are **configurable settings**; invoice numbers are **one continuous series per year**;
records are **kept forever**; **existing licences keep their sold terms** when a plan is edited.

| # | Still to confirm | Who | Blocks |
|---|---|---|---|
| 6a | Actual tax values: VAT rates and the stamp-duty rule (rate, thresholds) | accountant | P2-P3 |
| 6b | Rounding rule (proposal: round each line half-up to the centime; total = sum of lines) and scale factors (quantity x1000, tax rate x100) | owner | P2-P3 |
| 7 | Before the first release: record the exact SQLCipher package version, licence text and support status in ADR 0005 | owner / me | first release |

## B. v1 - not built yet
### Desktop foundation (see FOUNDATION_CHECKLIST.md for tests/IDs)
- [x] DPAPI-protected database key + recovery key (E01 E02 E58 E59) - done 2026-12-23, ADR 0010. Left: first-run screen that shows the recovery code and calls `ConfirmRecoveryCodeSaved`; key rotation
- [x] Command pipeline: command id, receipt, one transaction, audit, permissions (E16 E18 E19 E29 E42 E122) - done 2026-12-23, ADR 0011. Left: chained integrity MAC on audit lines; sync outbox row inside the transaction; the App must send each command's content in one stable text form
- [x] Version handshake app / pipe protocol / schema (E63 E128); connection state incl. "outcome unknown" (E121 E122) - done 2026-12-23, ADR 0013. Left: E129 (blocking incompatible commands with update guidance once the updater exists); the "update needed" screen only tells the person to update, it does not start an update; LAN/TLS transport and pairing (v2)
- [x] Users, roles, password hashing, lockout, session timeout (E05 E09); first-run setup shop + owner (E111) - service side done 2026-12-23, ADR 0012. Left (all v1): owner unlocks a locked account; owner resets another user's password; "forgot the owner password" path (the recovery code is the only way back today); per-PC throttle against guessing many names; re-make old hashes at sign-in (`NeedsRehash` exists, nothing calls it); force a new user to change the first PIN; count wrong `ChangePassword` attempts toward the lockout; sign-in, first-run and users screens are DONE (ADR 0013). Still missing on the users screen: change role, reset password or PIN, unlock; tap-to-pick user tiles at sign-in (typed names today); tune hash rounds on the slowest shop PC (100 000 now)
- [ ] Screens, left over from step 4 (ADR 0013): tap-to-pick user tiles at sign-in; keyboard shortcuts; check layout on a small or touch screen; a "Signaler un problème" link on the error and wait screens; show the connection state with a colour; an auto-update prompt when the service says `client_incompatible`; pipe ownership check (the first pipe instance flag is not set, so a program started earlier by an administrator account could squat the name; low risk, closed by installer ACLs)
- [ ] Licence client: activate, DPAPI-stored entitlement, offline verify, `LicenseState` (warn_only / block_selling / read_only), offline-grace counter (E47 E76-E79)
- [ ] Updater: check at start, owner approval, signature + installer hash, never mid-session / open drawer, backup before migration, mandatory-release postponement (7 days), report update events (E63 E129)
- [ ] Local backup + verified restore; sync outbox in the same transaction; uploader; daily snapshot; "last backup" visible (E42 E47-E54 E58 E59 E70 E110)
- [ ] Support bundle export; health screen; support session (E130)
- [ ] Shop business date + clock-rollback detection (E22); date/number formatting; "Signaler un problème" button
- [ ] Test helper: temporary encrypted database
- [ ] Screens and handlers must start adding breadcrumbs and failing-action `context` to error reports
### Cloud
- [ ] Sync ingest with signed acknowledgement; backup upload (quota, atomic write); restore flow (E80-E84)
- [ ] Update check honours the plan's `updates_until_term_end` (security fixes always allowed)
- [ ] Admin pages still placeholders: Shops, Backups, Restores
- [ ] Production setup: real secrets, HTTPS (nginx config is a stub), off-server copy of backups and dumps, non-root Celery worker
- [ ] Error-report contract text incl. personal-data wording (Algerian law 18-07); dumps contain personal values - encrypt or restrict
### Installer
- [ ] Run end to end on a clean Windows 10/11 VM (E64 E65 E66 E111 E112)
- [ ] Silent install, code signing, dedicated service account (today LocalSystem), upgrade test
### Business phases (not started)
- [ ] Tax settings screen, yearly invoice counter inside the issue transaction, stamp-duty rule (ADR 0009) - part of P2/P3
- [x] P2 products and stock (ADR 0014) - done 2026-12-23: products and services, receive stock, correct stock with a reason, append-only history, negative stock allowed with a warning, search by name, code or barcode, cashier read-only. Left (all v1 unless noted):
  - [ ] Stocktake (count the shop, review differences, approved adjustment)
  - [ ] Per-product movement history screen (the data is stored; no screen reads it)
  - [ ] Cashier "request" and manager "approve" for receipts and corrections
  - [ ] Purchase cost and margin; product categories and units; CSV import of a catalogue
  - [ ] Barcode scanner input test with a real scanner; label printing
  - [ ] Screen to change the negative-stock policy (`StockSettings` is code-only today)
  - [ ] Real tax rates and the rounding rule (6a, 6b) with the accountant; the 19 % default is only a proposal
  - [ ] Paging for a very large catalogue (the list loads everything)
  - [ ] Stock deduction by sales, returns, damaged goods, several locations (P3 and later)
- [x] P2 customers (ADR 0015) - done 2026-12-23: create (cashier too), change and switch off (manager/owner), automatic or typed code, search by name/code/phone, private notes hidden from cashiers. Left (all v1 unless noted):
  - [ ] Customer balance, statement, purchase history and payments tabs (need invoices and payments)
  - [ ] Change a customer's code; merge duplicate customers; CSV import of customers
  - [ ] Per-customer credit limit
  - [ ] Log who read the private notes
  - [ ] National ID / tax number fields for formal invoices (confirm the buyer fields with the accountant, blueprint 7B)
  - [ ] Refuse a switched-off customer on a new sale (done in the invoice step)
- [ ] P3 invoicing - P4 cash drawer and customer credit - P5 reporting - P7 QA and deployment (148 acceptance tests E01-E148)

## C. Deferred to v2 (multi-PC)
- [ ] TLS LAN server beside the named pipe; authenticated typed RPC
- [ ] Terminal pairing: single-use invite, fingerprint check, per-device credential (E112-E118); cloud "enroll"
- [ ] Client-only installer mode (script exists, untested); several seats per licence in practice
- [ ] Client PCs send error reports through the main PC instead of straight to the cloud
- [ ] Host-first updates across PCs; incompatible-client blocking (E128)
- [ ] Remote-cashier connection loss handling over the LAN

## D. Built but NOT verified (be honest about these)
- verify - Admin panel pages (Plans, Customers, Licenses, Devices, Login/2FA, Releases, Errors, Security, Audit) compile but were **never opened in a browser**
- verify - Installer script compiles; never executed (service registration, ACLs, installation id)
- verify - The WPF window WAS launched and driven by UI Automation on 2026-12-23 (screenshots read), on the development PC only, against a console Service on a scratch folder; not by a human, not on a touch or small screen. The Service DID run as a real Windows service on 2026-12-23 (register, start, stop, start again, delete; as LocalSystem, DPAPI key created and reused, database opened, clean stop). Not covered by that run: the installer's folder permissions, running under a dedicated service account, and a Windows restart
- verify - Pipeline under a real process kill (2026-12-23): 40 hard kills of a saving process + 10 deaths inside a transaction, then integrity check, no partial save, every acknowledged command present, replay after restart. NOT proven: an OS-level power loss or a dying disk (a process kill does not test disk flushing; the setting is synchronous=FULL). The kill harness is a scratch tool, not part of the test suite
- verify - Sign-in over the real pipe and screen works (2026-12-23). Equal timing for unknown vs known names holds by construction (one hash each), it was not measured. Hash speed measured on the development PC only (100 000 rounds = about 0.27 s); a cheap shop PC may be 2 to 4 times slower
- verify - Customers (2026-12-23): 31 UI Automation checks on the development PC (add with automatic and typed code, duplicate code, bad phone, edit, switch off, search by phone and code, cashier read-only without notes, cashier adds, restart keeps all). NOT proven: a real customer list size (4 customers seen), accented or Arabic names typed on a real keyboard, a touch or small screen, a human using it
- verify - Products and stock (2026-12-23): 26 UI Automation checks on the development PC against a console Service (add, bad price, duplicate barcode, service item, receive, correct, negative stock, search, cashier read-only, restart keeps stock). NOT proven: a real catalogue size (the list was tried with 2 products on screen and a 150-movement loop in tests), a touch or small screen, a real barcode scanner, label printing, a human using it
- verify - Data-folder permissions (SYSTEM/Administrators only) that protect `db.key` come from the installer, which never ran; E01 is proven for the key file contents, not for the folder ACL
- verify - Recovery on a really different PC (E59) is tested by imitating another PC with a different DPAPI purpose text, not on a second machine
- verify - Redis/Celery beat jobs ran for minutes only; no long-run test
- verify - Seat cap race tested with 8 parallel activations on Postgres, not with the lock removed as a control
- verify - Admin portal "Apply plan terms" button (calls `apply-plan-terms`): the endpoint is tested, the button builds but was not clicked through
