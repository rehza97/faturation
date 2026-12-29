import { useCallback, useEffect, useState, type ReactNode } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { authApi } from "@/services/api/auth";
import { TOKEN_KEY } from "@/lib/constants";
import { isMfa, type Admin, type LoginCredentials, type TokenResponse } from "@/types/user";
import { AuthContext } from "./AuthContext";

export function AuthProvider({ children }: { children: ReactNode }) {
  const queries = useQueryClient();
  const [user, setUser] = useState<Admin | null>(null);
  const [loading, setLoading] = useState(() => !!localStorage.getItem(TOKEN_KEY));

  useEffect(() => {
    if (!localStorage.getItem(TOKEN_KEY)) return;
    authApi.me().then(setUser).catch(() => localStorage.removeItem(TOKEN_KEY)).finally(() => setLoading(false));
  }, []);

  const enter = useCallback((r: TokenResponse) => {
    localStorage.setItem(TOKEN_KEY, r.access_token);
    setUser(r.admin);
  }, []);

  const login = useCallback(async (c: LoginCredentials) => {
    const r = await authApi.login(c);
    if (isMfa(r)) return r.mfa_token;
    enter(r);
    return null;
  }, [enter]);

  const completeMfa = useCallback(async (mfaToken: string, code: string) => enter(await authApi.loginMfa(mfaToken, code)), [enter]);

  const refreshUser = useCallback(async () => setUser(await authApi.me()), []);
  const logout = useCallback(() => {
    localStorage.removeItem(TOKEN_KEY);
    queries.clear(); // the next person on this PC must not see what this one had on the screen
    setUser(null);
  }, [queries]);

  return (
    <AuthContext.Provider value={{ user, loading, login, completeMfa, enter, refreshUser, logout, isAuthenticated: !!user }}>
      {children}
    </AuthContext.Provider>
  );
}
