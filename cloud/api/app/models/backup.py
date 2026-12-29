"""Backups that the shops keep on this server. The files stay locked: only the shop's recovery code opens them (ADR 0022)."""
import uuid
from datetime import datetime

from sqlalchemy import BigInteger
from sqlmodel import Field, SQLModel, UniqueConstraint

from app.models.base import utcnow


class ShopBackup(SQLModel, table=True):
    __tablename__ = "shop_backups"
    __table_args__ = (UniqueConstraint("device_id", "sha256"),)  # the same file sent twice is one backup
    backup_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    device_id: uuid.UUID = Field(foreign_key="devices.device_id", index=True)
    license_id: uuid.UUID = Field(foreign_key="licenses.license_id", index=True)
    shop_name: str = ""
    made_at: str = ""  # the shop's own clock, as written in the file
    schema_version: int = 0
    size: int = Field(sa_type=BigInteger)
    sha256: str = Field(max_length=64)
    received_at: datetime = Field(default_factory=utcnow, index=True)
    checked_at: datetime | None = None
    damaged_at: datetime | None = None


class RestoreLink(SQLModel, table=True):
    """A secret address, good for some days, where a shop downloads one of its backups."""
    __tablename__ = "restore_links"
    link_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    backup_id: uuid.UUID | None = Field(default=None, foreign_key="shop_backups.backup_id", index=True)  # None once the backup is gone
    license_id: uuid.UUID = Field(foreign_key="licenses.license_id", index=True)
    backup_made_at: str = ""
    token_hash: str = Field(unique=True, max_length=64)  # the address itself is shown once and never stored
    created_by: str
    created_at: datetime = Field(default_factory=utcnow, index=True)
    expires_at: datetime
    cancelled_at: datetime | None = None
    downloads: int = 0
    last_download_at: datetime | None = None
