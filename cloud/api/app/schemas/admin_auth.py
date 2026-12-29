from typing import Annotated, Literal

from pydantic import AfterValidator, BaseModel, EmailStr, Field

from app.core.security import validate_password_strength

StrongPassword = Annotated[str, AfterValidator(validate_password_strength)]
Role = Literal["owner", "support", "finance"]


class AdminLoginRequest(BaseModel):
    email: EmailStr
    password: str


class AdminBootstrapRequest(BaseModel):
    email: EmailStr
    password: StrongPassword
    name: str = ""


class PasswordChange(BaseModel):
    current: str
    new: StrongPassword


class AccountCreate(BaseModel):
    email: EmailStr
    name: str = Field(default="", max_length=120)
    role: Role
    password: StrongPassword


class AccountUpdate(BaseModel):
    name: str | None = Field(default=None, max_length=120)
    role: Role | None = None
    is_active: bool | None = None


class PasswordReset(BaseModel):
    password: StrongPassword
    remove_second_factor: bool = False


class MfaLoginRequest(BaseModel):
    mfa_token: str
    code: str


class MfaEnableRequest(BaseModel):
    code: str


class MfaDisableRequest(BaseModel):
    password: str
    code: str
