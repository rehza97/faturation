# Tests

Run everything: `dotnet test` (from the repository root).

| Folder | What it proves |
|---|---|
| `Platform/` | logging, error reporting, queue, uploader, settings, formatting |
| `Support/` | `FakeClock`, `FakeTransport` (fake cloud), `RecordingLog`, `TempFolder` |
| `Architecture/` | the project reference rules in `docs/ARCHITECTURE.md` |
| `Domain/` | Core business rules with plain objects |
| `Data/` | persistence against a real temporary encrypted database |
| `Service/` | command handlers and the pipeline |
| `Acceptance/` | the blueprint matrix E01-E148, one test per ID, named `E16_...` |

The acceptance matrix is the definition of done: see `docs/ROADMAP.md` for which IDs belong to which phase.

## Live cloud check (optional)
`$env:FACTURATION_CLOUD_URL="http://localhost:8000"; dotnet test --filter Live_cloud` sends real reports to a running API.
Without the variable that one test does nothing.
