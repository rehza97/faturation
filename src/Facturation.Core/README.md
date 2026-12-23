# Facturation.Core - business rules

**Purpose:** everything the shop's rules say, as plain C# objects. Money, invoices, stock, cash drawer, customer credit, roles.

**Depends on:** nothing. **Used by:** Data, Service.

## Layout
| Folder | Holds | Blueprint |
|---|---|---|
| `Domain/Shop` | shop identity and settings | class diagram 01 |
| `Domain/Catalog` | products and services | 01 |
| `Domain/Customers` | customer profiles and account entries | 01, 04, 7B |
| `Domain/Billing` | documents, lines, numbering, credit notes | 02, 7 |
| `Domain/Cash` | registers, sessions, cash movements, payments | 03, 11 |
| `Domain/Stock` | movements, balances, stocktake | 05, 06, 7A |
| `Domain/Incidents` | returns, damage, proof, approvals | 07, 7C |
| `Domain/Integrity` | financial events, chained MAC, audit | 09 |
| `Domain/Licensing` | entitlement checks done offline | 3A |
| `Domain/Customers` | `CustomerRules` (field checks, automatic code numbers) (ADR 0015) | 7B |
| `Domain/Billing` | `InvoiceRules` (limits, payments, number format), `InvoiceCalculator` (exact tax-inclusive arithmetic) (ADR 0017) | E13-E15, E23 |
| `Domain/Cash` | `CashRules` (drawer opening float and refusals) (ADR 0017) | rule 7 |
| `Text` | `TextFolding` (lower case, no accents) used by search (ADR 0016) | - |
| `Domain/Catalog`, `Domain/Stock` | `CatalogRules`, `StockRules`, `StockSettings` (ADR 0014) | 6, 7 |
| `Commands/` | what can be requested (verbs) | 14 |
| `Security/` | permission table (`CommandPermissions`), sign-in rules (`CredentialPolicy`, `LockoutPolicy`, `SecuritySettings`) | 4 |

## Never
- Reference a database, file, network, clock or screen. If a rule needs "now", it receives the time as a parameter (so tests are exact).
- Throw for an expected business refusal. Return a result with an error code.

## Tests
`tests/Facturation.Tests/Domain` - plain objects, no database.
