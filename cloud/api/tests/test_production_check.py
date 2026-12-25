import base64

import pytest
from cryptography.fernet import Fernet

from app.core.config import Settings
from app.core.production_check import problems, require_safe

SAFE = {"ENVIRONMENT": "production", "SECRET_KEY": "s" * 40, "ADMIN_API_KEY": "a" * 40, "ADMIN_BOOTSTRAP_TOKEN": "b" * 40,
        "LICENSE_SIGNING_KEY": base64.b64encode(b"k" * 32).decode(), "ENCRYPTION_KEY": Fernet.generate_key().decode(),
        "DATABASE_URL": "postgresql+asyncpg://u:p@db/x"}


def _settings(**changes) -> Settings:
    return Settings(_env_file=None, **{**SAFE, **changes})


def test_a_complete_production_configuration_is_accepted():
    require_safe(_settings())


@pytest.mark.parametrize(("name", "value"), [
    ("SECRET_KEY", "dev-only-change-me-dev-only-change-me"), ("ADMIN_API_KEY", "dev-admin-key"), ("ADMIN_BOOTSTRAP_TOKEN", None),
    ("LICENSE_SIGNING_KEY", ""), ("LICENSE_SIGNING_KEY", "not base64"), ("ENCRYPTION_KEY", "short"), ("DATABASE_URL", "sqlite+aiosqlite:///x.db")])
def test_each_unsafe_value_stops_the_start_and_is_named_without_its_value(name, value):
    with pytest.raises(RuntimeError) as error:
        require_safe(_settings(**{name: value}))
    assert name in str(error.value)
    if value:
        assert value not in str(error.value)


def test_a_development_server_may_use_the_defaults():
    assert problems(Settings(_env_file=None, ENVIRONMENT="local")) == []
