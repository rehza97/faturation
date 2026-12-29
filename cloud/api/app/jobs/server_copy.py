"""A second copy of the database dumps and of the shops' backups, in another folder of this server.

It helps against a file deleted by mistake or damaged. It does not help when the whole server is lost, unless COPIES_DIR is on another disk.
"""
import asyncio
import filecmp
import os
import shutil
from datetime import datetime, timedelta, timezone
from pathlib import Path

from sqlalchemy.ext.asyncio import AsyncSession

from app.core.config import settings
from app.core.scheduler import register
from app.services.backups import EXTENSION, free_disk_gb

DUMPS, SHOPS = "database", "shops"
PATTERNS = {DUMPS: "*.sql.gz", SHOPS: f"*/*{EXTENSION}"}


def _copy(source: Path, target: Path) -> None:
    """Copies under another name first and reads both again, so a bad copy never looks like a good one."""
    target.parent.mkdir(parents=True, exist_ok=True)
    unfinished = target.with_name(target.name + ".tmp")
    try:
        shutil.copyfile(source, unfinished)
        if not filecmp.cmp(source, unfinished, shallow=False):
            raise OSError(f"the copy of {source.name} is not the same as the original")
        unfinished.replace(target)
    finally:
        unfinished.unlink(missing_ok=True)


def mirror(source: Path, target: Path, pattern: str, now: datetime) -> int:
    """Copies what is missing. What is gone from the source stays COPIES_KEEP_DAYS more. A file here never changes once it is written."""
    copied, present = 0, set()
    for file in source.glob(pattern) if source.is_dir() else []:
        copy = target / file.relative_to(source)
        present.add(copy)
        try:
            if not copy.is_file() or copy.stat().st_size != file.stat().st_size:
                _copy(file, copy)
                copied += 1
            os.utime(copy, (now.timestamp(), now.timestamp()))  # the last day the original was seen
        except FileNotFoundError:
            continue  # the retention removed the original meanwhile
    limit = (now - timedelta(days=settings.COPIES_KEEP_DAYS)).timestamp()
    for copy in target.glob(pattern) if target.is_dir() else []:
        if copy not in present and copy.stat().st_mtime < limit:
            copy.unlink()
    return copied


def copy_everything(now: datetime) -> int:
    """One round over both sources. Raises when the disk is almost full: a full disk would stop the server itself."""
    root = Path(settings.COPIES_DIR)
    root.mkdir(parents=True, exist_ok=True)
    if free_disk_gb(root) < settings.MIN_FREE_DISK_GB:
        raise OSError("not enough free disk space for the second copy")
    return sum(mirror(Path(source), root / name, PATTERNS[name], now) for name, source in ((DUMPS, settings.DUMPS_DIR), (SHOPS, settings.BACKUP_DIR)))


@register("server-copy", timedelta(hours=6))
async def server_copy_job(_: AsyncSession) -> None:
    await asyncio.to_thread(copy_everything, datetime.now(timezone.utc))
