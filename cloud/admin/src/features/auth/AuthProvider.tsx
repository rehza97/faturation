import { useCallback, useEffect, useState, type ReactNode } from "react";
import { authApi } from "@/services/api/auth";
import { TOKEN_KEY } from "@/lib/constants";
import { isMfa, type Admin, type LoginCredentials } from "@/types/user";
import { AuthContext } from "./AuthContext";

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<Admin | null>(null);
  const [loading, setLoading] = useState(() => !!localStorage.getItem(TOKEN_KEY));

  useEffect(() => {
    if (!localStorage.getItem(TOKEN_KEY)) return;
    authApi.me().then(setUser).catch(() => localStorage.removeItem(TOKEN_KEY)).finally(() => setLoading(false));
  }, []);

  const login = useCallback(async (c: LoginCredentials) => {
    const r = await authApi.login(c);
    if (isMfa(r)) return r.mfa_token;
    localStorage.setItem(TOKEN_KEY, r.access_token);
    setUser(r.admin);
    return null;
  }, []);

  const completeMfa = useCallback(async (mfaToken: string, code: string) => {
    const r = await authApi.loginMfa(mfaToken, code);
    localStorage.setItem(TOKEN_KEY, r.access_token);
    setUser(r.admin);
  }, []);

  const refreshUser = useCallback(async () => setUser(await authApi.me()), []);
  const logout = useCallback(() => { localStorage.removeItem(TOKEN_KEY); setUser(null); }, []);

  return (
    <AuthContext.Provider value={{ user, loading, login, completeMfa, refreshUser, logout, isAuthenticated: !!user }}>
      {children}
    </AuthContext.Provider>
  );
}
