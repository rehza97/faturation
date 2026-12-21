from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_file=".env", extra="ignore")

    PROJECT_NAME: str = "Facturation Cloud"
    ENVIRONMENT: str = "local"
    API_V1_PREFIX: str = "/api/v1"

    SECRET_KEY: str = "dev-only-change-me-dev-only-change-me"
    ALGORITHM: str = "HS256"
    ACCESS_TOKEN_EXPIRE_MINUTES: int = 60

    DATABASE_URL: str = "sqlite+aiosqlite:///./dev.db"
    CORS_ORIGINS: list[str] = ["http://localhost:5173", "http://localhost:8080"]

    # Ops credential for curl/automation (X-Admin-Key). Never ship to a browser bundle.
    ADMIN_API_KEY: str = "dev-admin-key"
    ADMIN_DEFAULT_EMAIL: str | None = None
    ADMIN_DEFAULT_PASSWORD: str | None = None

    # Ed25519 seed (base64, 32 bytes) signing the offline licence entitlement. Empty = derived from SECRET_KEY (dev/tests).
    LICENSE_SIGNING_KEY: str = ""
    # Fernet key sealing TOTP secrets. Empty = derived from SECRET_KEY.
    ENCRYPTION_KEY: str = ""
    REQUIRE_ADMIN_2FA: bool = False
    ADMIN_ALLOWED_IPS: str = ""
    GRACE_DAYS: int = 7

    # Encrypted backups land here (separate volume, restricted permissions, never delete from the uploader).
    BACKUP_DIR: str = "./backups"
    DUMPS_DIR: str = "./dumps"  # metadata DB dumps written by the compose sidecar
    BACKUP_RETENTION_DAILY: int = 30
    BACKUP_RETENTION_MONTHLY: int = 12
    SCHEDULER_ENABLED: bool = True

    ADMIN_BOOTSTRAP_TOKEN: str | None = None
    RATE_LIMIT_ENABLED: bool = True

    # Celery / Redis (heavy or scheduled work: backup retention, integrity verification)
    REDIS_URL: str = "redis://localhost:6379/0"
    CELERY_BROKER_URL: str = ""
    CELERY_RESULT_BACKEND: str = ""
    CELERY_TASK_ALWAYS_EAGER: bool = False

    # Admin alerts. Any subset of channels; none = alerts are only logged.
    ALERT_EMAILS: str = ""
    MAIL_SERVICE_URL: str | None = None
    MAIL_SERVICE_API_KEY: str | None = None
    TELEGRAM_BOT_TOKEN: str = ""
    TELEGRAM_CHAT_ID: str = ""
    ALERT_WEBHOOK_URL: str = ""
    ALERT_WEBHOOK_SECRET: str = ""

    # Retention of diagnostic data
    RETENTION_ERROR_DAYS: int = 90
    RETENTION_AUDIT_DAYS: int = 365
    BACKUP_MAX_AGE_HOURS: int = 36

    # Releases (signed installers) and auto-halt of a release whose error rate explodes
    RELEASES_DIR: str = "./releases"
    MAX_RELEASE_FILE_MB: int = 600
    AUTO_HALT_ENABLED: bool = True
    AUTO_HALT_THRESHOLD: float = 3.0
    AUTO_HALT_MIN_DEVICES: int = 3
    AUTO_HALT_WINDOW_HOURS: int = 72


settings = Settings()



