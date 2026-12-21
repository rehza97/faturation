from pydantic import BaseModel, Field, field_validator

from app.core.updates import parse_version


class ReleaseCreate(BaseModel):
    version: str = Field(max_length=40)
    notes: str = Field(default="", max_length=5000)
    is_security: bool = False
    is_mandatory: bool = False
    rollout_percent: int = Field(default=100, ge=0, le=100)
    rpc_version: int = Field(default=1, ge=1)

    @field_validator("version")
    @classmethod
    def _v(cls, v: str) -> str:
        if parse_version(v) is None:
            raise ValueError("version must be x.y.z")
        return v.strip()


class ReleaseUpdate(BaseModel):
    notes: str | None = None
    rollout_percent: int | None = Field(default=None, ge=0, le=100)
    is_security: bool | None = None
    is_mandatory: bool | None = None


class UpdateEventIn(BaseModel):
    installation_id: str = Field(max_length=64)
    from_version: str = Field(default="", max_length=40)
    to_version: str = Field(max_length=40)
    event: str
    detail: str = Field(default="", max_length=300)

    @field_validator("event")
    @classmethod
    def _e(cls, v: str) -> str:
        if v not in {"notified", "download_started", "downloaded", "download_failed", "installed", "install_failed"}:
            raise ValueError("unknown event")
        return v
