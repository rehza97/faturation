from datetime import datetime, timedelta, timezone

from app.core.updates import Policy, ReleaseInfo, choose_release, rollout_bucket

NOW = datetime.now(timezone.utc)


def rel(v, **kw):
    base = dict(version=v, status="published", is_security=False, rollout_percent=100, released_at=NOW - timedelta(days=1))
    return ReleaseInfo(**{**base, **kw})


def test_picks_newest_allowed():
    assert choose_release([rel("1.1.0"), rel("1.2.0")], Policy(None), "1.0.0", "i").version == "1.2.0"


def test_blocked_never_shipped_even_security():
    assert choose_release([rel("1.1.0", status="blocked", is_security=True)], Policy(None), "1.0.0", "i") is None


def test_expired_licence_gets_security_only():
    expired = Policy(entitled_until=NOW - timedelta(days=30))
    assert choose_release([rel("1.1.0")], expired, "1.0.0", "i") is None
    assert choose_release([rel("1.1.0", is_security=True)], expired, "1.0.0", "i").version == "1.1.0"


def test_rpc_version_must_match_host():  # E128
    assert choose_release([rel("2.0.0", rpc_version=2)], Policy(None, host_rpc_version=1), "1.0.0", "i") is None


def test_rollout_is_stable_and_proportional():
    assert rollout_bucket("a", "1.0.0") == rollout_bucket("a", "1.0.0")
    hits = sum(rollout_bucket(f"i{n}", "1.1.0") < 30 for n in range(2000))
    assert 450 < hits < 750
