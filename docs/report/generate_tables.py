"""Generates the LaTeX tables of docs/report/status-report.tex from the REAL project, so the appendices cannot drift from the code.

Writes: generated/endpoints.tex, generated/tests-desktop.tex, generated/tests-backend.tex, generated/metrics.tex
Run from the repository root:   python docs/report/generate_tables.py
Needs: cloud/api/.venv (for the API route list and pytest) and the .NET SDK on PATH (for the desktop test list).
"""
import glob
import inspect
import os
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "docs" / "report" / "generated"
OUT.mkdir(parents=True, exist_ok=True)
API = ROOT / "cloud" / "api"
PY = API / ".venv" / "Scripts" / "python.exe"


def tex(text: str) -> str:
    """Escape text for LaTeX."""
    text = text.replace("\\", "\\textbackslash{}")
    for ch in "&%$#_{}":
        text = text.replace(ch, "\\" + ch)
    # Let long identifiers and paths wrap instead of running off the page.
    text = text.replace("\\_", "\\_\\allowbreak{}").replace("/", "/\\allowbreak{}")
    return text.replace("~", "\\textasciitilde{}").replace("^", "\\textasciicircum{}")


def run(cmd, cwd):
    return subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, encoding="utf-8", errors="replace").stdout


# ---------------------------------------------------------------- endpoints (from the live FastAPI app)
ENDPOINT_SCRIPT = r'''
import inspect, json
from app.main import app
rows = []
for r in app.routes:
    methods = getattr(r, "methods", None); path = getattr(r, "path", None)
    if not methods or not path or not path.startswith("/api/v1"):
        continue
    src = inspect.getsource(r.endpoint) if getattr(r, "endpoint", None) else ""
    for m in sorted(methods - {"HEAD", "OPTIONS"}):
        rows.append({"method": m, "path": path[len("/api/v1"):], "stub": "501" in src, "module": r.endpoint.__module__.split(".")[-1]})
print(json.dumps(rows))
'''
import json
raw = run([str(PY), "-c", ENDPOINT_SCRIPT], API)
endpoints = json.loads(raw.strip().splitlines()[-1])
endpoints.sort(key=lambda e: (e["path"], e["method"]))


def audience(e):
    p = e["path"]
    if p.startswith("/admin/"):
        return "admin (JWT, role-checked)"
    if p.startswith("/auth/admin/"):
        return "admin login flow"
    if p.startswith("/telemetry/"):
        return "public, rate-limited"
    if p.startswith("/updates/"):
        return "device (installation id)"
    if p.startswith("/licenses/"):
        return "device / activation key"
    return "-"


lines = ["\\begin{longtable}{@{}l p{6.6cm} p{4.0cm} l@{}}", "\\toprule", "\\textbf{Method} & \\textbf{Path} & \\textbf{Caller} & \\textbf{State}\\\\", "\\midrule", "\\endhead"]
for e in endpoints:
    state = "\\textcolor{amber}{stub (501)}" if e["stub"] else "\\textcolor{okgreen}{implemented}"
    lines.append(f"{e['method']} & \\texttt{{{tex(e['path'])}}} & {tex(audience(e))} & {state}\\\\")
lines += ["\\bottomrule", "\\end{longtable}"]
(OUT / "endpoints.tex").write_text("\n".join(lines), encoding="utf-8")

# ---------------------------------------------------------------- backend tests
collected = run([str(PY), "-m", "pytest", "--collect-only", "-q"], API)
backend = [l.strip() for l in collected.splitlines() if "::" in l]
by_file = {}
for l in backend:
    f, name = l.split("::", 1)
    by_file.setdefault(Path(f).name, []).append(name)
lines = ["\\begin{longtable}{@{}p{4.2cm} p{11.6cm}@{}}", "\\toprule", "\\textbf{File} & \\textbf{Test}\\\\", "\\midrule", "\\endhead"]
for f, names in by_file.items():
    for i, n in enumerate(names):
        lines.append(f"{'\\texttt{' + tex(f) + '}' if i == 0 else ''} & \\texttt{{\\small {tex(n)}}}\\\\")
    lines.append("\\addlinespace[2pt]")
lines += ["\\bottomrule", "\\end{longtable}"]
(OUT / "tests-backend.tex").write_text("\n".join(lines), encoding="utf-8")

# ---------------------------------------------------------------- desktop tests
env = dict(os.environ)
env["PATH"] = env["PATH"] + r";C:\Program Files\dotnet"
listed = subprocess.run(["dotnet", "test", "--nologo", "--list-tests"], cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace", env=env).stdout
names = []
cases = 0
started = False
for l in listed.splitlines():
    if "following Tests are available" in l:
        started = True
        continue
    if started and l.startswith("    "):
        cases += 1
        n = re.sub(r"\(.*\)$", "", l.strip())
        if n not in names:
            names.append(n)
desktop = {}
for n in names:
    parts = n.split(".")
    desktop.setdefault(parts[-2], []).append(parts[-1])
lines = ["\\begin{longtable}{@{}p{4.6cm} p{11.2cm}@{}}", "\\toprule", "\\textbf{Test class} & \\textbf{Test}\\\\", "\\midrule", "\\endhead"]
for cls, tests in desktop.items():
    for i, t in enumerate(tests):
        lines.append(f"{'\\texttt{' + tex(cls) + '}' if i == 0 else ''} & \\texttt{{\\small {tex(t)}}}\\\\")
    lines.append("\\addlinespace[2pt]")
lines += ["\\bottomrule", "\\end{longtable}"]
(OUT / "tests-desktop.tex").write_text("\n".join(lines), encoding="utf-8")

# ---------------------------------------------------------------- metrics + acceptance-test ids
def count_lines(patterns, skip=("obj", "bin", "node_modules", ".venv", "__pycache__")):
    files = []
    for pat in patterns:
        files += [Path(p) for p in glob.glob(str(ROOT / pat), recursive=True)]
    files = [f for f in files if not any(s in f.parts for s in skip)]
    return len(files), sum(len(f.read_text(encoding="utf-8", errors="replace").splitlines()) for f in files)


metrics = {
    "coreFiles": count_lines(["src/Facturation.Core/**/*.cs"]),
    "dataFiles": count_lines(["src/Facturation.Data/**/*.cs", "src/Facturation.Data/**/*.sql"]),
    "platformFiles": count_lines(["src/Facturation.Platform/**/*.cs"]),
    "serviceFiles": count_lines(["src/Facturation.Service/**/*.cs"]),
    "appFiles": count_lines(["src/Facturation.App/**/*.cs", "src/Facturation.App/**/*.xaml", "src/Facturation.App/**/*.resx"]),
    "desktopTestFiles": count_lines(["tests/**/*.cs"]),
    "apiFiles": count_lines(["cloud/api/app/**/*.py"]),
    "apiTestFiles": count_lines(["cloud/api/tests/*.py"]),
    "migrationFiles": count_lines(["cloud/api/alembic/versions/*.py"]),
    "adminFiles": count_lines(["cloud/admin/src/pages/**/*.ts*", "cloud/admin/src/services/**/*.ts*", "cloud/admin/src/features/**/*.ts*", "cloud/admin/src/layouts/*.tsx"]),
    "docFiles": count_lines(["docs/**/*.md", "README.md", "src/*/README.md", "tests/README.md", "installer/README.md"]),
}
# A leading "-" in the pattern below excludes the END of a range such as E71-E79, which is not a real reference.
ids = {}
for f in glob.glob(str(ROOT / "tests/**/*.cs"), recursive=True) + glob.glob(str(ROOT / "cloud/api/tests/*.py")):
    for x in re.findall(r"(?<![A-Za-z0-9-])E(\d{2,3})(?!\d)", Path(f).read_text(encoding="utf-8")):
        if 1 <= int(x) <= 148:
            ids[int(x)] = True
macros = []
for key, (files, loc) in metrics.items():
    name = key.replace("Files", "")
    name = name[0].upper() + name[1:]
    macros.append(f"\\newcommand{{\\m{name}Files}}{{{files}}}\\newcommand{{\\m{name}Loc}}{{{loc}}}")
macros.append(f"\\newcommand{{\\mDesktopTests}}{{{sum(len(v) for v in desktop.values())}}}")
macros.append(f"\\newcommand{{\\mDesktopCases}}{{{cases}}}")
macros.append(f"\\newcommand{{\\mBackendTests}}{{{len(backend)}}}")
macros.append(f"\\newcommand{{\\mEndpoints}}{{{len(endpoints)}}}")
macros.append(f"\\newcommand{{\\mEndpointStubs}}{{{sum(1 for e in endpoints if e['stub'])}}}")
macros.append(f"\\newcommand{{\\mAcceptanceRef}}{{{len(ids)}}}")
macros.append("\\newcommand{\\mAcceptanceIds}{" + ", ".join("E%02d" % i for i in sorted(ids)) + "}")
(OUT / "metrics.tex").write_text("\n".join(macros) + "\n", encoding="utf-8")
print("endpoints", len(endpoints), "backend tests", len(backend), "desktop tests", sum(len(v) for v in desktop.values()), "acceptance ids", len(ids))
