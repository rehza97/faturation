import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Field, Select } from "@/components/shared/Field";
import { FormDialog } from "@/components/shared/FormDialog";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { RowActions } from "@/components/shared/RowActions";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { accountsApi, type Account } from "@/services/api/accounts";
import { ROLE_HELP, ROLE_NAMES, type Role } from "@/types/user";

const PASSWORD_HELP = "10 caractères ou plus, avec des lettres et des chiffres. Donnez-le à la personne ; elle le change dans Mon compte.";

function AccountDialog({ account, onClose }: { account: Account | null; onClose: () => void }) {
  const qc = useQueryClient();
  const [email, setEmail] = useState("");
  const [name, setName] = useState(account?.name ?? "");
  const [role, setRole] = useState<Role>(account?.role ?? "support");
  const [password, setPassword] = useState("");
  const save = useMutation({ mutationFn: () => (account ? accountsApi.update(account.id, { name, role }) : accountsApi.create({ email, name, role, password })), onSuccess: () => { toast.success("Compte enregistré."); void qc.invalidateQueries({ queryKey: ["accounts"] }); onClose(); } });
  return (
    <FormDialog title={account ? `Modifier ${account.email}` : "Ajouter une personne"} submit="Enregistrer" busy={save.isPending} onSubmit={() => save.mutate()} onClose={onClose}>
      <Field label="Nom"><Input autoFocus maxLength={120} value={name} onChange={(e) => setName(e.target.value)} /></Field>
      {!account && <Field label="E-mail"><Input type="email" required value={email} onChange={(e) => setEmail(e.target.value)} /></Field>}
      <Field label="Rôle" help={ROLE_HELP[role]}><Select value={role} onChange={(e) => setRole(e.target.value as Role)}>{(Object.keys(ROLE_NAMES) as Role[]).map((r) => <option key={r} value={r}>{ROLE_NAMES[r]}</option>)}</Select></Field>
      {!account && <Field label="Premier mot de passe" help={PASSWORD_HELP}><Input type="password" autoComplete="new-password" minLength={10} required value={password} onChange={(e) => setPassword(e.target.value)} /></Field>}
    </FormDialog>
  );
}

function PasswordDialog({ account, onClose }: { account: Account; onClose: () => void }) {
  const qc = useQueryClient();
  const [password, setPassword] = useState("");
  const [removesPhone, setRemovesPhone] = useState(false);
  const save = useMutation({ mutationFn: () => accountsApi.resetPassword(account.id, password, removesPhone), onSuccess: () => { toast.success("Nouveau mot de passe enregistré."); void qc.invalidateQueries({ queryKey: ["accounts"] }); onClose(); } });
  return (
    <FormDialog title={`Nouveau mot de passe pour ${account.email}`} description="Ses connexions ouvertes se ferment." submit="Enregistrer" busy={save.isPending} onSubmit={() => save.mutate()} onClose={onClose}>
      <Field label="Nouveau mot de passe" help={PASSWORD_HELP}><Input autoFocus type="password" autoComplete="new-password" minLength={10} required value={password} onChange={(e) => setPassword(e.target.value)} /></Field>
      {account.totp_enabled && <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={removesPhone} onChange={(e) => setRemovesPhone(e.target.checked)} />Téléphone perdu : enlever aussi la double vérification</label>}
    </FormDialog>
  );
}

/** Who may use this panel, and for what. */
export default function TeamPage() {
  const { user } = useAuth();
  const qc = useQueryClient();
  const [edited, setEdited] = useState<Account | "new" | null>(null);
  const [locked, setLocked] = useState<Account | null>(null);
  const [blocked, setBlocked] = useState<Account | null>(null);
  const query = useQuery({ queryKey: ["accounts"], queryFn: accountsApi.list });
  const toggle = useMutation({ mutationFn: (a: Account) => accountsApi.update(a.id, { is_active: !a.is_active }), onSuccess: (a) => { toast.success(a.is_active ? "Compte débloqué." : "Compte bloqué."); void qc.invalidateQueries({ queryKey: ["accounts"] }); }, onSettled: () => setBlocked(null) });
  return (
    <div className="space-y-5">
      <PageHeader title="Équipe" description="Les personnes qui utilisent ce panneau." actions={<Button onClick={() => setEdited("new")}>Ajouter une personne</Button>} />
      <RecordTable query={query} rows={query.data} rowKey={(a) => a.id} empty="Personne." columns={[
        { title: "Personne", cell: (a) => <><div className="font-semibold">{a.name || a.email}</div>{a.name && <div className="text-xs text-muted-foreground">{a.email}</div>}</> },
        { title: "Rôle", cell: (a) => <span title={ROLE_HELP[a.role]}>{ROLE_NAMES[a.role]}</span> },
        { title: "Double vérification", cell: (a) => (a.totp_enabled ? "Oui" : "Non") },
        { title: "État", cell: (a) => (a.is_active ? <Badge variant="success">Actif</Badge> : <Badge variant="destructive">Bloqué</Badge>) },
        { title: "", className: "text-right", cell: (a) => (a.id === user?.id ? <span className="text-muted-foreground">Vous</span> : (
          <RowActions of={a.name || a.email} main={a.is_active ? { label: "Modifier", onClick: () => setEdited(a) } : { label: "Débloquer", disabled: toggle.isPending, onClick: () => toggle.mutate(a) }}
            more={[!a.is_active && { label: "Modifier", onClick: () => setEdited(a) }, { label: "Nouveau mot de passe", onClick: () => setLocked(a) }, a.is_active && { label: "Bloquer", danger: true, onClick: () => setBlocked(a) }]} />
        )) },
      ]} />
      {edited && <AccountDialog account={edited === "new" ? null : edited} onClose={() => setEdited(null)} />}
      {locked && <PasswordDialog account={locked} onClose={() => setLocked(null)} />}
      {blocked && <FormDialog danger title={`Bloquer ${blocked.name || blocked.email} ?`} description="Cette personne est déconnectée tout de suite et ne peut plus entrer. Vous pouvez la débloquer plus tard." submit="Bloquer" busy={toggle.isPending} onSubmit={() => toggle.mutate(blocked)} onClose={() => setBlocked(null)} />}
    </div>
  );
}
