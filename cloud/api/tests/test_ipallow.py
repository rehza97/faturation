from app.core.ipallow import ip_allowed


def test_allowlist():
    assert ip_allowed("1.2.3.4", "")
    assert ip_allowed("10.0.0.5", "10.0.0.0/24, 192.168.1.1")
    assert not ip_allowed("10.0.1.5", "10.0.0.0/24")
    assert ip_allowed("::ffff:10.0.0.7", "10.0.0.0/24")
    assert not ip_allowed("garbage", "10.0.0.0/24")
