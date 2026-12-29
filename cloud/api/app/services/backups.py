"""Backups of the shops on this server: receive, keep, check, and give back through a secret address (ADR 0030).

The server never opens a backup: the shop's data stays locked with a key that only the shop has. It reads the short description beside it.
"""
import asyncio
import hashlib
import json
import logging
import secrets
import shutil
import uuid
import zipfile
from collections import defaultdict
from collections.abc import AsyncIterator
from datetime import datetime, timedelta
from pathlib import Path

from sqlalchemy import func, update
from sqlalchemy.exc import IntegrityError
from sqlmodel import select

from app.core.config import settings
from app.core.security import hash_secret
from app.core.updates import as_utc
from app.models.backup import RestoreLink, ShopBackup
from app.models.licensing import Activation, Device, License
from app.workers.retention_plan import plan_retention

logger = logging.getLogger("facturation.backups")
EXTENSION = ".fcsauv"
UNFINISHED = ".part"
DESCRIPTION, DATABASE = "info.json", "shop.db"
LARGEST_DESCRIPTION = 64 * 1024
CLEAR_DATABASE = b"SQLite format 3\x00"
CHUNK = 1024 * 1024


class BackupRefused(Exception):
    """`code` is stable: the program and the panel translate it. `status` is the HTTP status."""

    def __init__(self, code: str, status: int) -> None:
        super().__init__(code)
        self.code, self.status = code, status


def file_of(backup: ShopBackup) -> Path:
    """Where a backup is kept: one folder for each PC. Both parts are identifiers made here, never text from outside."""
    return Path(settings.BACKUP_DIR) / str(backup.device_id) / f"{backup.backup_id}{EXTENSION}"


def free_disk_gb(folder: Path) -> float:
    """Free space on the disk of a folder, which must exist."""
    return shutil.disk_usage(folder).free / 1024**3


# ---------------------------------------------------------------- receive

def _describe(file: Path) -> dict:
    """The description inside the file. Refuses what is not a backup, and a database that is not locked: it must never be kept here."""
    try:
        with zipfile.ZipFile(file) as archive:
            if archive.getinfo(DESCRIPTION).file_size > LARGEST_DESCRIPTION:
                raise BackupRefused("backup_unreadable", 422)
            info = json.loads(archive.read(DESCRIPTION).decode("utf-8-sig"))
            with archive.open(DATABASE) as database:
                is_clear = database.read(len(CLEAR_DATABASE)) == CLEAR_DATABASE
        if is_clear or not isinstance(info, dict):
            raise BackupRefused("backup_unreadable", 422)
        info = {name.lower(): value for name, value in info.items()}
        return {"shop_name": str(info.get("shopname") or "")[:200], "made_at": str(info.get("madeat") or "")[:19], "schema_version": int(info.get("schemaversion") or 0)}
    except (zipfile.BadZipFile, KeyError, ValueError, TypeError, NotImplementedError, RuntimeError, EOFError) as error:
        raise BackupRefused("backup_unreadable", 422) from error


async def _write(target: Path, chunks: AsyncIterator[bytes]) -> tuple[str, int]:
    """Writes what arrives and gives its hash and size. Stops as soon as it is too big."""
    sha, size, limit = hashlib.sha256(), 0, settings.MAX_BACKUP_MB * 1024 * 1024
    with target.open("wb") as out:
        async for chunk in chunks:
            size += len(chunk)
            if size > limit:
                raise BackupRefused("backup_too_large", 413)
            sha.update(chunk)
            await asyncio.to_thread(out.write, chunk)
    return sha.hexdigest(), size


async def known_backup(session, device_id: uuid.UUID, sha256: str) -> ShopBackup | None:
    """The same file of the same PC, when it is already here in good state."""
    return (await session.execute(select(ShopBackup).where(ShopBackup.device_id == device_id, ShopBackup.sha256 == sha256))).scalar_one_or_none()


async def check_room(session, device_id: uuid.UUID, announced_size: int, now: datetime) -> None:
    """Refuses before anything is sent: too big, too often, or a disk that is almost full."""
    if announced_size > settings.MAX_BACKUP_MB * 1024 * 1024:
        raise BackupRefused("backup_too_large", 413)
    today = (await session.execute(select(func.count()).select_from(ShopBackup)
                                   .where(ShopBackup.device_id == device_id, ShopBackup.received_at > now - timedelta(days=1)))).scalar_one()
    if today >= settings.MAX_BACKUPS_PER_DAY:
        raise BackupRefused("backup_too_often", 429)
    root = Path(settings.BACKUP_DIR)
    root.mkdir(parents=True, exist_ok=True)
    if free_disk_gb(root) - announced_size / 1024**3 < settings.MIN_FREE_DISK_GB:
        raise BackupRefused("server_full", 507)


async def receive(session, device_id: uuid.UUID, license_id: uuid.UUID, announced_sha: str, chunks: AsyncIterator[bytes], now: datetime) -> ShopBackup:
    """Keeps a backup. It appears in the list only when it arrived whole; whatever goes wrong before leaves nothing behind."""
    backup = ShopBackup(device_id=device_id, license_id=license_id, sha256=announced_sha, size=0, received_at=now)
    target = file_of(backup)
    target.parent.mkdir(parents=True, exist_ok=True)
    unfinished = target.with_suffix(UNFINISHED)
    try:
        sha, backup.size = await _write(unfinished, chunks)
        if not secrets.compare_digest(sha, announced_sha):
            raise BackupRefused("backup_damaged", 422)
        for name, value in (await asyncio.to_thread(_describe, unfinished)).items():
            setattr(backup, name, value)
        unfinished.replace(target)
        session.add(backup)
        await session.commit()
        return backup
    except IntegrityError as error:  # the same file arrived twice at the same moment; the other one is kept
        target.unlink(missing_ok=True)
        await session.rollback()
        raise BackupRefused("backup_known", 409) from error
    except BaseException:  # also a line that was cut
        target.unlink(missing_ok=True)
        raise
    finally:
        unfinished.unlink(missing_ok=True)


# ---------------------------------------------------------------- keep and check

async def forget(session, backup: ShopBackup) -> None:
    """Removes one backup, first from the list and then from the disk, so the list never names a file that is gone."""
    await session.execute(update(RestoreLink).where(RestoreLink.backup_id == backup.backup_id).values(backup_id=None))
    await session.delete(backup)
    await session.commit()
    file_of(backup).unlink(missing_ok=True)


async def apply_retention(session, now: datetime) -> int:
    """Removes the old backups of each PC beyond what is kept. A backup with an open restore address always stays (E84)."""
    pinned = set((await session.execute(select(RestoreLink.backup_id).where(RestoreLink.cancelled_at.is_(None), RestoreLink.expires_at > now))).scalars())
    of_device: dict[uuid.UUID, list[ShopBackup]] = defaultdict(list)
    for backup in (await session.execute(select(ShopBackup))).scalars():
        of_device[backup.device_id].append(backup)
    removed = 0
    for backups in of_device.values():
        by_id = {b.backup_id: b for b in backups}
        good = [(b.backup_id, as_utc(b.received_at)) for b in backups if b.damaged_at is None]
        doomed = plan_retention(good, settings.BACKUP_RETENTION_DAILY, settings.BACKUP_RETENTION_MONTHLY, pinned)
        doomed |= {b.backup_id for b in backups if b.damaged_at and as_utc(b.damaged_at) < now - timedelta(days=30) and b.backup_id not in pinned}
        for backup_id in doomed:
            await forget(session, by_id[backup_id])
            removed += 1
    _remove_unfinished(now)
    return removed


def _remove_unfinished(now: datetime) -> None:
    """A server that stopped during an upload leaves a part of a file."""
    root = Path(settings.BACKUP_DIR)
    for part in root.glob(f"*/*{UNFINISHED}") if root.is_dir() else []:
        if part.stat().st_mtime < (now - timedelta(days=1)).timestamp():
            part.unlink(missing_ok=True)


def _hash_of(file: Path) -> str | None:
    if not file.is_file():
        return None
    with file.open("rb") as content:
        return hashlib.file_digest(content, "sha256").hexdigest()


async def verify_all(session, now: datetime) -> list[ShopBackup]:
    """Reads every backup again and marks those that are missing or changed. Gives the newly damaged ones."""
    damaged = []
    for backup in (await session.execute(select(ShopBackup).where(ShopBackup.damaged_at.is_(None)))).scalars().all():
        is_good = await asyncio.to_thread(_hash_of, file_of(backup)) == backup.sha256
        backup.checked_at = now
        if not is_good:
            backup.damaged_at = now
            damaged.append(backup)
        session.add(backup)
        await session.commit()
    return damaged


# ---------------------------------------------------------------- give back

async def create_link(session, backup: ShopBackup, by: str, now: datetime) -> tuple[RestoreLink, str]:
    """A new secret address for one backup. Gives its secret part, which cannot be read again later."""
    if backup.damaged_at is not None or not file_of(backup).is_file():
        raise BackupRefused("backup_damaged", 409)
    token = secrets.token_urlsafe(32)
    link = RestoreLink(backup_id=backup.backup_id, license_id=backup.license_id, backup_made_at=backup.made_at, token_hash=hash_secret(token),
                       created_by=by, created_at=now, expires_at=now + timedelta(hours=settings.RESTORE_LINK_HOURS))
    session.add(link)
    return link, token


async def open_link(session, token: str, now: datetime) -> tuple[RestoreLink, ShopBackup]:
    """The backup behind an address. A wrong, an old and a cancelled address all look the same."""
    link = (await session.execute(select(RestoreLink).where(RestoreLink.token_hash == hash_secret(token)))).scalar_one_or_none()
    backup = await session.get(ShopBackup, link.backup_id) if link and link.backup_id else None
    if backup is None or link.cancelled_at is not None or as_utc(link.expires_at) <= now or not file_of(backup).is_file():
        raise BackupRefused("link_not_valid", 404)
    return link, backup


def latest_of_devices():
    """Each active PC of a running licence, with the moment of its last good one. Before the first one: the moment of its activation, so that a new shop is not late at once."""
    return (select(Device, License, func.coalesce(func.max(ShopBackup.received_at), func.max(Activation.created_at)).label("last_backup"))
            .join(License, License.license_id == Device.license_id)
            .outerjoin(Activation, Activation.device_id == Device.device_id)
            .outerjoin(ShopBackup, (ShopBackup.device_id == Device.device_id) & ShopBackup.damaged_at.is_(None))
            .where(Device.status == "active", License.status == "active").group_by(Device.device_id, License.license_id))
