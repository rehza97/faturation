"""error_events.context: values involved in the failing action (ADR 0006, policy 4).

Revision ID: 0002
Revises: 0001
"""
import sqlalchemy as sa
from alembic import op

revision = "0002"
down_revision = "0001"
branch_labels = None
depends_on = None


def upgrade() -> None:
    # server_default keeps existing rows valid; new rows always send a value.
    op.add_column("error_events", sa.Column("context", sa.JSON(), nullable=False, server_default="{}"))


def downgrade() -> None:
    op.drop_column("error_events", "context")
