"""Payments of licences, backups of the shops, names of PCs, proven error reports, and a searchable customer.

Revision ID: 0006
Revises: 0005
"""
import unicodedata

import sqlalchemy as sa
from alembic import op

revision = "0006"
down_revision = "0005"
branch_labels = None
depends_on = None

MOMENT = sa.DateTime(timezone=True)


def _text(name: str) -> sa.Column:
    return sa.Column(name, sa.String(), nullable=False, server_default="")


def _plain(text: str) -> str:
    return "".join(c for c in unicodedata.normalize("NFD", text) if not unicodedata.combining(c)).lower()


def _fill_search_text() -> None:
    customers = sa.table("customer_accounts", *(sa.column(c) for c in ("customer_id", "business_name", "city", "contact", "note", "search_text")))
    connection = op.get_bind()
    for row in connection.execute(sa.select(customers)).all():
        text = _plain(" ".join((row.business_name, row.city, row.contact, row.note)))
        connection.execute(customers.update().where(customers.c.customer_id == row.customer_id).values(search_text=text))


def upgrade() -> None:
    with op.batch_alter_table("customer_accounts") as batch:
        batch.add_column(_text("search_text"))
    _fill_search_text()
    with op.batch_alter_table("license_plans") as batch:
        batch.add_column(sa.Column("price_centimes", sa.BigInteger(), nullable=True))
    with op.batch_alter_table("licenses") as batch:
        batch.add_column(sa.Column("billed_centimes", sa.BigInteger(), nullable=False, server_default="0"))
    with op.batch_alter_table("devices") as batch:
        batch.add_column(_text("pc_name"))
        batch.add_column(_text("label"))
        batch.add_column(sa.Column("backup_is_off", sa.Boolean(), nullable=False, server_default=sa.false()))
    with op.batch_alter_table("error_events") as batch:
        batch.add_column(sa.Column("is_proven", sa.Boolean(), nullable=False, server_default=sa.false()))
    op.create_index("ix_error_events_is_proven", "error_events", ["is_proven"])
    op.create_table("counters", sa.Column("name", sa.String(40), primary_key=True), sa.Column("value", sa.Integer(), nullable=False))
    op.create_table(
        "license_payments",
        sa.Column("payment_id", sa.Uuid(), primary_key=True),
        sa.Column("license_id", sa.Uuid(), sa.ForeignKey("licenses.license_id"), nullable=False),
        sa.Column("receipt_number", sa.String(20), nullable=False, unique=True),
        sa.Column("amount_centimes", sa.BigInteger(), nullable=False),
        sa.Column("method", sa.String(), nullable=False), sa.Column("reference", sa.String(), nullable=False),
        sa.Column("paid_on", sa.Date(), nullable=False),
        sa.Column("recorded_by", sa.String(), nullable=False), sa.Column("recorded_at", MOMENT, nullable=False),
        sa.Column("cancelled_at", MOMENT, nullable=True), sa.Column("cancelled_by", sa.String(), nullable=False), sa.Column("cancel_reason", sa.String(), nullable=False))
    op.create_index("ix_license_payments_license_id", "license_payments", ["license_id"])
    op.create_table(
        "shop_backups",
        sa.Column("backup_id", sa.Uuid(), primary_key=True),
        sa.Column("device_id", sa.Uuid(), sa.ForeignKey("devices.device_id"), nullable=False),
        sa.Column("license_id", sa.Uuid(), sa.ForeignKey("licenses.license_id"), nullable=False),
        sa.Column("shop_name", sa.String(), nullable=False), sa.Column("made_at", sa.String(), nullable=False),
        sa.Column("schema_version", sa.Integer(), nullable=False), sa.Column("size", sa.BigInteger(), nullable=False),
        sa.Column("sha256", sa.String(64), nullable=False), sa.Column("received_at", MOMENT, nullable=False),
        sa.Column("checked_at", MOMENT, nullable=True), sa.Column("damaged_at", MOMENT, nullable=True),
        sa.UniqueConstraint("device_id", "sha256"))
    for column in ("device_id", "license_id", "received_at"):
        op.create_index(f"ix_shop_backups_{column}", "shop_backups", [column])
    op.create_table(
        "restore_links",
        sa.Column("link_id", sa.Uuid(), primary_key=True),
        sa.Column("backup_id", sa.Uuid(), sa.ForeignKey("shop_backups.backup_id"), nullable=True),
        sa.Column("license_id", sa.Uuid(), sa.ForeignKey("licenses.license_id"), nullable=False),
        sa.Column("backup_made_at", sa.String(), nullable=False), sa.Column("token_hash", sa.String(64), nullable=False, unique=True),
        sa.Column("created_by", sa.String(), nullable=False), sa.Column("created_at", MOMENT, nullable=False), sa.Column("expires_at", MOMENT, nullable=False),
        sa.Column("cancelled_at", MOMENT, nullable=True), sa.Column("downloads", sa.Integer(), nullable=False), sa.Column("last_download_at", MOMENT, nullable=True))
    for column in ("backup_id", "license_id", "created_at"):
        op.create_index(f"ix_restore_links_{column}", "restore_links", [column])


def downgrade() -> None:
    for table in ("restore_links", "shop_backups", "license_payments", "counters"):
        op.drop_table(table)
    op.drop_index("ix_error_events_is_proven", table_name="error_events")
    for table, columns in (("error_events", ["is_proven"]), ("devices", ["backup_is_off", "label", "pc_name"]), ("licenses", ["billed_centimes"]),
                           ("license_plans", ["price_centimes"]), ("customer_accounts", ["search_text"])):
        with op.batch_alter_table(table) as batch:
            for column in columns:
                batch.drop_column(column)
