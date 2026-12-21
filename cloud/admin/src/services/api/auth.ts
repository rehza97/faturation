import { apiClient } from "./client";
import type { Admin, LoginCredentials, LoginResult, TokenResponse } from "@/types/user";

export const authApi = {
  async login(c: LoginCredentials): Promise<LoginResult> {
    return (await apiClient.post<LoginResult>("/auth/admin/login", c)).data;
  },
  async loginMfa(mfa_token: string, code: string): Promise<TokenResponse> {
    return (await apiClient.post<TokenResponse>("/auth/admin/login/mfa", { mfa_token, code })).data;
  },
  async me(): Promise<Admin> {
    return (await apiClient.get<Admin>("/auth/admin/me")).data;
  },
  mfaSetup: async () => (await apiClient.post<{ secret: string; otpauth_uri: string }>("/auth/admin/mfa/setup")).data,
  mfaEnable: async (code: string) => (await apiClient.post<{ recovery_codes: string[] }>("/auth/admin/mfa/enable", { code })).data,
  mfaDisable: async (password: string, code: string) => (await apiClient.post("/auth/admin/mfa/disable", { password, code })).data,
};
