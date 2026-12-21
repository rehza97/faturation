"""Each licence stores the terms it was sold with (ADR 0009 #5); existing licences are filled from their plan.

Revision ID: 0004
Revises: 0003
"""
import sqlalchemy as sa
from alembic import op

revision = "0004"
down_revision = "0003"
branch_labels = None
depends_on = None


def upgrade() -> None:
    # batch mode lets SQLite (tests, dev) and Postgres share one migration.
    with op.batch_alter_table("licenses") as batch:
        batch.add_column(sa.Column("plan_name", sa.String(), nullable=False, server_default=""))
        batch.add_column(sa.Column("term_months", sa.Integer(), nullable=True))
        batch.add_column(sa.Column("expiry_mode", sa.String(), nullable=False, server_default="read_only"))
        batch.add_column(sa.Column("post_expiry_grace_days", sa.Integer(), nullable=False, server_default="7"))
        batch.add_column(sa.Column("offline_grace_days", sa.Integer(), nullable=False, server_default="14"))
        batch.add_column(sa.Column("updates_until_term_end", sa.Boolean(), nullable=False, server_default=sa.true()))
    # Snapshot today's plan values into the licences that already exist, so nothing changes for them.
    for column in ("term_months", "expiry_mode", "post_expiry_grace_days", "offline_grace_days", "updates_until_term_end"):
        op.execute(f"UPDATE licenses SET {column} = (SELECT p.{column} FROM license_plans p WHERE p.plan_id = licenses.plan_id) "
                   "WHERE plan_id IS NOT NULL")
    op.execute("UPDATE licenses SET plan_name = (SELECT p.name FROM license_plans p WHERE p.plan_id = licenses.plan_id) "
               "WHERE plan_id IS NOT NULL")


def downgrade() -> None:
    with op.batch_alter_table("licenses") as batch:
        for column in ("updates_until_term_end", "offline_grace_days", "post_expiry_grace_days", "expiry_mode", "term_months", "plan_name"):
            batch.drop_column(column)
