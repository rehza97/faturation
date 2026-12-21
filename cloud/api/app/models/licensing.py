"""Cloud licensing entities (blueprint diagrams 11-12). A CustomerAccount is the paying client, not a shop's retail customer."""
import uuid
from datetime import datetime

from sqlmodel import Field, SQLModel, UniqueConstraint

from app.models.base import utcnow


class CustomerAccount(SQLModel, table=True):
    __tablename__ = "customer_accounts"
    customer_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    business_name: str
    contact: str = ""
    status: str = "active"


EXPIRY_MODES = ("warn_only", "block_selling", "read_only")


class LicensePlan(SQLModel, table=True):
    """A licence type the admin defines (ADR 0006). Its values are copied into every signed entitlement."""
    __tablename__ = "license_plans"
    plan_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    name: str = Field(unique=True, index=True)
    seats: int                          # how many PCs may be activated
    term_months: int | None = None      # None = perpetual (never expires)
    expiry_mode: str = "read_only"      # what the PC does once the term AND post-expiry grace have passed
    post_expiry_grace_days: int = 7     # days after the end date before expiry_mode applies
    offline_grace_days: int = 14        # days a PC may run without a successful online check (separate clock)
    updates_until_term_end: bool = True # updates released after the end date need a renewal; security fixes stay free
    is_active: bool = True              # inactive plans cannot be given to new licences; existing ones keep working
    created_at: datetime = Field(default_factory=utcnow)


class License(SQLModel, table=True):
    __tablename__ = "licenses"
    license_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    customer_id: uuid.UUID = Field(foreign_key="customer_accounts.customer_id", index=True)
    plan_id: uuid.UUID | None = Field(default=None, foreign_key="license_plans.plan_id", index=True)
    # Terms as SOLD: copied from the plan when the licence is created (ADR 0009 #5). Editing the plan later does not touch these;
    # the owner must deliberately call "apply plan terms". Names match LicensePlan so both can be signed by build_entitlement.
    seat_limit: int
    plan_name: str = ""
    term_months: int | None = None
    expiry_mode: str = "read_only"
    post_expiry_grace_days: int = 7
    offline_grace_days: int = 14
    updates_until_term_end: bool = True
    status: str = "active"
    issued_at: datetime = Field(default_factory=utcnow)
    expires_at: datetime | None = None
    entitlement_version: int = 1
    activation_secret_hash: str  # never log or store the raw secret


class Device(SQLModel, table=True):
    __tablename__ = "devices"
    device_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    license_id: uuid.UUID = Field(foreign_key="licenses.license_id", index=True)
    credential_digest: str
    public_identity: str = ""
    status: str = "active"
    last_seen: datetime | None = None


class Activation(SQLModel, table=True):
    __tablename__ = "activations"
    __table_args__ = (UniqueConstraint("installation_id"),)
    activation_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    device_id: uuid.UUID = Field(foreign_key="devices.device_id", index=True)
    license_id: uuid.UUID = Field(foreign_key="licenses.license_id", index=True)
    installation_id: str  # idempotent activation (E73)
    created_at: datetime = Field(default_factory=utcnow)
    revoked_at: datetime | None = None
    entitlement_version: int = 1
