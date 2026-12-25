# Facturation.Service - the host on the main PC

**Purpose:** the Windows service that owns the database, receives commands from cashiers, runs them atomically, and syncs/backs up to the cloud.

**Depends on:** Core, Contracts, Data, Platform. **Used by:** nobody (it is an executable).

## Layout
| Folder | Job |
|---|---|
| `Rpc/` | `PipeServer` + `PipeSecurityFactory` (ACL) + `RpcDispatcher` (fixed operation list, version check, session -> actor; ADR 0013). Later: TLS LAN server |
| `Handlers/` | `CommandPipeline` (the one gate: rights, retry safety, one transaction, audit, receipt) and one `ICommandHandler` per command (ADR 0011); products and stock: `SaveCatalogItem`, `ReceiveStock`, `AdjustStock` share `StockPoster` (ADR 0014); customers: `CreateCustomer`, `UpdateCustomer` (ADR 0015); sales: `IssueInvoice` (the whole sale in one transaction), `OpenCashSession` (ADR 0017) |
| `Security/` | `PasswordHasher`, `SignInService` (lockout), `SessionStore` (idle timeout, re-checks the user on every request), `FirstRunSetup` (ADR 0012); `ActorRights` and `AttemptThrottle` (rights and the guess limit of this PC, ADR 0024). Later: device pairing |
| `Sync/` | outbox uploader to the cloud |
| `Backup/` | daily snapshot and upload |
| `Licensing/` | seat activation and offline entitlement check |
| `Config/` | paths and settings |

## Run it for development
`dotnet run --project src/Facturation.Service` - runs as a console program (press Enter to stop).

## Never
- Draw UI.
- Expose raw SQL, arbitrary files or the database key over any interface.

## Licence and updates (ADR 0026)
| Part | Work |
|---|---|
| `Licensing/LicenceKeeper` | activates this PC, has the server confirm it, says where the licence stands |
| `Licensing/LicenceGate` | which commands a licence that ran out refuses |
| `Licensing/ServerLink` | the calls to the online server; being offline is an answer, not an error |
| `Updating/UpdateService` | finds, checks and installs a new version |
