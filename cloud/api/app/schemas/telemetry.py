import re
from datetime import datetime

from pydantic import BaseModel, Field, field_validator

from app.core.scrub import redact_context, redact_secrets

# Any short word. A fixed list made the server throw away the reports of every part the program gained later.
_KIND = re.compile(r"^[a-z][a-z_-]{1,29}$")
_FINGERPRINT = re.compile(r"^[0-9a-f]{16,64}$")


class BreadcrumbIn(BaseModel):
    """One recent user step (screen opened, command sent, result)."""
    ts: datetime
    type: str = Field(max_length=20)
    name: str = Field(max_length=200)

    @field_validator("name")
    @classmethod
    def _redact(cls, v: str) -> str:
        return redact_secrets(v, 200)


class ErrorEventIn(BaseModel):
    fingerprint: str = Field(min_length=16, max_length=64)
    kind: str
    message: str = Field(max_length=2000)
    stack: str = Field(default="", max_length=8000)
    breadcrumbs: list[BreadcrumbIn] = Field(default_factory=list, max_length=20)
    # The values involved in the failing action (ADR 0006). Secret-named fields are blanked server-side.
    context: dict[str, str] = Field(default_factory=dict, max_length=40)
    app_version: str = Field(default="", max_length=40)
    runtime_version: str = Field(default="", max_length=40)
    platform: str = Field(default="", max_length=100)
    installation_id: str = Field(default="", max_length=64)
    shop_name: str = Field(default="", max_length=200)
    os_release: str = Field(default="", max_length=60)
    app_uptime_s: int | None = Field(default=None, ge=0, le=10_000_000)
    memory_mb: int | None = Field(default=None, ge=0, le=1_000_000)
    locale: str = Field(default="", max_length=20)
    db_schema_version: int | None = Field(default=None, ge=0, le=10_000)
    user_note: str = Field(default="", max_length=1500)
    occurred_at: datetime

    @field_validator("fingerprint")
    @classmethod
    def _fp(cls, v: str) -> str:
        if not _FINGERPRINT.match(v):
            raise ValueError("invalid fingerprint")
        return v

    @field_validator("kind")
    @classmethod
    def _kind(cls, v: str) -> str:
        if not _KIND.match(v):
            raise ValueError("invalid kind")
        return v

    @field_validator("message", "stack", "user_note")
    @classmethod
    def _redact_text(cls, v: str) -> str:
        return redact_secrets(v, 8000)

    @field_validator("context")
    @classmethod
    def _redact_ctx(cls, v: dict[str, str]) -> dict[str, str]:
        return redact_context(v)


class ErrorIssueUpdate(BaseModel):
    status: str
    resolved_in_version: str | None = Field(default=None, max_length=40)

    @field_validator("status")
    @classmethod
    def _status(cls, v: str) -> str:
        if v not in {"open", "resolved", "ignored"}:
            raise ValueError("invalid status")
        return v
