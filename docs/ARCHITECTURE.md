# Architecture

This is the map of the desktop system. Read it first; every module README links back here.

## The six projects

```
 Facturation.App  ──►  Facturation.Contracts  ◄──  Facturation.Service  ──►  Facturation.Data
   (screens)            (shared message types)       (host + handlers)          (database)
                                                           │                        │
                                                           └────►  Facturation.Core  ◄┘
                                                                 (business rules)
```

| Project | One-sentence job | May reference | Must never |
|---|---|---|---|
| **Core** | The business rules: money, invoices, stock, cash, credit. | nothing | touch a database, a file, the network or a screen |
| **Platform** | Plumbing every program needs: paths, settings, logging, clock, error reporting. | nothing | contain business rules or screens |
| **Contracts** | The plain request/response types the App and Service exchange. | nothing | contain logic |
| **Data** | Stores and loads Core objects in the encrypted database. | Core | contain business rules or know about screens |
| **Service** | Runs on the main PC, owns the database, answers commands. | Core, Contracts, Data, Platform | draw UI |
| **App** | The WPF screens the cashier sees. | Contracts, Platform | reference Core or Data, or open the database |

The rule "who may reference whom" is **checked by a test** (`Architecture/DependencyRulesTests.cs`),
so it cannot drift silently. If you need a new reference, you are probably putting code in the wrong place.

## Why the App cannot see Core or Data

Several PCs can be cashiers at once, but only the main PC holds the database (blueprint section 3).
So the App always asks the Service to do things. If the App could call Core or Data directly,
a second PC would have a second, diverging copy of the rules. The compiler prevents that.

## How one action travels (example: "issue an invoice")

1. **App** - the cashier presses *Valider*. The view-model builds an `IssueInvoice` message from `Contracts`
   with a fresh **command ID** (a GUID) and sends it through the named pipe (this PC) or TLS (another PC).
2. **Service / Rpc** - receives the message, checks who is signed in and that their role allows this command.
3. **Service / Handlers** - the handler for `IssueInvoice` starts **one database transaction** and calls Core.
4. **Core** - applies the rules (totals, tax, stock available, anonymous-sale-must-be-paid) and returns the
   result. Core knows nothing about SQL; it receives what it needs and returns what must be saved.
5. **Data** - the repositories save the invoice, stock movements, account entries, payment, cash movement,
   the financial event, the audit entry, the sync outbox row and the command receipt - **all in the same transaction**.
6. **Service** - commits, then replies with a result message. If the reply is lost, the App retries the *same*
   command ID and gets the *same* answer instead of a duplicate invoice (tests E19, E122).

Printing and uploading to the cloud happen **after** the commit and can never undo or duplicate the sale.

## Where each rule lives

| Rule (blueprint section 7) | Enforced by |
|---|---|
| Money is exact integers | `Core/Money.cs` |
| Issued documents never change | `Core` (state rules) + database triggers in `Data/Migrations` |
| Financial history is append-only | database triggers + chained MAC (`Core/Domain/Integrity`) |
| One atomic commit per action | the command pipeline in `Service/Handlers` |
| Retrying a command is safe | `command_receipt` table + pipeline |
| Roles and permissions | `Core/Security` checked in `Service/Rpc` |

## Folder map

```
src/
  Facturation.Core/        Domain/{Shop,Catalog,Customers,Billing,Cash,Stock,Incidents,Integrity,Licensing}
                           Commands/  Contracts/  Security/
  Facturation.Contracts/   request/response messages
  Facturation.Platform/    Paths/  Settings/  Time/  Logging/  Formatting/  Reporting/
  Facturation.Data/        Migrations/  Repositories/  Unit/  Backup/
  Facturation.Service/     Rpc/  Handlers/  Security/  Sync/  Backup/  Licensing/  Config/
  Facturation.App/         Views/  ViewModels/  Services/  Converters/  Resources/
tests/                     one folder per project + Architecture/ + Acceptance/ (E01-E148)
cloud/api, cloud/admin     the VPS side (separate stack; see cloud/api/README.md)
docs/                      this folder
```
