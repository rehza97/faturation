from app.models.audit import AuditLog


def audit(session, actor: str, action: str, target_type: str, target_id="", **detail) -> None:
    """Adds an audit row to the caller's transaction (no commit). Never put secrets in `detail`."""
    session.add(AuditLog(actor=actor, action=action, target_type=target_type, target_id=str(target_id), detail=detail))
