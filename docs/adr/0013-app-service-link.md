# ADR 0013 - The link between the screens and the service (named pipe)

- **Status:** proposed by me on 2026-12-23; the owner approved the plan
- **Date:** 2026-12-23

## Context
The App must never touch the database; only the service does (ADR 0011). The blueprint (section 3, tests E03 E04 E63 E121 E122 E128) asks for an ACL-protected named pipe on the main PC, version checks, and "outcome unknown" instead of a false failure when an answer is lost.

## Decision
- **Transport:** a .NET Framework named pipe (`Facturation.Service.v1`), one conversation of request and answer at a time per connection. Each message is 4 bytes of length then UTF-8 JSON, at most 1 MB; a bad length ends that connection only (`MessageFraming`).
- **Who may open the pipe:** SYSTEM and Administrators (full), the account the service runs as (full, needed to create more pipe instances), local Users (read and write only, so they cannot start a fake server on the same name), and the NETWORK account is explicitly denied. No "Everyone" entry. Signing in is still required after that.
- **The screen never says who it is.** A request has no user or role field. It carries a session token; the service looks the person up from the token on every request. A hand-made request with a `Role` field is ignored (tested).
- **Fixed list of operations:** Hello, FirstRun, SignIn, SignOut, Command, ListUsers, GetRecoveryCode, ConfirmRecoverySaved. Anything else is `unknown_operation`. Owner-only operations that a cashier tries are refused and written to the audit trail.
- **Versions:** every request carries the screen's RPC version; outside the service's accepted range the answer is `client_incompatible` with the versions, and the App shows an "update needed" screen. Hello also returns the database structure version and whether first-run is needed.
- **Lost answers (E121 E122):** if the connection breaks after a change was sent, the client re-sends the very same request text (same command id) up to three times. The service recognises the id and answers from what it saved. If no answer ever comes the result is `outcome_unknown`; the screen locks the form, shows "Vérifier", and re-sends the same command (`SafeCommandSender`). A different change cannot be sent until that one is settled. If the service cannot be reached at all, nothing was sent, and the person is told nothing was changed.
- **Server shape:** several pipe instances wait at once (a burst of tills starting together), each connection has its own thread, a slow screen never blocks the others, and stopping the service wakes and closes every waiting instance.
- **Recovery code:** shown once after first-run; the owner cannot continue until they tick "I wrote it down"; the service keeps the pending code and shows it again at the next owner sign-in if the App was closed too early.
- **Development switches:** `FACTURATION_DATA_ROOT` and `FACTURATION_PIPE_NAME` (console mode only for the data folder) so a test run never meets a real service. The installed Windows service ignores them.

## Consequences
- LAN clients (v2) will use a TLS server on top of the same dispatcher.
- A pipe cannot prove which person is typing, so sign-in stays mandatory.
- Windows does not let a blocked pipe wait be cancelled by closing the pipe, so stopping the server connects a throw-away client to wake each waiting instance.

## Found while testing
- Creating a second pipe instance failed with "access denied" for a service account that was not SYSTEM or an elevated administrator (a developer console run). The ACL now includes the service's own account.
- The first design accepted one connection at a time on pool threads; 20 screens at once timed out. It now uses several waiting instances and dedicated threads.
- Waiting 2 seconds per try for a missing pipe made "service down" take 7 seconds to show; now 0.5 s.
