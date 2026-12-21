export interface Admin { id: string; email: string; name: string; role: string; totp_enabled?: boolean }
export interface LoginCredentials { email: string; password: string }
export interface TokenResponse { access_token: string; token_type: string; admin: Admin; mfa_enrollment_required?: boolean }
export interface MfaChallenge { mfa_required: true; mfa_token: string }
export type LoginResult = TokenResponse | MfaChallenge
export const isMfa = (r: LoginResult): r is MfaChallenge => "mfa_required" in r
