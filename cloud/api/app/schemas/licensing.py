import uuid
from datetime import datetime
from typing import Literal

from pydantic import BaseModel, Field

from app.schemas.payment import LARGEST_AMOUNT, PaymentIn


class CustomerCreate(BaseModel):
    business_name: str = Field(min_length=2, max_length=120)
    contact: str = Field(default="", max_length=200)
    city: str = Field(default="", max_length=80)
    note: str = Field(default="", max_length=1000)


class CustomerUpdate(BaseModel):
    business_name: str | None = Field(default=None, min_length=2, max_length=120)
    contact: str | None = Field(default=None, max_length=200)
    city: str | None = Field(default=None, max_length=80)
    note: str | None = Field(default=None, max_length=1000)


class LicenseCreate(BaseModel):
    customer_id: uuid.UUID
    plan_id: uuid.UUID
    price_centimes: int | None = Field(default=None, ge=0, le=LARGEST_AMOUNT)  # None = the price of the plan
    payment: PaymentIn | None = None                                         # money received at the same moment


class LicenseUpdate(BaseModel):
    """Every field optional. The end date is for a gift of some days or a correction; a paid term is added with renew."""
    status: Literal["active", "suspended", "revoked"] | None = None
    expires_at: datetime | None = None
    note: str | None = Field(default=None, max_length=1000)
    billed_centimes: int | None = Field(default=None, ge=0, le=LARGEST_AMOUNT)  # correction of what was asked so far


class LicenseRenew(BaseModel):
    price_centimes: int | None = Field(default=None, ge=0, le=LARGEST_AMOUNT)  # None = the price of the plan
    payment: PaymentIn | None = None
    months: int | None = Field(default=None, ge=1, le=120)  # None = the term the licence was sold with


class ActivateRequest(BaseModel):
    activation_key: str = Field(min_length=10, max_length=200)
    installation_id: str = Field(min_length=8, max_length=64)
    public_identity: str = Field(default="", max_length=200)  # machine fingerprint hash, shown to the helpdesk
    pc_name: str = Field(default="", max_length=100)


class ValidateRequest(BaseModel):
    """What the PC tells about itself. Programs before 0.1.4 send nothing."""
    pc_name: str = Field(default="", max_length=100)
    backup_is_off: bool = False


class DeviceUpdate(BaseModel):
    label: str = Field(max_length=60)  # empty = the Windows name is shown again


class CustomerEmail(BaseModel):
    """A message for the address in the customer's own record; the address cannot be chosen here."""
    subject: str = Field(min_length=3, max_length=150, pattern=r"^[^\r\n]+$")
    body: str = Field(min_length=3, max_length=4000)
