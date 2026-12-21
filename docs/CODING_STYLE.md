# Coding style

The goal is code you can read top to bottom and follow with a pencil, without tooling.
The build enforces the mechanical parts (see `.editorconfig`); the rest is judgement - when in doubt, choose the boring option.

## Shape
- **One responsibility per class, one class per file**, file named after the class.
- Keep methods short enough to read without scrolling. If a method needs a comment to separate "part 1" from "part 2", split it.
- No inheritance trees, no generic frameworks, no reflection, no clever one-liners. Plain classes and plain methods.
- Prefer explicit names over comments: `CalculateInvoiceTotal`, not `Calc`.
- No "util" or "helper" classes. If it is real, it has a real name and a home module.

## Documentation
- Every public type and member has an XML summary (the build fails otherwise).
- Comments explain **why** (a business rule, a trap, a decision), not what the next line obviously does.
- When code enforces a blueprint rule, quote it: `// Blueprint 7.2: anonymous sales must be fully paid.`
- A module README says: purpose, contents, what it must never do, related blueprint sections.

## Naming
- Types and members: `PascalCase`. Private fields: `_camelCase`. Interfaces: `IName`. (Enforced.)
- Money is always `Money`. Quantities are scaled integers (see glossary). Never `double`/`float`/`decimal` for stored values.
- Commands are verbs: `IssueInvoice`, `RecordPayment`. Results end in `Result`.
- Business terms keep their blueprint spelling: `Document`, `CreditNote`, `CashSession`, `StockMovement`.

## Errors
- Expected business refusals (not enough stock, closed drawer) return a **result with an error code**; they do not throw.
- Throw only for programmer mistakes or broken infrastructure.
- Never log secrets: keys, passwords, activation secrets, pairing tokens, photo bytes.

## Tests
- Name a test after the blueprint requirement it proves: `E16_same_invoice_finalized_twice_issues_once`.
- Test business rules in Core with plain objects (no database). Test persistence against a real temporary SQLCipher file, never a mock.
- A rule is not done until its test exists.

## Dependencies
- Follow `ARCHITECTURE.md`. Adding a NuGet package needs a short decision note in `docs/adr/`.
