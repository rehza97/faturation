"""The team of the admin panel: the owner adds people, gives them a role, blocks them and gives a new password."""
import uuid

from fastapi import APIRouter, Depends, HTTPException
from sqlmodel import select

from app.api.deps import SessionDep, require_roles
from app.core.audit import audit
from app.core.security import hash_password
from app.models.admin import AdminAccount
from app.schemas.admin_auth import AccountCreate, AccountUpdate, PasswordReset

router = APIRouter(prefix="/admin/accounts", tags=["admin"], dependencies=[Depends(require_roles())])


def _out(account: AdminAccount) -> dict:
    return account.model_dump(include={"id", "email", "name", "role", "is_active", "totp_enabled", "created_at"})


async def _get(session, account_id: uuid.UUID) -> AdminAccount:
    account = await session.get(AdminAccount, account_id)
    if account is None:
        raise HTTPException(404, {"code": "account_not_found"})
    return account


@router.get("")
async def list_accounts(session: SessionDep) -> dict:
    rows = (await session.execute(select(AdminAccount).order_by(AdminAccount.email))).scalars().all()
    return {"items": [_out(a) for a in rows]}


@router.post("", status_code=201)
async def create_account(body: AccountCreate, session: SessionDep, admin=Depends(require_roles())) -> dict:
    email = body.email.lower()
    if (await session.execute(select(AdminAccount).where(AdminAccount.email == email))).scalar_one_or_none():
        raise HTTPException(409, {"code": "email_taken"})
    account = AdminAccount(email=email, name=body.name, role=body.role, password_hash=hash_password(body.password))
    session.add(account)
    audit(session, admin.email, "account.create", "admin", email, role=body.role)
    await session.commit()
    return _out(account)


@router.patch("/{account_id}")
async def update_account(account_id: uuid.UUID, body: AccountUpdate, session: SessionDep, admin=Depends(require_roles())) -> dict:
    account = await _get(session, account_id)
    changes = body.model_dump(exclude_none=True)
    loses_owner = account.role == "owner" and account.is_active and (changes.get("role", "owner") != "owner" or changes.get("is_active") is False)
    if loses_owner:
        # Locks the owners in one fixed order, so two of them cannot remove each other at the same moment.
        owners = (await session.execute(select(AdminAccount.id).where(AdminAccount.role == "owner", AdminAccount.is_active == True)  # noqa: E712
                                        .order_by(AdminAccount.id).with_for_update())).scalars().all()
        if len(owners) <= 1:
            raise HTTPException(409, {"code": "last_owner"})
    for field, value in changes.items():
        setattr(account, field, value)
    if changes.keys() & {"role", "is_active"}:
        account.token_version += 1  # the sessions that are open end now
    session.add(account)
    audit(session, admin.email, "account.update", "admin", account.email, **changes)
    await session.commit()
    return _out(account)


@router.post("/{account_id}/password")
async def reset_password(account_id: uuid.UUID, body: PasswordReset, session: SessionDep, admin=Depends(require_roles())) -> dict:
    """For somebody who lost the password or the phone. Their own password is changed with /auth/admin/password."""
    account = await _get(session, account_id)
    if account.id == admin.id:
        raise HTTPException(409, {"code": "use_own_password_change"})
    account.password_hash = hash_password(body.password)
    account.token_version += 1
    if body.remove_second_factor:
        account.totp_enabled, account.totp_secret_enc, account.recovery_codes = False, None, []
    session.add(account)
    audit(session, admin.email, "account.password_reset", "admin", account.email, second_factor_removed=body.remove_second_factor)
    await session.commit()
    return _out(account)
