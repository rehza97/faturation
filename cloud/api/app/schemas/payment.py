from datetime import date, timedelta
from typing import Literal

from pydantic import BaseModel, Field, field_validator

LARGEST_AMOUNT = 100_000_000_00  # one hundred million dinars, in centimes: more is a typing mistake


class PaymentIn(BaseModel):
    """Money received. Without a date it was received today."""
    amount_centimes: int = Field(ge=1, le=LARGEST_AMOUNT)
    method: Literal["cash", "ccp", "baridimob", "transfer", "cheque", "other"] = "cash"
    reference: str = Field(default="", max_length=120)
    paid_on: date | None = None

    @field_validator("paid_on")
    @classmethod
    def _not_in_the_future(cls, v: date | None) -> date | None:
        if v is not None and v > date.today() + timedelta(days=1):  # one day of room for the time zones
            raise ValueError("a payment cannot be dated in the future")
        return v


class PaymentCancel(BaseModel):
    reason: str = Field(min_length=3, max_length=300)
