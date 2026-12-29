import { useCallback, useEffect, useState, type ReactNode } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { isAxiosError } from "axios";
import { Button } from "@/components/ui/button";
import { TOKEN_KEY } from "@/lib/constants";
import { errorText } from "@/lib/errorText";
import { authApi } from "@/services/api/auth";
import { isMfa, type Admin, type LoginCredentials, type TokenResponse } from "@/types/user";
import { AuthContext } from "./AuthContext";

export function AuthProvider({ children }: { children: ReactNode }) {
  const queries = useQueryClient();
  const [user, setUser] = useState<Admin | null>(null);
  const [loading, setLoading] = useState(() => !!localStorage.getItem(TOKEN_KEY));

  const [problem, setProblem] = useState("");

  useEffect(() => {
    if (!localStorage.getItem(TOKEN_KEY)) return;
    authApi.me().then(setUser).catch((error: unknown) => {
      // Only a refusal ends the session. A server that is away for a moment does not.
      if (isAxiosError(error) && [401, 403].includes(error.response?.status ?? 0)) localStorage.removeItem(TOKEN_KEY);
      else setProblem(errorText(error));
    }).finally(() => setLoading(false));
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

  if (problem) return <div role="alert" className="flex min-h-screen flex-col items-center justify-center gap-4 p-6 text-center">{problem}<Button onClick={() => location.reload()}>Réessayer</Button></div>;
  return (
    <AuthContext.Provider value={{ user, loading, login, completeMfa, enter, refreshUser, logout, isAuthenticated: !!user }}>
      {children}
    </AuthContext.Provider>
  );
}
