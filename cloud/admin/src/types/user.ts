export type Role = "owner" | "support" | "finance";
export interface Admin { id: string; email: string; name: string; role: Role; totp_enabled: boolean; must_enroll_2fa: boolean }
export interface LoginCredentials { email: string; password: string }
export interface TokenResponse { access_token: string; token_type: string; admin: Admin }
export interface MfaChallenge { mfa_required: true; mfa_token: string }
export type LoginResult = TokenResponse | MfaChallenge
export const isMfa = (r: LoginResult): r is MfaChallenge => "mfa_required" in r

export const ROLE_NAMES: Record<Role, string> = { owner: "Propriétaire", support: "Support", finance: "Ventes" };
export const ROLE_HELP: Record<Role, string> = {
  owner: "Tout, y compris les formules, les versions et l'équipe.",
  support: "Voit les clients et les licences, libère les PC, traite les erreurs.",
  finance: "Ajoute les clients, vend et renouvelle les licences.",
};

/** What a role may do; the server checks the same rules again. */
export const canSell = (role?: Role) => role === "owner" || role === "finance";
export const canSupport = (role?: Role) => role === "owner" || role === "support";
export const isOwner = (role?: Role) => role === "owner";
