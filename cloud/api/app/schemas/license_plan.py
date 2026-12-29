from pydantic import BaseModel, Field, field_validator

from app.models.licensing import EXPIRY_MODES
from app.schemas.payment import LARGEST_AMOUNT


class PlanCreate(BaseModel):
    name: str = Field(min_length=2, max_length=60)
    seats: int = Field(ge=1, le=1000)
    price_centimes: int | None = Field(default=None, ge=0, le=LARGEST_AMOUNT)
    term_months: int | None = Field(default=12, ge=1, le=120)  # None = perpetual
    expiry_mode: str = "read_only"
    post_expiry_grace_days: int = Field(default=7, ge=0, le=365)
    offline_grace_days: int = Field(default=14, ge=0, le=365)
    updates_until_term_end: bool = True

    @field_validator("expiry_mode")
    @classmethod
    def _mode(cls, v: str) -> str:
        if v not in EXPIRY_MODES:
            raise ValueError(f"expiry_mode must be one of {EXPIRY_MODES}")
        return v


class PlanUpdate(BaseModel):
    """Every field optional. Changing a plan affects NEW entitlements only; PCs already activated keep theirs until they re-verify."""
    seats: int | None = Field(default=None, ge=1, le=1000)
    price_centimes: int | None = Field(default=None, ge=0, le=LARGEST_AMOUNT)
    term_months: int | None = Field(default=None, ge=1, le=120)
    expiry_mode: str | None = None
    post_expiry_grace_days: int | None = Field(default=None, ge=0, le=365)
    offline_grace_days: int | None = Field(default=None, ge=0, le=365)
    updates_until_term_end: bool | None = None
    is_active: bool | None = None

    @field_validator("expiry_mode")
    @classmethod
    def _mode(cls, v: str | None) -> str | None:
        if v is not None and v not in EXPIRY_MODES:
            raise ValueError(f"expiry_mode must be one of {EXPIRY_MODES}")
        return v
