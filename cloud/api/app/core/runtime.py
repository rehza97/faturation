"""Reads what the backup sidecar wrote (latest.json + dumps), for the health page and the stale-backup alert."""
import json
from datetime import datetime, timezone
from pathlib import Path


def read_backup_status(directory: Path, now: datetime | None = None) -> dict:
    now = now or datetime.now(timezone.utc)
    status: dict = {"configured": directory.is_dir()}
    if not status["configured"]:
        return status
    dumps = sorted(directory.glob("facturation-*.sql.gz"), key=lambda p: p.stat().st_mtime, reverse=True)
    status["count"] = len(dumps)
    if dumps:
        newest = datetime.fromtimestamp(dumps[0].stat().st_mtime, tz=timezone.utc)
        status.update(newest=dumps[0].name, size_bytes=dumps[0].stat().st_size, age_hours=(now - newest).total_seconds() / 3600)
    marker = directory / "latest.json"
    status["last_attempt_ok"] = True
    if marker.is_file():
        try:
            status["last_attempt_ok"] = bool(json.loads(marker.read_text()).get("ok", True))
        except (ValueError, OSError):
            status["last_attempt_ok"] = False
    return status
