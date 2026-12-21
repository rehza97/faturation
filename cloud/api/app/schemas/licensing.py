import uuid
from typing import Literal

from pydantic import BaseModel, Field


class CustomerCreate(BaseModel):
    business_name: str = Field(min_length=2, max_length=120)
    contact: str = Field(default="", max_length=200)


class LicenseCreate(BaseModel):
    customer_id: uuid.UUID
    plan_id: uuid.UUID


class LicenseStatusUpdate(BaseModel):
    status: Literal["active", "suspended", "revoked"]


class ActivateRequest(BaseModel):
    activation_key: str = Field(min_length=10, max_length=200)
    installation_id: str = Field(min_length=8, max_length=64)
    public_identity: str = Field(default="", max_length=200)  # machine fingerprint hash, shown to the helpdesk
