import uuid
from datetime import datetime

from sqlalchemy import JSON, Column
from sqlmodel import Field, SQLModel

from app.models.base import utcnow


class ErrorIssue(SQLModel, table=True):
    """One row per distinct problem (fingerprint); events pile up underneath it."""
    __tablename__ = "error_issues"
    fingerprint: str = Field(primary_key=True, max_length=64)
    kind: str = Field(index=True)
    title: str
    status: str = Field(default="open", index=True)  # open | resolved | ignored
    count: int = 1
    first_seen: datetime = Field(default_factory=utcnow)
    last_seen: datetime = Field(default_factory=utcnow, index=True)
    first_version: str = ""
    last_version: str = ""
    resolved_in_version: str | None = None
    regressed: bool = False  # a resolved issue showed up again


class ErrorEvent(SQLModel, table=True):
    __tablename__ = "error_events"
    id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    fingerprint: str = Field(foreign_key="error_issues.fingerprint", index=True, max_length=64)
    kind: str
    message: str
    stack: str = ""
    breadcrumbs: list = Field(default_factory=list, sa_column=Column(JSON, nullable=False))
    # Values involved in the failing action (personal data allowed; secrets redacted). Visible to owner/support only, deleted after 90 days.
    context: dict = Field(default_factory=dict, sa_column=Column(JSON, nullable=False))
    app_version: str = Field(default="", index=True)
    runtime_version: str = ""   # .NET / OS runtime
    platform: str = ""
    installation_id: str = Field(default="", index=True)
    # True when the PC proved who it is. Anybody can send the others, so they never stop a release or ring the owner.
    is_proven: bool = Field(default=False, index=True)
    shop_name: str = ""
    os_release: str = ""
    app_uptime_s: int | None = None
    memory_mb: int | None = None
    locale: str = ""
    db_schema_version: int | None = None
    user_note: str = ""
    occurred_at: datetime = Field(default_factory=utcnow)
    received_at: datetime = Field(default_factory=utcnow, index=True)

