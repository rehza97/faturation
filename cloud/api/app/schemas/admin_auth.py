from pydantic import BaseModel, EmailStr, field_validator

from app.core.security import validate_password_strength


class AdminLoginRequest(BaseModel):
    email: EmailStr
    password: str


class AdminBootstrapRequest(BaseModel):
    email: EmailStr
    password: str
    name: str = ""

    @field_validator("password")
    @classmethod
    def _strong(cls, v: str) -> str:
        return validate_password_strength(v)


class MfaLoginRequest(BaseModel):
    mfa_token: str
    code: str


class MfaEnableRequest(BaseModel):
    code: str


class MfaDisableRequest(BaseModel):
    password: str
    code: str
