from datetime import datetime

from sqlmodel import Field, SQLModel

from app.models.base import utcnow


class JobRun(SQLModel, table=True):
    """One row per scheduled job: when it last ran and how it went."""
    __tablename__ = "job_runs"
    name: str = Field(primary_key=True, max_length=60)
    last_started_at: datetime | None = None
    last_finished_at: datetime | None = None
    last_status: str = ""  # ok | error | running
    last_error: str = ""
    runs: int = 0


class Counter(SQLModel, table=True):
    """Numbers that go up by one and are never given twice."""
    __tablename__ = "counters"
    name: str = Field(primary_key=True, max_length=40)
    value: int = 0


class NotificationSent(SQLModel, table=True):
    """Remembers which conditions were already alerted, so each is announced once."""
    __tablename__ = "notifications_sent"
    key: str = Field(primary_key=True, max_length=200)
    sent_at: datetime = Field(default_factory=utcnow, nullable=False, index=True)
    channels: str = ""
