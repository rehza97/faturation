"""license_plans table; licenses reference a plan instead of carrying their own grace_days (ADR 0006).

Revision ID: 0003
Revises: 0002
"""
import sqlalchemy as sa
from alembic import op

revision = "0003"
down_revision = "0002"
branch_labels = None
depends_on = None


def upgrade() -> None:
    op.create_table(
        "license_plans",
        sa.Column("plan_id", sa.Uuid(), nullable=False),
        sa.Column("name", sa.String(), nullable=False),
        sa.Column("seats", sa.Integer(), nullable=False),
        sa.Column("term_months", sa.Integer(), nullable=True),
        sa.Column("expiry_mode", sa.String(), nullable=False),
        sa.Column("post_expiry_grace_days", sa.Integer(), nullable=False),
        sa.Column("offline_grace_days", sa.Integer(), nullable=False),
        sa.Column("updates_until_term_end", sa.Boolean(), nullable=False),
        sa.Column("is_active", sa.Boolean(), nullable=False),
        sa.Column("created_at", sa.DateTime(), nullable=False),
        sa.PrimaryKeyConstraint("plan_id"),
    )
    op.create_index(op.f("ix_license_plans_name"), "license_plans", ["name"], unique=True)
    # batch mode lets SQLite (tests, dev) and Postgres share one migration.
    with op.batch_alter_table("licenses") as batch:
        batch.add_column(sa.Column("plan_id", sa.Uuid(), nullable=True))
        batch.create_foreign_key("fk_licenses_plan_id", "license_plans", ["plan_id"], ["plan_id"])
        batch.create_index(op.f("ix_licenses_plan_id"), ["plan_id"])
        batch.drop_column("grace_days")


def downgrade() -> None:
    with op.batch_alter_table("licenses") as batch:
        batch.add_column(sa.Column("grace_days", sa.Integer(), nullable=False, server_default="7"))
        batch.drop_index(op.f("ix_licenses_plan_id"))
        batch.drop_constraint("fk_licenses_plan_id", type_="foreignkey")
        batch.drop_column("plan_id")
    op.drop_index(op.f("ix_license_plans_name"), table_name="license_plans")
    op.drop_table("license_plans")
