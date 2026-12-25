# Foundation checklist (desktop + the cloud pieces it needs)

Everything here must exist before feature phases P2-P5. Tick when **built and tested**.
Policies behind these items: `docs/adr/0006-product-policies.md`.

**Scope:** v1 is local, one PC (ADR 0008). Items tagged **[v2]** are deferred; every unbuilt item is also listed in `BACKLOG.md`.

Legend: **D** = desktop, **C** = cloud, **T** = acceptance tests from the blueprint matrix.

## 1. Base
- [x] D Paths and settings in one place (`AppPaths`, `AppSettings`; ports/options added when first needed)
- [x] D Logging: rotating local files, secrets never written
- [ ] D "Support bundle" export (zip of logs + health for the helpdesk)
- [x] D Clock: `IClock`, injectable, fake in tests
- [ ] D Shop business date and clock-rollback detection (T E22) - partly done in ADR 0017 (the business date is the Windows local date; an invoice is refused when the year is earlier than the last one). Still missing: the shop timezone setting and detecting a clock moved back inside the same year
- [x] D Simple manual wiring of services at startup (no framework): `App.StartDiagnostics`, `ServiceHost.StartDiagnostics`
- [x] D French resource strings (`Strings.resx` + `Texts.Get`) and dinar formatting
- [ ] D Date/number formatting for screens and printouts (with the first screens)
- [x] D Test helpers: fake clock, fake cloud, recording log, temp folder
- [ ] D Test helper: ready-made temporary encrypted database (with the command pipeline)

## 2. Error tracking and reporting  *(built first so every later bug is captured)*
- [x] D Global handlers: App (screen thread + any thread + tasks) and Service (any thread + tasks)
- [x] D Breadcrumbs: last 20 steps kept and attached to reports (screens/commands start adding steps as they are built)
- [x] D **Failing-action values** accepted with every report (`context`); command handlers fill it in as they are built
- [x] D Redact secrets before anything is stored or sent
- [x] D Durable local queue; upload when online; retry with backoff; App and Service never send the same report twice (ADR 0007)
- [ ] D "Signaler un problème" button with a free-text note (`ErrorReporter.ReportUserProblem` is ready; the button comes with the main window)
- [x] D Fingerprint = stable hash of kind + exception type + top 3 stack methods (same bug = same group)
- [x] C Telemetry accepts `context` (values); replace blanket number/email masking with secret-only redaction
- [x] C Restrict who can view values (owner, support); delete after 90 days
- [x] T report survives restart while offline; secret never present in a report; accepted by the real cloud (`LiveCloudTests`)

## 3. Keys and the command pipeline
- [x] D Database key protected by DPAPI; separate recovery key (T E01 E02 E58 E59)  _(ADR 0010; the first-run screen shows the code once and blocks until confirmed, ADR 0013)_
- [x] D Command pipeline: command ID, receipt, one transaction, audit, permission check (T E16 E18 E19 E29 E42 E122)  _(ADR 0011; no business handler yet)_
- [ ] D Version handshake: app, RPC and schema versions on every connection (T E63 E128 E129)
- [ ] D Connection state: connected / disconnected / outcome-unknown (T E121 E122)

## 4. Sign-in and terminal pairing
- [x] D Users, roles, salted password hashing, deactivate keeps history (T E09)  _(ADR 0012; users are created by an owner through the pipeline)_
- [x] D Lockout and rate limit after repeated failures; no secrets in logs (T E05)  _(per account; a per-PC throttle is in BACKLOG)_
- [x] D Session timeout and sign-out  _(30 min idle, 12 h absolute)_
- [ ] **[v2]** D Terminal pairing: short-lived single-use invite, fingerprint check, per-device credential (T E112-E118)
- [x] D First-run setup: shop + owner (T E111)  _(service side and screen done, ADR 0013)_

## 5. Licence plans, activation and offline entitlement
- [x] C `license_plans` table + admin pages (name, seats, term, expiry mode, grace days, offline grace days, update entitlement)
- [x] C Licence references a plan; entitlement carries the plan values, signed
- [x] C Endpoints: activate, validate, deactivate; seat cap is atomic, tested under a real Postgres race (T E71 E72 E73 E74 E75)  _(enroll = terminal pairing, built with section 4)_
- [x] C Admin: customers, licences (create from plan, renew, suspend, rotate key), devices (revoke). API contract: LICENSING_API.md
- [x] D Activate online; store entitlement protected by DPAPI; verify signature offline (T E76)  _(ADR 0026)_
- [x] D Re-verify on start and when reconnecting; offline-grace counter (T E47 E77 E78 E79)  _(ADR 0026)_
- [x] D `LicenseState` object: Active / OfflineGrace / Expired -> applies `warn_only`, `block_selling` or `read_only`  _(ADR 0026)_
- [x] D Screens and commands consult `LicenseState`; nothing else decides (T E77)  _(ADR 0026)_
- [x] D Renewal / re-activation always allowed; data never deleted  _(ADR 0026)_

## 6. Updates
- [x] C Release check requires an activated device (done) and honours plan update entitlement  _(ADR 0026)_
- [ ] D Check at PC start (when online); notification shown to the owner on sign-in
- [ ] D Owner approval; download; verify signature **and** installer hash
- [ ] D Install only with no open cash session and no running command (v1); host first, then clients **[v2]**
- [ ] D Backup before migration; stop and roll back on failure (T E63 E129)
- [x] D Report update events to the cloud (notified / downloaded / installed / failed)  _(ADR 0026)_
- [ ] D Mandatory release: bounded postponement, blocking reminder afterwards

## 7. Backup, restore and sync
- [ ] D Consistent snapshot of the live database; restore with verification (T E54 E58 E59 E70 E110)
- [ ] D Sync outbox written in the same transaction as the event (T E42)
- [ ] D Uploader: contiguous sequence, retry, no acknowledgement until durable (T E48-E53)
- [ ] D Daily snapshot; overdue snapshot on reconnect; "last backup" always visible (T E47 E53 E78)
- [ ] C Sync ingest, signed acknowledgement/checkpoint, backup upload with quota and atomic write (T E80-E84)

## 8. Installation and support
- [x] D Installer script: three modes, .NET 4.8 check, cloud address, installation id, folder rights, database folder lock-down, service registration. Compiles; `installer/README.md`
- [ ] D Installer tested end to end on a clean Windows 10/11 VM (T E64 E65 E66 E111 E112)
- [ ] **[v2]** D Client PCs send error reports through the main PC instead of directly to the cloud (needs the RPC layer, P1)
- [ ] D Health screen for the helpdesk: service, version, last backup, licence, connection
- [ ] D Time-limited, audited support session (T E130)

## Order of work
1 -> 2 -> 3 -> 4 -> 5 -> 6 -> 7 -> 8. Section 5 (cloud and desktop together) unlocks sections 6 and 7.
