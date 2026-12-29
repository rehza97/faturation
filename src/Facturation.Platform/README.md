# Facturation.Platform - what every program needs

**Purpose:** the plumbing shared by the App and the Service: where files live, settings, logging, the clock, number formatting and
error reporting. It contains no business rules and no screens.

**Depends on:** nothing (only .NET and `System.Text.Json`). **Used by:** App, Service, tests.

## Layout
| Folder | Holds |
|---|---|
| `Paths/` | `AppPaths` - every folder/file path, in one place (`C:\ProgramData\Facturation`) |
| `Settings/` | `AppSettings` (cloud address, shop name), `InstallationId` (random identity of this PC) |
| `Time/` | `IClock` - the only way to ask the time, so tests can fake it |
| `Logging/` | `ILog`, `FileLog` (daily files, 14 days kept, secrets hidden, never throws) |
| `Formatting/` | `DinarFormatter` - `1 000,50 DA` regardless of Windows regional settings |
| `Reporting/` | error reporting, see below |

## Error reporting - how a bug reaches support
```
 something fails
   -> ErrorReporter.Report(exception, kind, context)       builds a report: error, last 20 user steps, the values involved
        -> SecretRedactor                                  removes passwords/keys/tokens (names and values are KEPT)
        -> cut to the server's limits                      otherwise the cloud would reject the whole report
        -> ReportQueue.Enqueue                             written to disk first: survives a crash or being offline
   -> ReportUploader (background loop, App and Service)    sends oldest first; offline = stop and retry with growing pauses
        -> HttpReportTransport                             POST /api/v1/telemetry/errors (no login needed)
```
- **Same bug, same group:** `Fingerprint` hashes the kind, exception type and top 3 call-stack methods (not line numbers or messages).
- **No flood:** the same fingerprint is recorded at most 5 times a minute.
- **Both programs can upload:** a claim marker makes sure a report is sent once (ADR 0007).
- **Never throws:** if reporting itself fails, the failure is only logged.
- **Field names/limits** mirror `cloud/api/app/schemas/telemetry.py`. If one changes, change `ErrorReport` too.
  `LiveCloudTests` posts a real report to a running API to prove they still match.

## Never
- Write secrets to a log, a report or settings. Add new secret field names to `SecretRedactor`.
- Call `DateTime.Now` / `DateTime.UtcNow` directly; take an `IClock`.
- Reference another Facturation project (enforced by `DependencyRulesTests`).

## Installer note (who may write where)
Set by `installer/facturation.iss` and described on `AppPaths`:
| Folder / file | Users (cashiers) | SYSTEM + Administrators |
|---|---|---|
| root, `settings.json`, `installation.id` | read | full (the installer writes the two files) |
| `logs/`, `error-queue/` | **write** (the App runs as the cashier) | full |
| `backups/` | read | full |
| `data/` (the database) | **no access** | full |

Why: a cashier must not be able to open the database, nor point error reports (which contain customer values) at another server.
