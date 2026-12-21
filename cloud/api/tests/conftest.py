import os

os.environ["DATABASE_URL"] = "sqlite+aiosqlite:///:memory:"
os.environ["SCHEDULER_ENABLED"] = "false"

import pytest
import pytest_asyncio
from httpx import ASGITransport, AsyncClient
from sqlalchemy.ext.asyncio import AsyncSession, async_sessionmaker, create_async_engine
from sqlalchemy.pool import StaticPool
from sqlmodel import SQLModel

import app.models  # noqa: F401
from app.core.database import get_session
from app.core.ratelimit import ALL_LIMITERS
from app.main import app


@pytest.fixture(autouse=True)
def _reset_limiters():
    for lim in ALL_LIMITERS:
        lim.reset()


@pytest_asyncio.fixture
async def session_factory():
    engine = create_async_engine("sqlite+aiosqlite://", poolclass=StaticPool, connect_args={"check_same_thread": False})
    async with engine.begin() as conn:
        await conn.run_sync(SQLModel.metadata.create_all)
    yield async_sessionmaker(engine, expire_on_commit=False, class_=AsyncSession)
    await engine.dispose()


@pytest_asyncio.fixture
async def client(session_factory):
    async def _session():
        async with session_factory() as s:
            yield s
    app.dependency_overrides[get_session] = _session
    async with AsyncClient(transport=ASGITransport(app=app, raise_app_exceptions=False), base_url="http://test") as c:
        yield c
    app.dependency_overrides.clear()


@pytest_asyncio.fixture
async def admin_headers(client, session_factory):
    from app.core.security import hash_password
    from app.models.admin import AdminAccount
    async with session_factory() as s:
        s.add(AdminAccount(email="owner@x.dz", password_hash=hash_password("Str0ngPass99")))
        await s.commit()
    r = await client.post("/api/v1/auth/admin/login", json={"email": "owner@x.dz", "password": "Str0ngPass99"})
    return {"Authorization": f"Bearer {r.json()['access_token']}"}


@pytest_asyncio.fixture
async def make_admin_headers(client, session_factory):
    """Returns an async factory: `await make_admin_headers("support")` -> auth headers for a new admin with that role."""
    async def _make(role: str) -> dict:
        from app.core.security import hash_password
        from app.models.admin import AdminAccount
        email = f"{role}@x.dz"
        async with session_factory() as s:
            s.add(AdminAccount(email=email, password_hash=hash_password("Str0ngPass99"), role=role))
            await s.commit()
        r = await client.post("/api/v1/auth/admin/login", json={"email": email, "password": "Str0ngPass99"})
        return {"Authorization": f"Bearer {r.json()['access_token']}"}
    return _make
