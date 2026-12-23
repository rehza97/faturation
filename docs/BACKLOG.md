# Backlog - everything NOT built yet

**This file is the single list of what is missing.** Rule: at the end of every piece of work, add what was left out, tick what was
finished, and say honestly what is built but not verified. The per-phase task lists are in `ROADMAP.md` and
`FOUNDATION_CHECKLIST.md`; this file also holds the loose ends that do not fit there.

Tags: **v1** = needed before the first shop uses it - **v2** = multi-PC / later - **verify** = built but not proven yet.
Scope decision: v1 is local, one PC (`docs/adr/0008-v1-single-pc-scope.md`).

*Last updated: 2026-12-23 (after the command pipeline)*

Status report: `docs/report/status-report.pdf` (LaTeX, 6 pages: 1 plain-words page + 5 technical; rebuild steps in `docs/report/README.md`). Its hand-written tables
(all sections) must be reviewed whenever this file changes meaningfully.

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
- [ ] Version handshake app / pipe protocol / schema (E63 E128 E129); connection state incl. "outcome unknown" (E121 E122)
- [ ] Users, roles, password hashing, lockout, session timeout (E05 E09); first-run setup shop + owner (E111)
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
- [ ] P2 reference data and stock - P3 invoicing - P4 cash drawer and customer credit - P5 reporting - P7 QA and deployment (148 acceptance tests E01-E148)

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
- verify - Service has never run as a real Windows service; WPF window never launched by me
- verify - Pipeline: a power cut is simulated with exceptions and a dropped table, not by killing the process; no real business handler exists yet
- verify - Data-folder permissions (SYSTEM/Administrators only) that protect `db.key` come from the installer, which never ran; E01 is proven for the key file contents, not for the folder ACL
- verify - Recovery on a really different PC (E59) is tested by imitating another PC with a different DPAPI purpose text, not on a second machine
- verify - Redis/Celery beat jobs ran for minutes only; no long-run test
- verify - Seat cap race tested with 8 parallel activations on Postgres, not with the lock removed as a control
- verify - Admin portal "Apply plan terms" button (calls `apply-plan-terms`): the endpoint is tested, the button builds but was not clicked through
