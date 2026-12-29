# Backlog - everything NOT built yet

**This file is the single list of what is missing.** Rule: at the end of every piece of work, add what was left out, tick what was
finished, and say honestly what is built but not verified. The per-phase task lists are in `ROADMAP.md` and
`FOUNDATION_CHECKLIST.md`; this file also holds the loose ends that do not fit there.

Tags: **v1** = needed before the first shop uses it - **v2** = multi-PC / later - **verify** = built but not proven yet - **IMPORTANT** = the owner asked to come back to this later (listed first, in section 0).
Scope decision: v1 is local, one PC (`docs/adr/0008-v1-single-pc-scope.md`).

*Last updated: 2026-12-29 (ADR 0034)*

Status report: `docs/report/status-report.pdf` (LaTeX, 6 pages: 1 plain-words page + 5 technical; rebuild steps in `docs/report/README.md`). Its hand-written tables
(all sections) must be reviewed whenever this file changes meaningfully.

---

## 0. IMPORTANT - come back to these (marked by the owner on 2026-12-23)
Left over from users and sign-in (ADR 0012). Nothing here is broken today; each item is a gap or an unproven point to close before the first shop uses the software.

**Missing features (all v1)**
- [x] Owner can unlock a locked account: done 2026-12-25 (ADR 0024).
- [x] Owner can reset another user's password or PIN: done 2026-12-25 (ADR 0024).
- [x] "Forgot the owner password" path: done 2026-12-25 (ADR 0024).
- [x] Per-PC limit against guessing many different names: done 2026-12-25 (ADR 0024).
- [x] Re-make old password hashes at sign-in when the rounds change: done 2026-12-25 (ADR 0024).
- [x] Force a new user to change the first PIN or password at their first sign-in: done 2026-12-25 (ADR 0024).
- [x] Count wrong current-secret attempts in `ChangePassword` toward the lockout: done 2026-12-25 (ADR 0024).

**Built but not proven (verify)**
- [x] No screen and no link between the App and the Service: DONE 2026-12-23 (ADR 0013). The real App was driven by UI Automation against a real console Service: first-run, recovery code, add cashiers, lockout, restart. Still unproven: a real person at a real counter, a small or touch screen, the installed Windows service together with the App (needs administrator).
- [ ] **IMPORTANT** Equal answer time for unknown names versus wrong secrets holds by construction (one hash each) but was never measured.
- [ ] **IMPORTANT** Real Windows service test (`service-test.ps1`, run as administrator) not re-run after the sign-in step.
- [ ] **IMPORTANT** Hash speed measured on the development PC only; a cheap shop PC may be 2 to 4 times slower. The owner chose to KEEP 100 000 rounds (about 0.27 s here) on 2026-12-23: do not change it unless a real shop PC makes sign-in feel slow.

**Found by the full review of 2026-12-25 (fixed 2026-12-29, except what is still open below)**
Proven with a test written for the review, not kept in the repository:
- [x] **v1** Return after a change of VAT rate: the return and its credit note take the rate of today, not the rate of the sale (sold with 1 520,00 of VAT, credited 720,00; the right amount is refused). `DocumentCommands.PrepareLines`, and `TradeLine` in the App - done 2026-12-29 (ADR 0033)
- [x] **v1** Cancelling a transfer between two bank accounts cancels one side only, so the total of the bank is wrong. `MoneyCommands.MoveBank` and `CancelBankLine` - done 2026-12-29 (ADR 0033)
- [x] **v1** A sale or invoice may carry any date from 2000 to 2100: a cashier could make invoice 001/26 dated 05/01/2001. `ShopWriter.ReadMoment`, `DocumentCommands.Record` - done 2026-12-29 (ADR 0033)
- [x] **v1** Stamp duty of an invoice made from several notes follows the payment mode of the first note only: the same two notes give 190,00 or 0,00 by their order. `DocumentCommands.MakeInvoice` (ask the accountant for the rule) - done 2026-12-29 (ADR 0033): counted on the notes paid in cash
- [ ] **IMPORTANT** Ask the accountant: stamp duty of an invoice made from several notes, of which some are paid in cash (ADR 0033 counts the cash ones only)
- [x] **v1** Bank accounts, bank lines, expenses and all money movements are sent to every signed-in person, also without the right; only the screens hide them. `ShopReader.Read` - done 2026-12-29 (ADR 0033)
- [x] **v1** Any Windows user of the PC can add files to `backups` (seen in the folder rights of the installed program). Fourteen files with a future date in their name make the service delete the real daily backups. `installer/facturation.iss`, `BackupFolder.RemoveOld` - done 2026-12-29 (ADR 0033)
- [ ] **verify** The new folder rights and the quoted service path were compiled and tried on a test folder, not installed (needs an administrator). Look at both after installing 0.1.4
Read in the code, not tried:
- [x] `REQUIRE_ADMIN_2FA` really blocks an administrator without a second factor - done 2026-12-29 (ADR 0029)
- [x] Only the address of the installers takes big files (700 MB); every other one takes 2 MB - done 2026-12-29
- [ ] Error reports need no proof of the PC, so invented ones can pause a release (`autohalt`)
- [x] The service is registered with a path without quotation marks (seen on the installed program); add them in the installer - done 2026-12-29 (ADR 0033)
- [ ] Turning the PC clock back still gives more days to a shop without a key. Since ADR 0031 this is only a shop made before 0.1.4, or a PC that was released

**Left over from the App-to-Service link and screens (ADR 0013), marked by the owner on 2026-12-23**
- [ ] **IMPORTANT** No real person has used the screens yet, and no small or touch screen was tried (only driven by UI Automation on the development PC).
- [ ] **IMPORTANT** The pipe permissions for a second Windows user were checked by reading the rules, not with a real second account (E04).
- [ ] **IMPORTANT** The installed Windows service together with the App was never run (needs an administrator); `service-test.ps1` was not re-run since step 3.
- [ ] **IMPORTANT** The "update needed" screen only tells the person to update; the updater (ADR 0026) works from Aide, Mises à jour, after a sign-in, not from that screen.

**Left over from products and stock (ADR 0014), marked by the owner on 2026-12-23**
- [ ] **IMPORTANT** Product list speed was measured with up to 500 000 products on the development PC (ADR 0016: first page 0.8 s, text search 4.8 s at 500 000, till scan 0.13 ms); not measured on a cheap shop PC or a slow disk, and the screen was only seen with a few products. Text search follow-ups are scheduled in the invoicing step.
- [ ] **IMPORTANT** No touch or small screen, no real barcode scanner, no label printing, and no person has used the products screen.
- [ ] **IMPORTANT** The 19 % default tax and the rounding rule (6a, 6b) are only proposals until the accountant confirms them.
- [ ] **IMPORTANT** The negative-stock policy can only be changed in code (`StockSettings`); no screen for it yet.

**Left over from customers (ADR 0015), marked by the owner on 2026-12-23**
- [ ] **IMPORTANT** Customer list speed was measured with up to 500 000 customers on the development PC (ADR 0016); the screen was only seen with 4. Creating a customer reads every code (553 ms at 500 000): moves to a counter in the invoicing step.
- [ ] **IMPORTANT** Accented and Arabic names were not typed on a real keyboard; no touch or small screen; no person has used the customers screen.
- [x] Customer statement and collecting a debt later: done 2026-12-25 (ADR 0021).
- [ ] **IMPORTANT** Buyer fields for formal invoices (national ID, tax number) must be confirmed with the accountant before invoices are issued (blueprint 7B). Invoices ARE issued now (ADR 0017) with the customer's name and code only.

**Left over from invoicing and payment (ADR 0017), 2026-12-23**
- [ ] **IMPORTANT** Stamp duty (droit de timbre) is NOT charged. The owner chose to leave it out of Beta 0.1. The rule and the rate must be confirmed with the accountant; it must be added before the first real cash invoice in a shop where the law requires it.
- [ ] **IMPORTANT** Tax: prices are tax-inclusive (TTC) and the tax of each line is cut out of the price and rounded half-up to the centime (the invoice total is the sum of the rounded lines). The 19 % default and this rounding rule (6a, 6b) are NOT confirmed by an accountant.
- [ ] **IMPORTANT** Printing (ADR 0022): a ticket was sent from its preview and without one through "Microsoft Print to PDF"; nothing was printed on PAPER yet, because the owner has no printer (2026-12-25). The roll, its cut and its margins on the real 80 mm printer, and A4/A5 through the Windows print window, are still to be seen.
- [ ] **IMPORTANT** Photos by phone (ADR 0023): the owner took photos with a real phone on 2026-12-25 and they arrived on the articles. The model of phone was not noted; the other kind (Android or iPhone) is still to be tried.
- [ ] **IMPORTANT** Photos by phone: the firewall rule was added with the button on the development PC (2026-12-25); the rule made by the installer was never tried. A PC without Wi-Fi and without a network has no way to add a photo: the setting must be turned off there.
- [ ] **IMPORTANT** What a till ticket must say by law in Algeria is not confirmed; ask the accountant.
- [ ] **IMPORTANT** No person has used the till. The sale screen is crowded at 1100 x 720 (the right side scrolls) and was never seen on a small or touch screen. It was driven by UI Automation only.
- [ ] **IMPORTANT** The starting value of the customer-code counter for a database that already had customers is set by SQL in migration 007; only the fallback loop that skips taken codes is tested, not the migration SQL itself.
- [ ] **IMPORTANT** The business date of an invoice is the Windows local date, with no shop timezone setting; a clock moved back inside the same year is not detected (only a move to an earlier YEAR is refused, E22).
- [ ] **IMPORTANT** Overpayment is refused and change is only displayed for cash: nothing records change given or a customer credit.
- [ ] **IMPORTANT** Invoice speed was measured with 100 000 invoices (ADR 0017), not 500 000. Text search over 100 000 rows takes about 0.5 s (the 300 ms goal was missed) and invoice search by number about 1 s: add a fast path for numbers and cheaper folding.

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
- [x] Users, roles, password hashing, lockout, session timeout (E05 E09); first-run setup shop + owner (E111) - service side done 2026-12-23, ADR 0012. Unlock, reset, forgotten password, guess limit, rehash and first PIN done 2026-12-25 (ADR 0024). Left: change a role; tap-to-pick user tiles at sign-in (typed names today); tune hash rounds on the slowest shop PC (100 000 now)
- [ ] Screens, left over from step 4 (ADR 0013): tap-to-pick user tiles at sign-in; keyboard shortcuts; check layout on a small or touch screen; a "Signaler un problème" link on the error and wait screens; show the connection state with a colour; an auto-update prompt when the service says `client_incompatible`; pipe ownership check (the first pipe instance flag is not set, so a program started earlier by an administrator account could squat the name; low risk, closed by installer ACLs)
- [x] Licence client: activation in the program, licence file locked for the PC, signature checked offline, 30 days without activation, days offline counted, blocking by plan, release of a PC (E47 E73 E76-E79) - built 2026-12-25, ADR 0026, tried with the real program against the server in Docker
- [ ] Licence, left out of ADR 0026:
  - [x] The key is asked at the first opening, before the shop exists; a trial is a free licence of 1 month - decided by the owner and done 2026-12-29 (ADR 0031)
  - [ ] A PC released less than 30 days after its shop was created can still sell until those days are over
  - [x] A month is a calendar month: 12 months end on the same date next year - done 2026-12-29 (ADR 0029). **Owner to confirm**; licences sold before keep their date
  - [x] Build for testers without activation, 90 days (`installer/build.ps1 -TesterDays 90`) - done 2026-12-25
  - [ ] Error reports of testers stay on their PC until a real server exists
  - [x] The tester installer was run on a real PC (new installation, not an upgrade); a full shop day was worked in the installed program - done 2026-12-25
  - [x] Installer 0.1.1 run by hand over 0.1.0 on a real PC: articles, debts and the installation identity were kept (no database change in this version) - done 2026-12-25
  - [ ] Small shop, built but not tried on a real machine: a ticket straight to a printer; a return without an old note at prices with tax (covered by a service test only)
  - [x] "Petit magasin": ticket, prices with tax, no window after a sale; supplier by name only; words for an unknown barcode; expense type "Divers"; user name filled in and given back by the recovery code - done 2026-12-25, ADR 0028
  - [x] Ticket only for the client who wants one: `T` in the payment window, "Dernier ticket" (F11) after the sale; tried in the program, on a separate demo shop - done 2026-12-25, ADR 0028
  - [x] User guide in French, 42 pages, with the screens of an invented shop (`docs/guide`), opened by Aide > Documentation - done 2026-12-25
  - [ ] User guide, left out: an Arabic version; pictures of the phone while it takes a photo; no shop owner has read it yet. The pictures are not made by a script of the repository: a changed screen needs a new capture by hand
  - [x] Space opens the till right after a scan; the sign-in screen lists the active users (it was always empty) - done 2026-12-25, version 0.1.3
  - [ ] **IMPORTANT** Small shop, still open:
    - [ ] Shops that charge no VAT: 0 % must be typed on each article, or profit is shown too low (ask the accountant, then offer it when the shop is created)
    - [x] A return cannot be finished without a phone for the photo, unless the setting is switched off - done 2026-12-29 (ADR 0034): off at first in a small shop. A shop that exists keeps its setting
  - [x] Account for a tax inspector: sees everything, changes nothing; "Vue d'ensemble" day by day - done 2026-12-29 (ADR 0034), tried in the program on a separate demo shop
  - [ ] Account of the inspector, left out of ADR 0034:
    - [ ] **IMPORTANT** One password for each shop in place of the fixed one, before many shops use the program. A new build does not change the password of an account that exists
    - [ ] **IMPORTANT** No release was made with the password yet (`installer/build.ps1 -InspectorPassword`). Without it the account is closed
    - [ ] **IMPORTANT** Ask the accountant or the tax office if a file in an official form or a certified program is needed
    - [ ] Online access for the government to many shops: the server never receives sales or purchases; needs the agreement of the shops and legal advice
    - [ ] An end date for the account, and a limit to some years
    - [ ] The activity log holds the sign-ins of the inspector, not each page seen, printed or saved
    - [ ] The guide has no picture of the overview; saving to PDF and Excel as the inspector was not clicked
    - [ ] The first settings of a small shop do not ask for the ticket printer
    - [ ] Changing the kind of shop does not convert the prices already typed
  - [ ] The "Nouvel achat" window ignores a close from its title bar while the supplier list is open (seen with an automatic close, not tried with a mouse); "Annuler" works
  - [x] Old and new price of an article, who changed it and when - done 2026-12-25, ADR 0027
  - [x] Unfinished baskets come back after a closed window, a crash or a power cut - done 2026-12-25, ADR 0027
  - [ ] An unfinished client return is not kept
  - [ ] **IMPORTANT** Activation of a PC that never has Internet (a file or a code by telephone): since ADR 0031 it cannot even be opened without
  - [ ] A PC with a dead disk keeps its place until the helpdesk releases it in the admin panel
- [x] Updater: search every few hours and by hand, owner's approval, signature, size and SHA-256 checked, backup first, start of the installer, result told to the server (E63 E129) - built 2026-12-25, ADR 0026
- [ ] Updater, left out of ADR 0026:
  - [ ] **IMPORTANT verify** The real installer was never run by the updater, nor on a clean PC: the test used a harmless program in its place. It needs administrator rights and a spare PC or virtual machine
  - [ ] The program does not open again by itself after an update; the owner is told to open it
  - [ ] Going back to the version before when the new one does not start (the backup is there, the return is by hand)
  - [ ] A mandatory version opens its screen at every sign-in of the owner from the first day; the 7 days of ADR 0006 are not counted
- [x] Local backup and verified restore, backup of the day, "last backup" visible, backup before a migration - done 2026-12-25 (ADR 0022)
- [x] Daily backup sent to the server, with a setting and the date of the last one in "Sauvegarde" - done 2026-12-29 (ADR 0030)
- [ ] Sync outbox in the same transaction; uploader (E42 E47-E53)
- [ ] Online backup, left out of ADR 0030:
  - [ ] **IMPORTANT** These parts are only in the source: a new version (0.1.4) must be made and installed before any shop sends a backup or its PC name
  - [ ] The user guide does not speak of the online backup yet (the line in "Sauvegarde" and the setting were seen in the running program on 2026-12-29)
  - [ ] The shop must download the file and choose it by hand; the program cannot fetch its own backup from the server
  - [ ] An interrupted upload starts again from the beginning
- [x] Full test of 2026-12-29: the panel and the program together, from the first account to a shop put back on a second PC. Found and corrected the same day:
  - [x] A sign-in soon after a sale failed, and every later one too until the program was started again: the closed payment window still listened to the list of clients. Checked in the running program; no automatic test (the tests cannot build this window)
  - [x] The sale screen kept the old quantities after a sale until "Rafraîchir"; "Code inconnu" stayed for the next client
  - [x] After an activation the version and the first backup took up to 15 minutes to reach the server
  - [x] A shop activated today was shown as "Sauvegarde en retard"; it now has 7 days, like the others
  - [x] Panel: an end date typed as the 28th was shown as the 29th; the journal showed English words and wrote a note that nobody had changed
  - [x] A suspended licence told the owner to renew it
- [x] Every page of the panel opened and used in a real Chrome (2026-12-29, after ADR 0031). Found and corrected:
  - [x] The panel signed its user out when the server was away for a moment; it now says so and offers to try again
  - [x] A suspended shop was missing from "Magasins en service", and its PC was shown as "Actif"
  - [x] The menu went out of sight on long lists; long lines of the journal were cut
  - [x] The messages with the key and with a backup did not say that the key comes first
  - [x] "Annuler ce paiement" stood beside a button "Annuler" that did nothing
- [x] New look and simpler use of the panel (ADR 0032, 2026-12-29): home page by who to call, one button per line, search from every page, telephone and tablet. Every page and action clicked again on the built image, as owner, support and sales
- [ ] Panel, left over from ADR 0032:
  - [x] The parts of the first template that nothing uses (`DataTable`, `StatsCard`, `EmptyState`, `theme-provider`) are still in `cloud/admin/src/components` - done 2026-12-29 (ADR 0033)
  - [ ] Dark colours
- [ ] Full test of 2026-12-29, still open:
  - [x] **IMPORTANT** A supplier paid in cash takes the till below zero without a word (seen: -1 670 DA), then the closing shows a gap. "Coffre" does refuse when there is not enough cash - done 2026-12-29 (ADR 0033): the person is warned and decides (also purchases, expenses, refunds)
  - [x] **IMPORTANT** "Contactez le support" gives no name and no telephone: the program does not know the seller's - done 2026-12-29 (ADR 0033)
  - [ ] **IMPORTANT** Owner: give the name and telephone to show, then build with `build.ps1 -SupportContact "..."`. Without it the program still says "le support" only
  - [x] **IMPORTANT** The server publishes any file as a new version: nothing checks that it is the installer, or that its number is the one typed - done 2026-12-29 (ADR 0033)
  - [ ] A purchase is saved with the red cross "Fermer", which looks like giving it up (the way of the reference program)
  - [ ] A list opened with "..." to choose from does not say that a double-click or Enter chooses; a client or supplier just added there is not chosen
  - [x] "Sauvegarder maintenant" is not sent online: only the backup of the day is - done 2026-12-29 (ADR 0033)
  - [x] Two different errors of the same kind have the same title in the panel: the title does not say which window - done 2026-12-29 (ADR 0033): class and method after the message. Errors received before keep their title
  - [x] An expense needs a "Destinataire", even for a small shop buying bags - done 2026-12-29 (ADR 0033)
  - [ ] Small shop: the purchase screens still speak of HT and invoices; a return note opens in A4, not as a ticket
  - [ ] The stock an article starts with has no line in "Mouvements": the day it was typed is not kept, so it needs a date first
  - [ ] **verify** The warning "Il n'y a que ... en caisse" was not clicked in the windows; only the amount it uses is tested
  - [ ] After a restart of the service the cashier must sign in again (the basket is kept)
- [ ] Support bundle export; health screen; support session (E130)
- [ ] Shop business date + clock-rollback detection (E22); date/number formatting; "Signaler un problème" button
- [ ] Test helper: temporary encrypted database
- [ ] Screens and handlers must start adding breadcrumbs and failing-action `context` to error reports
### Cloud
- [x] Backup upload with limits, and restore through a secret address (E80-E84) - done 2026-12-29 (ADR 0030)
- [ ] Sync ingest with signed acknowledgement
- [x] Update check honours the plan's `updates_until_term_end` (security fixes always allowed) - done 2026-12-25
- [x] Admin panel for daily work: short key, team and roles, first account, confirmations, search, error detail, French - built 2026-12-29 (ADR 0029)
- [ ] Admin panel, left out of ADR 0029:
  - [x] Warning before a licence ends: morning message to the owner, e-mail or WhatsApp to the shop - done 2026-12-29 (ADR 0030)
  - [x] Payments of the licences, what is owed, printable receipt - done 2026-12-29 (ADR 0030)
  - [ ] No real invoice for the customer, only a receipt (ask the accountant)
  - [x] The key goes by WhatsApp or e-mail from the panel - done 2026-12-29 (ADR 0030)
  - [x] A readable PC name - done 2026-12-29 (ADR 0030)
  - [x] False error reports cannot ring or stop a version - done 2026-12-29 (ADR 0030)
  - [ ] What a PC tells about an update (`/updates/events`) is not proven
  - [ ] QR code for the second factor (the key is typed, or opened by a link on the telephone)
  - [x] Long lists come page by page - done 2026-12-29 (ADR 0030)
  - [ ] Automatic tests of the panel itself: it was walked through by hand-written browser scripts that are not in the project
  - [x] Pages for shops, backups and restores - done 2026-12-29 (ADR 0030)
  - [ ] **verify** Telegram and a real mail provider were never used: they need the owner's accounts. E-mail was tried with a local test server only
  - [ ] Nothing outside the server watches it; only the missing morning message tells that it is down
- [x] Production setup: HTTPS, real secrets, no start with development secrets, programs without administrator rights (ADR 0025) - built 2026-12-25 and tested in Docker on the development PC (`deploy/test_docker.py`, 32 checks)
- [ ] Production setup, left out of ADR 0025:
  - [ ] **verify** Never run on a real server: public certificate, domain name, firewall, a real load. The host and the domain are still to be chosen by the owner
  - [x] Download address for the installer, for activated PCs only - done 2026-12-25
  - [x] Second copy of the dumps and backups on the same server, as the owner chose - done 2026-12-29 (ADR 0030)
  - [ ] **IMPORTANT** Everything is lost with the server: copy the folder `copies` to another place by hand (`deploy/README.md`)
  - [ ] **IMPORTANT** Alerts go nowhere until the owner sets Telegram or e-mail (steps in `deploy/README.md`)
  - [ ] **verify** Putting a copy of the shops' backups back on a new server was written down, not tried; the database part is tried by `deploy/test_docker.py`
  - [ ] The limits of tries are counted in the memory of one API process; move them to Redis before running several
  - [x] The error uploader of the desktop service was run against this server - done 2026-12-25. It showed that the server refused the kinds `backup`, `command`, `audit`, `update`, so those reports were lost; fixed, and a test keeps both sides in step
  - [ ] "Signaler un problème" button, steps of the person in the reports (`Breadcrumbs.Add`), wording for law 18-07
- [ ] Error-report contract text incl. personal-data wording (Algerian law 18-07); dumps contain personal values - encrypt or restrict
### Installer
- [ ] Run end to end on a clean Windows 10/11 VM (E64 E65 E66 E111 E112)
- [ ] Silent install, code signing, dedicated service account (today LocalSystem), upgrade test
### Business phases (not started)
- [ ] Stamp duty and the tax settings inside the service's invoice (the settings are saved, `IssueInvoice` does not read them). The yearly invoice counter inside the issue transaction is built (ADR 0017).
- [x] P2 products and stock (ADR 0014) - done 2026-12-23: products and services, receive stock, correct stock with a reason, append-only history, negative stock allowed with a warning, search by name, code or barcode, cashier read-only. Left (all v1 unless noted):
  - [ ] Stocktake (count the shop, review differences, approved adjustment)
  - [ ] Per-product movement history screen (the data is stored; no screen reads it)
  - [ ] Cashier "request" and manager "approve" for receipts and corrections
  - [ ] Purchase cost and margin; product categories and units; CSV import of a catalogue
  - [ ] Barcode scanner input test with a real scanner; label printing
  - [x] A scan adds its article at once, wherever the cursor is, with or without Enter after the code (sale, return, order, quote; a purchase opens the entry of the article) - done 2026-12-29
  - [ ] **verify** A scanner set for an English keyboard on a PC with a French one types "&é" in place of "12": the code is then unknown. Try with a real scanner, then translate it or explain the setting
  - [ ] Screen to change the negative-stock policy (`StockSettings` is code-only today)
  - [ ] Real tax rates and the rounding rule (6a, 6b) with the accountant; the 19 % default is only a proposal
  - [x] Paging and server-side search for products and customers (ADR 0016), found and fixed by the load test on 2026-12-23
  - [ ] Stock deduction by sales, returns, damaged goods, several locations (P3 and later)
- [x] P2 customers (ADR 0015) - done 2026-12-23: create (cashier too), change and switch off (manager/owner), automatic or typed code, search by name/code/phone, private notes hidden from cashiers. Left (all v1 unless noted):
  - [x] Customer balance, statement, purchase history and payments - done 2026-12-25 (ADR 0021)
  - [ ] Change a customer's code; merge duplicate customers; CSV import of customers
  - [ ] Per-customer credit limit
  - [ ] Log who read the private notes
  - [ ] National ID / tax number fields for formal invoices (confirm the buyer fields with the accountant, blueprint 7B)
  - [x] Refuse a switched-off customer on a new sale (done in the invoice step, ADR 0017)
- [x] P3 invoice and payment (ADR 0017) - done 2026-12-23: one `IssueInvoice` command (lines, payments and customer in one transaction), continuous number per year, frozen lines, stock taken out, split payments cash/card/bank, credit sale on a named customer's account, minimal drawer session, history screen, balance on the customer screen. Left (all v1 unless noted):
  - [x] Collect a later payment on an unpaid invoice and a customer statement - done 2026-12-25 (ADR 0021)
  - [x] Credit notes, returns and cancelling a sale - done 2026-12-25 (ADR 0019, 0021)
  - [ ] Discounts (per line and per invoice)
  - [ ] Overpayment, change given and customer credit
  - [x] Parked (saved) baskets - done 2026-12-25, ADR 0027
  - [ ] Printing: thermal receipt, A4 invoice, PDF, reprint (E21)
  - [ ] Search invoices by date range; filter paid/unpaid
  - [ ] Stamp duty on the service's invoice
  - [ ] Financial-event MAC chain and sync outbox rows for the new money events (table exists since migration 001, nothing writes to it yet)
  - [ ] Show the invoice number and the user who issued it in the history detail; list the payments of an invoice
  - [ ] Invoice quick integrity check takes 9.5 s at 500 000 products: run it off-peak, not at start
  - [ ] Full-text search if text search must stay fast beyond 500 000 rows
- [ ] Sahel-style interface (owner decision 2026-12-24, see docs/UI_SCREEN_PLAN.md): shell, home menu and menu bar are built; every menu entry has its screen since 2026-12-25 (saved data since ADR 0019). Layout and workflow only, no copied artwork or texts
- [x] P4 cash drawer (opening float, counting and closing, expenses, safe, difference) and customer credit collection - done 2026-12-25 (ADR 0019, 0021)
- [ ] P5 reporting - P7 QA and deployment (148 acceptance tests E01-E148)

- [x] Every home menu entry now has its screen, with its buttons, forms, filters, totals, Excel export and print preview; printable documents exist (delivery note, ticket, invoice, return, receipt, supplier return, voucher, expense, order, quote, any list) - done 2026-12-25, on made-up data.
- [x] The new screens save through the service: articles, clients, suppliers, sales, returns, purchases, orders, quotes, invoices, payments, safe, expenses, bank, counts - done 2026-12-25 (ADR 0019).
- [x] Every home entry opens the screen that really saves; the menu "Données enregistrées" is gone - done 2026-12-25.
- [ ] **IMPORTANT** Tax and stamp duty in the new screens are example rules, not confirmed by the accountant.
- [ ] **IMPORTANT** No document was printed on paper: only the preview and the PDF file were checked. Ticket width and margins need a real 80 mm printer.
- [ ] The PDF holds one picture per page: its text cannot be selected or searched.
- [x] Rights for each person, unlock, new password, forgotten password, new recovery code (ADR 0024, migration 013) - built 2026-12-25. Driven in the real program as owner and as cashier.
- [ ] Rights and passwords, left out of ADR 0024:
  - [ ] Change the role of a person (a cashier has a PIN, a manager a password: the secret must change with it)
  - [ ] "Scanner only" (no choosing from the list) as in the reference
  - [ ] The older `IssueInvoice` command, which no screen of the new home menu uses, checks the right to invoice but not the refused families or discounts
  - [x] Balances of suppliers and money paid to them are still sent to a PC whose user cannot see costs; no screen shows them there - done 2026-12-29 (ADR 0033)
  - [ ] An open session of the owner is not ended when the password is replaced with the recovery code
  - [ ] **verify** Only the rights of a cashier were seen on the screens; a manager was checked by tests only. The "too many tries on this PC" message was tested, not seen on the screen
- [x] **v1** A service (or kit) is counted in the stock: each sale takes it below zero, it shows under "Sous le seuil", and "Bloquer la vente si la quantité manque" should refuse it (not tried). Seen 2026-12-25 in a demo shop while writing the guide; the guide says so until it is fixed - done 2026-12-29 (ADR 0033): a service is out of every stock list; a kit still counts as one article, see below
- [ ] A kit is counted as one article: the list of what it contains is not built, so its parts do not leave the stock
- [ ] Twin articles (one code, several articles), as in the reference: removed from the menu until it is built
- [x] **v1** Sale screen, menu Jumeaux: the window only shows sample texts ("Article exemple A"). Finish it or hide the menu - done 2026-12-29 (ADR 0033): the menu is removed
- [x] The user guide covers every screen, button and setting (2026-12-25): steps tried in a demo shop. Written from the program's texts and not tried by hand: moving the licence to another PC, uninstalling, ticket printer, logo, the terminal file import and most of the settings.
- [ ] Still greyed: Aide à distance, XML import, Arabic. Not drawn: barcode labels, document layout designer, article pictures, expiry dates and lots, serial numbers, scale, customer display and cash drawer hardware.
- [ ] Sale and purchase parts still without effect: photo, hover tip, "Trace", "Prix" and "Fiche technique" in the line editor, price categories; the drawer password is not checked.
- [ ] Excel files: only .xlsx is read, not the old .xls. Files were written and read back by the program; not opened in Excel itself.
- [ ] Not yet compared with the reference: Modifier on a purchase line, an empty quantity, a fully paid purchase, choosing twice the same article, the purchase Importer menu, OK on the drawer password. My behaviour there is my own choice.
- [x] Suppliers and purchases are IN version 1 (owner, 2026-12-25, ADR 0018).
- [ ] **IMPORTANT** Owner, 2026-12-25: build every feature the reference program has. The missing ones are the open lines of this section. Order: articles, clients, sales, invoices and till in the service with prices before tax; suppliers and purchases; debts, returns, till closing; the rest.
- [x] Suppliers, purchases and supplier returns, second part (ADR 0020, migration 010) - built 2026-12-25: a saved purchase can be reopened and changed, with the old version kept and the average cost worked out again; price with or without VAT, discount and margin per line; earlier prices of an article; "..." next to the supplier; new-articles filter and other sort orders; Excel and control list; supplier invoice number, stamp duty and discount in percent or amount at payment; goods-received note with four price choices; eight reports under "Articles entrés"; cancelling a supplier return; fax, SWIFT, AI, NIS and registration day of a supplier.
- [ ] Purchases, left out of that part:
  - [ ] No screen shows the old versions of a changed purchase; they are only in the database
  - [ ] The contents of the eight reports are my reading of their names, not compared column by column with the reference
  - [ ] The profit of sales already made is not worked out again after a purchase is changed
  - [ ] "Catégories" in the entry strip (waits for price categories); language of a supplier (waits for Arabic)
  - [ ] Purchase invoices from XML or old .xls files
- [x] Debts, client returns, credit notes and the till (ADR 0021, migration 011) - built 2026-12-25: payment on the account or on ticked notes, with the client's bank and piece number; a payment can be corrected; movements of all clients and of all suppliers; filters by city, category, mode and user; one list for a client who is a supplier; "Reste" on notes and invoices; refund with or without VAT; credit note with its own numbers; cancelling a client return; six reports on articles sold; one line per day in the till; opening floats; count and closing with the difference; safe to and from the bank; till summary and profit summary for any period.
- [ ] Debts, returns and till, left out of that part:
  - [ ] **IMPORTANT** The form of the credit note, and whether stamp duty is given back on a return, must be confirmed with the accountant
  - [ ] A credit note has no window of its own to choose several returns: one return gives one credit note, and a return made without one cannot get one later
  - [ ] The payment table lists notes with their invoice number; a grouped invoice is ticked note by note
  - [ ] No PC name in the till list (one PC in v1); no filter by client on the sold articles (the search box finds the client)
  - [ ] No sort by carrier in the debts; no counting help by banknotes and coins
  - [ ] Closing does not block later sales of that day; the cash that moved after the count is shown in red
  - [ ] A till can be closed for a person only when that name already appears on something recorded, or is the person signed in
- [x] Photos of returned and damaged goods with the phone, and the new ticket (ADR 0023, migration 012) - built 2026-12-25: photo compulsory by setting, hotspot and QR codes, page for the phone, photos seen again from the returns and from the stock journal; ticket with received cash, change, message and barcode, printed again as DUPLICATA.
- [x] Photos by phone: one code to scan instead of two when the phone is on the shop's Wi-Fi, shown as soon as the window opens - done 2026-12-29 (ADR 0023)
  - [ ] **verify** The single code was not scanned with a real phone. Some boxes keep Wi-Fi and cable devices apart (a guest Wi-Fi does): then only the two codes work
  - [ ] The guide has no picture of the new photo window
- [ ] Photos and ticket, left out of ADR 0023:
  - [ ] Damaged goods that a client brings back go into the stock like good ones; they must be taken out with a stock correction afterwards
  - [ ] No photos on returns to a supplier; photos are not printed on the return note and cannot be added to a return made earlier
  - [ ] The phone works while the photo window is open only; article pictures in the catalogue do not use it yet
  - [ ] The cash received is not stored, so a second ticket shows no change
  - [ ] The barcode of the ticket was read from the screen, not from paper, and not yet with a scanner in "retour sur un ancien bon"
- [ ] Backup and restore, left out of ADR 0022:
  - [ ] **IMPORTANT** When the database is too damaged for the service to start, there is no window to restore: the data folder must be moved aside by hand
  - [x] A new recovery code when the paper is lost - done 2026-12-25 (ADR 0024). Older backups still need the old code
  - [ ] No automatic copy to the USB key: somebody must press the button (making a backup is a right since ADR 0024)
  - [ ] Time and size on a large shop were not measured; free space is not checked beforehand (a full disk gives a refusal)
- [ ] Printing, left out: opening the cash drawer through the ticket printer, labels, a fixed printer for A4, choice of ticket width, text that can be selected in the PDF files
- [x] Settings: all seven tabs, saved by the service (migration 008), owner only; checked in the real program after a restart - done 2026-12-25.
- [x] Client form in two sizes: Particulier (name, phone, address, town, credit) and Entreprise (all fields) - done 2026-12-25. The type itself is not saved: a client with a business detail opens as Entreprise, so an Entreprise saved without any opens as Particulier.
- [x] Payment window: seven modes with bank fields; a cheque enters the bank list - done 2026-12-25.
- [ ] Settings saved but without effect, listed on the screen under "sans effet pour le moment": language, scanner, keyboard, customer display, direct scale, label printer, cash drawer, euro prices, TAP, reset of note numbers, client-order numbers, COM bulletin, cartons, extra tax, invoice stock check, discounted note, tax regime, document models, 2D articles, pictures, expiry dates, fixed favourites, opening hour, time zone, scale price, serial numbers, ordered-article check, label sale.
- [x] The settings with an effect act on the saved shop, on the screens and in the service - done 2026-12-25.
- [ ] Settings not tried by hand in the real program: logo, ticket printer, two tickets, scale barcode, quantity window, credit code, quick payment with Space, beeps.
- [x] Reference program explored live, every screen reachable without risk (2026-12-25): private manual outside this repository, `my_projects\sahel-study\live\SAHEL-manual.pdf`.
- [ ] Found there and missing here (compared by reading the screen texts, not by running both side by side):
  - [ ] Articles: kit composition with cost and margin; one price per client category (up to 5); price pack (N units with a discount); one to three classification fields with their own names
  - [ ] Prices: change by % for the filtered list, restore the old prices, sale % limited in time
  - [ ] Sale: invoice stock check (articles bought without an invoice)
  - [x] Payments: one payment spread over chosen notes or invoices - done 2026-12-25 (ADR 0021)
  - [ ] Quotes: deposit, delivery delay, guarantee, validity, exchange clause; printing with photos and technical text
  - [x] Till: opening float per day and user - done 2026-12-25 (ADR 0021)
  - [ ] Stock count: entered / not entered mode. Periods: from-hour and to-hour
  - [ ] Printing choices: cartons, goods-received statement, line range (quantities only, removal note and header are done); "stamp duty to expect" line on unpaid invoices
  - [x] Rights: hide the purchase price, forbid discounts, limit to some families, forbidden menu entries disappear - done 2026-12-25 (ADR 0024); "scanner only" is left
- [ ] **IMPORTANT** Must NOT be copied from the reference: printing an unregistered paper as an invoice, giving a cancelled invoice number again, settling an account that is already in credit (it doubles the credit).
- [x] Return question: the note-number case and closing the return screen were confirmed on 2026-12-25; the same note cannot be returned twice.

## C. Deferred to v2 (multi-PC)
- [ ] TLS LAN server beside the named pipe; authenticated typed RPC
- [ ] Terminal pairing: single-use invite, fingerprint check, per-device credential (E112-E118); cloud "enroll"
- [ ] Client-only installer mode (script exists, untested); several seats per licence in practice
- [ ] Client PCs send error reports through the main PC instead of straight to the cloud
- [ ] Host-first updates across PCs; incompatible-client blocking (E128)
- [ ] Remote-cashier connection loss handling over the LAN

## D. Built but NOT verified (be honest about these)

**Saving the shop for real (2026-12-25): the screens send every change to the service and read it back. All 829 automatic tests pass, some of them over a real pipe and a real encrypted database.**
- [x] The real program was driven on a new scratch shop (2026-12-25): articles, client, supplier, credit sale, cash invoice, purchase, expense, cancelled note and invoice, stock count, refused safe withdrawal, Excel import, activity log, with three restarts in between. Totals were checked by hand.
- [x] Purchases, second part, driven in the real program on the scratch shop (2026-12-25): purchase with a supplier invoice in cash, reopened and corrected, control list, received note, eight reports, supplier return and its cancellation, refusal below the returned quantity. Debts were checked by hand.
- [ ] **verify** Purchases, not clicked: the "..." supplier pickers, "Autre..." sort, the article sheet from the strip, Excel button, VAT tick, cheque or transfer to a supplier, the print choice down to paper.
- [ ] **verify** Not clicked in the windows yet: bank operations, order and quote (they are only covered by automatic tests). No real person has used it, no real barcode reader.
- [x] Debts, returns and till driven in the real program on the scratch shop (2026-12-25): credit invoice, payment on a ticked note, too large an amount refused, payment corrected, return with credit note and its cancellation, six sold reports, float, money in the safe, closing with a difference, second closing refused, till opened again, profit summary. The totals of the day were checked by hand. Migration 011 ran on that existing shop.
- [ ] **verify** Not clicked there: payment to a supplier on purchases, cheque or transfer with a bank account, "..." in the payment window, safe to bank, cash refund, free return, TROC detail, correcting or removing a float, signed in as a cashier. Automatic tests cover the saving, not the windows. Nothing printed on paper. Speed of the new lists on a shop with many years of notes was not measured.
- [x] Backup and restore driven in the real program on scratch shops (2026-12-25): backup copied to a folder and checked, a later change undone by the restore, safety copy kept; and a second, empty installation started from that kind of file: refused without the code and with a wrong one, opened with the right one, with a new recovery code of its own.
- [ ] **verify** Not tried: a real USB key (a folder was used), a second real PC, the installed Windows service with its folder rights (the console service was used), a power cut during a restore, the backup before a real update.
- [x] Migration 009 on an older database: tested on a small one made for the test (articles, stock, clients, debts) - done 2026-12-25. Customer notes stay in the old table and are not shown.
- [ ] **v1** Shorter sign-in for an old shop: 20,000 sales are read in 2.7 s, 100,000 in 16 s (measured 2026-12-25, `Load/ShopLoadTest.cs`). A wrong index and slow row reading were found and fixed on the way.
- [ ] **v1** Remove the first connected screens (sale, products, customers, invoices, cash) and their commands. Their menu lines are gone, the code is still there. Invoices made with them are not shown in the new lists.
- [x] A cashier's screens could read costs and purchases - closed 2026-12-25 (ADR 0024): the service no longer sends them
- done 2026-12-29 - every admin page was opened and used in a browser, as owner, support and sales, and at telephone width
- verify - Installer script compiles; never executed (service registration, ACLs, installation id)
- verify - The WPF window WAS launched and driven by UI Automation on 2026-12-23 (screenshots read), on the development PC only, against a console Service on a scratch folder; not by a human, not on a touch or small screen. The Service DID run as a real Windows service on 2026-12-23 (register, start, stop, start again, delete; as LocalSystem, DPAPI key created and reused, database opened, clean stop). Not covered by that run: the installer's folder permissions, running under a dedicated service account, and a Windows restart
- verify - Invoice and payment (2026-12-23): 678 tests pass; the real App was driven by UI Automation against a real console Service (47 checks, 0 failures: scan and Enter, total from the service, cash refused with the drawer closed, open drawer, cash sale with change, credit sale to a named customer, anonymous unpaid blocked, history search and detail, balance 140,00 DA, stock fell to 97, cashier sells but cannot open the drawer, restart keeps invoices and continues at 2026-000004, no secret or customer name in log files). Not proven: a human at a till, printing, a scanner, a small or touch screen, more than 100 000 invoices
- verify - Pipeline under a real process kill (2026-12-23): 40 hard kills of a saving process + 10 deaths inside a transaction, then integrity check, no partial save, every acknowledged command present, replay after restart. NOT proven: an OS-level power loss or a dying disk (a process kill does not test disk flushing; the setting is synchronous=FULL). The kill harness is a scratch tool, not part of the test suite
- verify - Sign-in over the real pipe and screen works (2026-12-23). Equal timing for unknown vs known names holds by construction (one hash each), it was not measured. Hash speed measured on the development PC only (100 000 rounds = about 0.27 s); a cheap shop PC may be 2 to 4 times slower
- verify - Customers (2026-12-23): 31 UI Automation checks on the development PC (add with automatic and typed code, duplicate code, bad phone, edit, switch off, search by phone and code, cashier read-only without notes, cashier adds, restart keeps all). NOT proven: a real customer list size (4 customers seen), accented or Arabic names typed on a real keyboard, a touch or small screen, a human using it
- verify - Products and stock (2026-12-23): 26 UI Automation checks on the development PC against a console Service (add, bad price, duplicate barcode, service item, receive, correct, negative stock, search, cashier read-only, restart keeps stock). NOT proven: a real catalogue size (the list was tried with 2 products on screen and a 150-movement loop in tests), a touch or small screen, a real barcode scanner, label printing, a human using it
- verify - Data-folder permissions (SYSTEM/Administrators only) that protect `db.key` come from the installer, which never ran; E01 is proven for the key file contents, not for the folder ACL
- verify - Recovery on a really different PC (E59) is tested by imitating another PC with a different DPAPI purpose text, not on a second machine
- verify - Redis/Celery beat jobs ran for minutes only; no long-run test
- verify - Seat cap race tested with 8 parallel activations on Postgres, not with the lock removed as a control
- done 2026-12-29 - Admin panel "Mettre à jour la formule" (calls `apply-plan-terms`): clicked through in a browser
