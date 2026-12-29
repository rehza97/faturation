import { apiClient } from "./client";
import type { Admin, LoginCredentials, LoginResult, TokenResponse } from "@/types/user";

const post = async <T>(path: string, body?: unknown, headers?: Record<string, string>) => (await apiClient.post<T>(`/auth/admin${path}`, body, { headers })).data;

export const authApi = {
  firstAccountStatus: async () => (await apiClient.get<{ needs_bootstrap: boolean; token_required: boolean }>("/auth/admin/bootstrap-status")).data,
  createFirstAccount: (body: { email: string; password: string; name: string }, installCode: string) =>
    post<TokenResponse>("/bootstrap", body, installCode ? { "X-Bootstrap-Token": installCode } : {}),
  login: (c: LoginCredentials) => post<LoginResult>("/login", c),
  loginMfa: (mfa_token: string, code: string) => post<TokenResponse>("/login/mfa", { mfa_token, code }),
  me: async () => (await apiClient.get<Admin>("/auth/admin/me", { timeout: 15_000 })).data,
  changePassword: (current: string, next: string) => post<TokenResponse>("/password", { current, new: next }),
  mfaSetup: () => post<{ secret: string; otpauth_uri: string }>("/mfa/setup"),
  mfaEnable: (code: string) => post<{ recovery_codes: string[] }>("/mfa/enable", { code }),
  mfaDisable: (password: string, code: string) => post("/mfa/disable", { password, code }),
};
