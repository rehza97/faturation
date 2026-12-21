"""Software releases (blueprint 3B/E63/E128): signed package hash, staged rollout, halt, compatibility with the host RPC version."""
import uuid
from datetime import datetime

from sqlalchemy import JSON, Column
from sqlmodel import Field, SQLModel

from app.models.base import utcnow


class AppRelease(SQLModel, table=True):
    __tablename__ = "app_releases"
    id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    version: str = Field(unique=True, index=True, max_length=40)  # strict x.y.z
    notes: str = ""
    status: str = Field(default="draft", index=True)  # draft | published | blocked
    is_security: bool = False      # bypasses the paid-update gate, never the safety blocks
    is_mandatory: bool = False     # every device that can reach it must install it
    rollout_percent: int = 100
    # RPC protocol version this build speaks; a client with a different one is blocked from an older host (E128).
    rpc_version: int = 1
    # [{name, sha256, size, kind: installer}]
    files: list = Field(default_factory=list, sa_column=Column(JSON, nullable=False))
    signature: str = ""            # Ed25519 over the manifest (core/entitlement.sign_message)
    created_at: datetime = Field(default_factory=utcnow)
    released_at: datetime | None = None
    halted_at: datetime | None = None
    halt_reason: str = ""


class UpdateEvent(SQLModel, table=True):
    """What one installation did about an update: notified, downloaded, installed, failed."""
    __tablename__ = "update_events"
    id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    installation_id: str = Field(index=True, max_length=64)
    from_version: str = Field(default="", max_length=40)
    to_version: str = Field(index=True, max_length=40)
    event: str = Field(max_length=30)
    detail: str = Field(default="", max_length=300)
    created_at: datetime = Field(default_factory=utcnow)
