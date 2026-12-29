import uuid
from datetime import datetime

from sqlalchemy import JSON, Column
from sqlmodel import Field, SQLModel

from app.models.base import utcnow


class AdminAccount(SQLModel, table=True):
    __tablename__ = "admin_accounts"
    id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    email: str = Field(index=True, unique=True)
    name: str = ""
    password_hash: str
    # owner: everything | support: errors, PCs | finance: customers, licences. Both may look at customers, licences, plans and PCs.
    role: str = "owner"
    is_active: bool = True
    # Bumped on password change; older tokens are rejected.
    token_version: int = 0
    # Two-factor (core/mfa.py): secret stored sealed, never in clear.
    totp_secret_enc: str | None = None
    totp_enabled: bool = False
    totp_last_step: int = 0
    recovery_codes: list = Field(default_factory=list, sa_column=Column(JSON, nullable=False))
    created_at: datetime = Field(default_factory=utcnow)
