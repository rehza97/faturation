"""Cloud licensing entities (blueprint diagrams 11-12). A CustomerAccount is the paying client, not a shop's retail customer."""
import uuid
from datetime import date, datetime

from sqlalchemy import BigInteger, Index
from sqlmodel import Field, SQLModel, UniqueConstraint

from app.models.base import utcnow


class CustomerAccount(SQLModel, table=True):
    __tablename__ = "customer_accounts"
    customer_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    business_name: str
    contact: str = ""
    city: str = ""
    note: str = ""
    status: str = "active"
    created_at: datetime | None = Field(default_factory=utcnow)
    search_text: str = ""  # name, city, contact and note without accents or capitals (services/customers.py)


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
    price_centimes: int | None = Field(default=None, sa_type=BigInteger)  # proposed at a sale; the seller may change it
    updates_until_term_end: bool = True # updates released after the end date need a renewal; security fixes stay free
    is_active: bool = True              # inactive plans cannot be given to new licences; existing ones keep working
    created_at: datetime = Field(default_factory=utcnow)


class License(SQLModel, table=True):
    __tablename__ = "licenses"
    __table_args__ = (Index("uq_licenses_activation_secret_hash", "activation_secret_hash", unique=True),)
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
    # A short key is looked up by this hash. Never log or store the raw key.
    activation_secret_hash: str
    note: str = ""
    # Everything asked for so far: the sale and each renewal. What is still owed = this minus the payments.
    billed_centimes: int = Field(default=0, sa_type=BigInteger)


PAYMENT_METHODS = ("cash", "ccp", "baridimob", "transfer", "cheque", "other")


class LicensePayment(SQLModel, table=True):
    """Money received for a licence. Never changed or deleted: a mistake is cancelled with a reason, and its receipt number stays used."""
    __tablename__ = "license_payments"
    payment_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    license_id: uuid.UUID = Field(foreign_key="licenses.license_id", index=True)
    receipt_number: str = Field(unique=True, max_length=20)  # 2026-0001
    amount_centimes: int = Field(sa_type=BigInteger)
    method: str = "cash"
    reference: str = ""
    paid_on: date
    recorded_by: str
    recorded_at: datetime = Field(default_factory=utcnow)
    cancelled_at: datetime | None = None
    cancelled_by: str = ""
    cancel_reason: str = ""


class Device(SQLModel, table=True):
    __tablename__ = "devices"
    device_id: uuid.UUID = Field(default_factory=uuid.uuid4, primary_key=True)
    license_id: uuid.UUID = Field(foreign_key="licenses.license_id", index=True)
    credential_digest: str
    public_identity: str = ""
    status: str = "active"
    last_seen: datetime | None = None
    pc_name: str = ""      # the Windows name, told by the program
    label: str = ""        # a better name given in the admin panel
    backup_is_off: bool = False  # the shop chose not to send its backups here
    app_version: str = ""  # told by the PC when it looks for updates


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
