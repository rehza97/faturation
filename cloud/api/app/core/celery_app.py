"""Celery (Redis) for heavy/scheduled work: backup retention and integrity verification."""
from __future__ import annotations

from celery import Celery
from celery.schedules import crontab

from app.core.config import settings

celery_app = Celery(
    "facturation",
    broker=settings.CELERY_BROKER_URL or settings.REDIS_URL,
    backend=settings.CELERY_RESULT_BACKEND or settings.REDIS_URL,
    include=["app.workers.backups"],
)
celery_app.conf.update(
    task_serializer="json", accept_content=["json"], result_serializer="json", timezone="UTC", enable_utc=True,
    task_track_started=True, task_acks_late=True, worker_prefetch_multiplier=1,
    task_always_eager=settings.CELERY_TASK_ALWAYS_EAGER, task_eager_propagates=True,
    beat_schedule={
        "backup-retention-daily": {"task": "backups.retention", "schedule": crontab(minute=30, hour=2)},
        "backup-verify-weekly": {"task": "backups.verify", "schedule": crontab(minute=0, hour=4, day_of_week="sun")},
    },
)
