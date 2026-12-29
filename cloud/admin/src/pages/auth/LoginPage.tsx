import { useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Navigate, useNavigate } from "react-router-dom";
import { Field } from "@/components/shared/Field";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { errorText } from "@/lib/errorText";
import { authApi } from "@/services/api/auth";

/** Sign-in, its second step, and on a new server the creation of the first owner. */
export default function LoginPage() {
  const { login, completeMfa, enter, isAuthenticated } = useAuth();
  const nav = useNavigate();
  const status = useQuery({ queryKey: ["first-account"], queryFn: authApi.firstAccountStatus });
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [name, setName] = useState("");
  const [installCode, setInstallCode] = useState("");
  const [code, setCode] = useState("");
  const [mfaToken, setMfaToken] = useState<string | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const isFirst = status.data?.needs_bootstrap ?? false;

  if (isAuthenticated) return <Navigate to="/" replace />;

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError("");
    setBusy(true);
    try {
      if (isFirst) enter(await authApi.createFirstAccount({ email, password, name }, installCode.trim()));
      else if (mfaToken) await completeMfa(mfaToken, code);
      else {
        const token = await login({ email, password });
        if (token) { setMfaToken(token); return; }
      }
      nav("/");
    } catch (problem) { setError(errorText(problem)); } finally { setBusy(false); }
  }

  const title = isFirst ? "Créer le premier compte" : mfaToken ? "Double vérification" : "Entrer dans le panneau";
  return (
    <Card className="w-full max-w-sm border-0 shadow-none">
      <CardHeader><CardTitle><h1>{title}</h1></CardTitle></CardHeader>
      <CardContent>
        <form onSubmit={submit} className="space-y-4">
          {mfaToken ? (
            <Field label="Code" help="Les 6 chiffres de l'application du téléphone, ou un code de secours."><Input autoFocus autoComplete="one-time-code" value={code} onChange={(e) => setCode(e.target.value)} /></Field>
          ) : (
            <>
              {isFirst && <Field label="Votre nom"><Input value={name} onChange={(e) => setName(e.target.value)} /></Field>}
              <Field label="E-mail"><Input type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)} /></Field>
              <Field label="Mot de passe" help={isFirst ? "10 caractères ou plus, avec des lettres et des chiffres." : undefined}>
                <Input type="password" autoComplete={isFirst ? "new-password" : "current-password"} required value={password} onChange={(e) => setPassword(e.target.value)} />
              </Field>
              {isFirst && status.data?.token_required && <Field label="Code d'installation" help="ADMIN_BOOTSTRAP_TOKEN, dans le fichier deploy/api.env du serveur."><Input type="password" autoComplete="off" required value={installCode} onChange={(e) => setInstallCode(e.target.value)} /></Field>}
            </>
          )}
          {(error || status.isError) && <p role="alert" className="text-sm text-destructive">{error || errorText(status.error)}</p>}
          <Button type="submit" size="lg" className="w-full" disabled={busy}>{busy ? "Un instant..." : isFirst ? "Créer le compte" : mfaToken ? "Vérifier" : "Entrer"}</Button>
          {mfaToken && <Button type="button" variant="ghost" className="w-full" onClick={() => { setMfaToken(null); setCode(""); setError(""); }}>Retour</Button>}
        </form>
      </CardContent>
    </Card>
  );
}
