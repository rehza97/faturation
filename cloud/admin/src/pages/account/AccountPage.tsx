import { useState, type FormEvent, type ReactNode } from "react";
import { useMutation } from "@tanstack/react-query";
import { toast } from "sonner";
import { Field } from "@/components/shared/Field";
import { FormDialog } from "@/components/shared/FormDialog";
import { PageHeader } from "@/components/shared/PageHeader";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { authApi } from "@/services/api/auth";

function Block({ title, children }: { title: string; children: ReactNode }) {
  return <section className="space-y-4 rounded-lg border bg-card p-5"><h2 className="font-semibold">{title}</h2>{children}</section>;
}

function PasswordBlock() {
  const { enter } = useAuth();
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [again, setAgain] = useState("");
  const change = useMutation({ mutationFn: () => authApi.changePassword(current, next), onSuccess: (r) => { enter(r); setCurrent(""); setNext(""); setAgain(""); toast.success("Mot de passe changé. Vos autres connexions sont fermées."); } });
  const differs = again !== "" && again !== next;
  const submit = (e: FormEvent) => { e.preventDefault(); if (!differs) change.mutate(); };
  return (
    <Block title="Mot de passe">
      <form onSubmit={submit} className="space-y-4">
        <Field label="Mot de passe actuel"><Input type="password" autoComplete="current-password" required value={current} onChange={(e) => setCurrent(e.target.value)} /></Field>
        <Field label="Nouveau mot de passe" help="10 caractères ou plus, avec des lettres et des chiffres."><Input type="password" autoComplete="new-password" minLength={10} required value={next} onChange={(e) => setNext(e.target.value)} /></Field>
        <Field label="Encore une fois"><Input type="password" autoComplete="new-password" required aria-invalid={differs} value={again} onChange={(e) => setAgain(e.target.value)} /></Field>
        {differs && <p role="alert" className="text-sm text-destructive">Les deux mots de passe sont différents.</p>}
        <Button type="submit" disabled={change.isPending || differs}>Changer le mot de passe</Button>
      </form>
    </Block>
  );
}

function SecondFactorBlock() {
  const { user, refreshUser } = useAuth();
  const [code, setCode] = useState("");
  const [password, setPassword] = useState("");
  const [isRemoving, setIsRemoving] = useState(false);
  const setup = useMutation({ mutationFn: authApi.mfaSetup });
  const enable = useMutation({ mutationFn: () => authApi.mfaEnable(code.trim()), onSuccess: () => setCode("") });
  const disable = useMutation({ mutationFn: () => authApi.mfaDisable(password, code), onSuccess: async () => { setIsRemoving(false); setCode(""); setPassword(""); setup.reset(); await refreshUser(); toast.success("Double vérification enlevée."); } });

  if (enable.data)
    return (
      <Block title="Vos codes de secours">
        <p className="text-sm">Notez-les sur un papier. Chacun marche une seule fois, si vous perdez le téléphone. Ils ne seront plus affichés.</p>
        <pre className="grid grid-cols-2 gap-1 rounded bg-muted p-3 text-sm">{enable.data.recovery_codes.map((c) => <span key={c}>{c}</span>)}</pre>
        <Button onClick={async () => { await refreshUser(); enable.reset(); setup.reset(); }}>C'est noté</Button>
      </Block>
    );
  if (user?.totp_enabled)
    return (
      <Block title="Double vérification">
        <p className="text-sm">Active : un code du téléphone est demandé à chaque connexion.</p>
        <Button variant="outline" onClick={() => setIsRemoving(true)}>Enlever</Button>
        {isRemoving && (
          <FormDialog danger title="Enlever la double vérification ?" submit="Enlever" busy={disable.isPending} onSubmit={() => disable.mutate()} onClose={() => setIsRemoving(false)}>
            <Field label="Mot de passe"><Input autoFocus type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} /></Field>
            <Field label="Code du téléphone ou code de secours"><Input required value={code} onChange={(e) => setCode(e.target.value)} /></Field>
          </FormDialog>
        )}
      </Block>
    );
  return (
    <Block title="Double vérification">
      <p className="text-sm">{user?.must_enroll_2fa ? "Obligatoire sur ce serveur : activez-la pour ouvrir le reste du panneau." : "Même avec votre mot de passe, personne n'entre sans votre téléphone. Conseillé pour le propriétaire."}</p>
      {!setup.data ? <Button disabled={setup.isPending} onClick={() => setup.mutate()}>Activer</Button> : (
        <form className="space-y-4" onSubmit={(e) => { e.preventDefault(); enable.mutate(); }}>
          <p className="text-sm">Dans l'application de codes de votre téléphone, ajoutez un compte avec cette clé (ou <a className="underline" href={setup.data.otpauth_uri}>ouvrez-la directement</a> si vous êtes sur le téléphone) :</p>
          <code className="block rounded bg-muted p-2 text-sm break-all select-all">{setup.data.secret.match(/.{1,4}/g)?.join(" ")}</code>
          <Field label="Code à 6 chiffres"><Input inputMode="numeric" autoComplete="one-time-code" required className="max-w-40" value={code} onChange={(e) => setCode(e.target.value)} /></Field>
          <Button type="submit" disabled={enable.isPending}>Vérifier et activer</Button>
        </form>
      )}
    </Block>
  );
}

/** One's own password and second factor. */
export default function AccountPage() {
  const { user } = useAuth();
  return (
    <div className="space-y-5">
      <PageHeader title="Mon compte" description={user?.email} />
      <div className="grid max-w-5xl items-start gap-5 lg:grid-cols-2">
        <SecondFactorBlock />
        {!user?.must_enroll_2fa && <PasswordBlock />}
      </div>
    </div>
  );
}
