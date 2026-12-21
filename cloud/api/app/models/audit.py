import uuid
from datetime import datetime

from sqlalchemy import JSON, Column
from sqlmodel import Field, SQLModel

from app.models.base import utcnow


class AuditLog(SQLModel, table=True):
    __tablename__ = "audit_logs"
    id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    actor: str = Field(index=True)
    action: str = Field(index=True)
    target_type: str
    target_id: str = Field(index=True)
    detail: dict = Field(default_factory=dict, sa_column=Column(JSON))
    at: datetime = Field(default_factory=utcnow, index=True)


class AdminLogin(SQLModel, table=True):
    """Every admin sign-in attempt, including unknown emails (brute-force visibility)."""
    __tablename__ = "admin_logins"
    id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    email: str = Field(index=True)
    ip: str = ""
    user_agent: str = ""
    success: bool = False
    reason: str = ""
    at: datetime = Field(default_factory=utcnow, index=True)
