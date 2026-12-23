# ADR 0011 - One gate for every change: the command pipeline

- **Status:** accepted
- **Date:** 2026-12-23

## Context
A double click, a reply lost on its way back, or a power cut must never give two invoices, half an invoice or a changed history
(tests E16 E18 E19 E29 E42 E122). Money and stock move together, so they must be saved together.

## Decision
Every change to shop data is a **command** with an id created once by the screen and re-sent unchanged on a retry.
`Service/Handlers/CommandPipeline` is the only way in:
1. Unknown command or missing right: refused and audited, the handler never runs (fail closed). Rights come from `Core/Security/CommandPermissions`.
2. One command at a time (the service is the single writer).
3. One transaction. If the id already has a receipt: same person, same PC, same content = return the saved answer; anything else = refused (`command_id_reused`).
4. The handler writes through the `UnitOfWork`. If it succeeds, the audit line and the receipt are written in the **same** transaction, then it commits.
5. A business refusal or an exception undoes everything and saves no receipt, so a corrected retry can still succeed. Refusals are audited in their own small transaction after the first one is closed.

The command's content must be sent in one stable text form (same request, same text), because the receipt compares a fingerprint of it.

## Consequences
- Handlers stay small: they never commit, never write receipts or audit lines.
- Audit lines carry who, what and which command, never the data (it can hold personal values).
- Not done yet: the chained integrity MAC on audit lines and financial events; the sync outbox row (it will be written inside step 4 of the transaction); a power-loss test on real hardware (a hard process kill was tested; see BACKLOG).

## Found while testing (2026-12-23)
- `UnitOfWork` left its connection open (file locked) when starting the transaction failed; fixed, with a test.
- The 5-second "database busy" wait set by pragma was really 30 seconds (the SQLite provider overrides it per command); it is now set in the connection string.
