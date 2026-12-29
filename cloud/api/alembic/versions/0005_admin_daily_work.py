"""What the admin needs every day: city and note of a customer, note of a licence, version seen on each PC.

Also makes the key hash unique: a short activation key is found by its hash alone.

Revision ID: 0005
Revises: 0004
"""
import sqlalchemy as sa
from alembic import op

revision = "0005"
down_revision = "0004"
branch_labels = None
depends_on = None


def upgrade() -> None:
    with op.batch_alter_table("customer_accounts") as batch:
        batch.add_column(sa.Column("city", sa.String(), nullable=False, server_default=""))
        batch.add_column(sa.Column("note", sa.String(), nullable=False, server_default=""))
        batch.add_column(sa.Column("created_at", sa.DateTime(timezone=True), nullable=True))  # unknown for the customers that exist
    with op.batch_alter_table("licenses") as batch:
        batch.add_column(sa.Column("note", sa.String(), nullable=False, server_default=""))
    with op.batch_alter_table("devices") as batch:
        batch.add_column(sa.Column("app_version", sa.String(), nullable=False, server_default=""))
    op.create_index("uq_licenses_activation_secret_hash", "licenses", ["activation_secret_hash"], unique=True)


def downgrade() -> None:
    op.drop_index("uq_licenses_activation_secret_hash", table_name="licenses")
    with op.batch_alter_table("devices") as batch:
        batch.drop_column("app_version")
    with op.batch_alter_table("licenses") as batch:
        batch.drop_column("note")
    with op.batch_alter_table("customer_accounts") as batch:
        for column in ("created_at", "note", "city"):
            batch.drop_column(column)
