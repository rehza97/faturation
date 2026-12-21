import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { useAuth } from "@/features/auth/hooks/useAuth";

export default function LoginPage() {
  const { login, completeMfa } = useAuth();
  const nav = useNavigate();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [code, setCode] = useState("");
  const [mfaToken, setMfaToken] = useState<string | null>(null);
  const [error, setError] = useState("");

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setError("");
    try {
      if (mfaToken) { await completeMfa(mfaToken, code); nav("/"); return; }
      const token = await login({ email, password });
      if (token) setMfaToken(token); else nav("/");
    } catch { setError(mfaToken ? "Invalid code" : "Invalid credentials"); }
  }

  return (
    <Card className="w-full max-w-sm">
      <CardHeader><CardTitle>Facturation Admin</CardTitle></CardHeader>
      <CardContent>
        <form onSubmit={submit} className="space-y-3">
          {mfaToken ? (
            <>
              <p className="text-sm text-muted-foreground">Enter the 6-digit code from your authenticator app, or a recovery code.</p>
              <Input autoFocus placeholder="123456 or XXXXX-XXXXX" value={code} onChange={(e) => setCode(e.target.value)} />
            </>
          ) : (
            <>
              <Input type="email" placeholder="Email" value={email} onChange={(e) => setEmail(e.target.value)} />
              <Input type="password" placeholder="Password" value={password} onChange={(e) => setPassword(e.target.value)} />
            </>
          )}
          {error && <p className="text-sm text-destructive">{error}</p>}
          <Button type="submit" className="w-full">{mfaToken ? "Verify" : "Sign in"}</Button>
        </form>
      </CardContent>
    </Card>
  );
}
