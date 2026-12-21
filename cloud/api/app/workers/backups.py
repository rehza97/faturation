"""Backup storage maintenance. Retention is the ONLY path allowed to delete backups (uploader/host cannot)."""
import hashlib
import re
from datetime import datetime, timezone
from pathlib import Path

from app.core.celery_app import celery_app
from app.core.config import settings

_EPOCH = re.compile(r"^(?P<epoch>\d+)_(?P<id>[0-9a-f-]+)\.enc$")


def plan_retention(files: list[tuple[str, datetime]], keep_daily: int, keep_monthly: int, pinned: set[str] | None = None) -> set[str]:
    """Names to DELETE: keep the newest `keep_daily` days, then one per month for `keep_monthly` months,
    never a pinned file (selected by an active restore, E84)."""
    pinned = pinned or set()
    ordered = sorted(files, key=lambda f: f[1], reverse=True)
    keep: set[str] = set(pinned)
    days: set = set()
    months: set = set()
    for name, ts in ordered:
        day, month = ts.date(), (ts.year, ts.month)
        if day not in days and len(days) < keep_daily:
            days.add(day); keep.add(name)
        if month not in months and len(months) < keep_monthly:
            months.add(month); keep.add(name)
    return {name for name, _ in ordered if name not in keep}


@celery_app.task(name="backups.retention")
def retention(pinned: list[str] | None = None) -> dict:
    root = Path(settings.BACKUP_DIR)
    files = [(str(p), datetime.fromtimestamp(p.stat().st_mtime, tz=timezone.utc)) for p in root.rglob("*.enc")] if root.is_dir() else []
    doomed = plan_retention(files, settings.BACKUP_RETENTION_DAILY, settings.BACKUP_RETENTION_MONTHLY, set(pinned or []))
    for name in doomed:
        Path(name).unlink(missing_ok=True)
    return {"kept": len(files) - len(doomed), "deleted": len(doomed)}


@celery_app.task(name="backups.verify")
def verify() -> dict:
    """Re-reads every stored ciphertext and checks its sidecar .sha256 (corruption detection, E58)."""
    root, bad, checked = Path(settings.BACKUP_DIR), [], 0
    for p in (root.rglob("*.enc") if root.is_dir() else []):
        digest_file = p.with_suffix(".sha256")
        if not digest_file.is_file():
            continue
        checked += 1
        if hashlib.sha256(p.read_bytes()).hexdigest() != digest_file.read_text().strip():
            bad.append(str(p))
    return {"checked": checked, "corrupt": bad}
