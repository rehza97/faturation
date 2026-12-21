# Status report (LaTeX)

`status-report.tex` is the advanced project status report: progress, achievements, architecture, decisions, documentation,
backlog and risks. The appendices and the numbers (lines of code, test counts, endpoints) are **generated from the code**, so
they cannot drift from it.

## Rebuild

```powershell
python docs\report\generate_tables.py      # writes docs\report\generated\*.tex (needs cloud\api\.venv)
cd docs\report
latexmk -pdf status-report.tex             # MiKTeX; installs missing packages on first run
```

Result: `docs/report/status-report.pdf`.

## What is hand-written

The generator fills in counts (`generated/metrics.tex`). The text, status tables, progress bars and risks are written by hand and need
review at each update. The source of truth for the backlog is `docs/BACKLOG.md`. The report is kept short on purpose: 1 plain-words page for non-technical readers + 5 technical pages.
