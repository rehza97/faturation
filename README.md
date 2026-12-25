# Facturation & Caisse

Offline-first Windows shop software: invoicing, cash drawer, stock, customer credit, encrypted cloud backup.
The full specification is the technical blueprint PDF (v0.4).

## Start here
| Read | For |
|------|-----|
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | the map: projects, who may reference whom, how one action travels |
| [docs/CODING_STYLE.md](docs/CODING_STYLE.md) | the rules for writing code here |
| [docs/GLOSSARY.md](docs/GLOSSARY.md) | French business words vs. code names |
| [docs/ROADMAP.md](docs/ROADMAP.md) | phases and what is done |
| [docs/BACKLOG.md](docs/BACKLOG.md) | **everything not built yet**, open decisions, and what is unverified |
| [docs/adr/](docs/adr/) | decisions, including the ones still open |
| [docs/guide/](docs/guide/) | the user guide (French): `python docs/guide/build.py` makes the PDF that Aide > Documentation opens |

## Layout
- `src/` desktop (C# .NET Framework 4.8): Core, Contracts, Data, Service, App - each has its own README
- `tests/` desktop tests, including the architecture rules
- `cloud/api` FastAPI + async SQLModel + Alembic (VPS side) - `cloud/admin` Vite + React admin panel
- `installer/` Inno Setup - `deploy/` server config - `docker-compose.yml` the cloud stack

## Commands
- Desktop: `dotnet build` then `dotnet test`
- Cloud API: `cd cloud/api; python -m venv .venv; .venv\Scripts\pip install -r requirements-dev.txt; .venv\Scripts\pytest`
- Admin panel: `cd cloud/admin; npm install; npm run dev`
