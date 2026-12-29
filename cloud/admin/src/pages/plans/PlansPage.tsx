import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Field, Select } from "@/components/shared/Field";
import { FormDialog } from "@/components/shared/FormDialog";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { formatDinars, toCentimes, toTyped } from "@/lib/money";
import { EXPIRY_MODES, plansApi, termName, type ExpiryMode, type Plan, type PlanFields } from "@/services/api/plans";
import { isOwner } from "@/types/user";

const NEW: PlanFields = { name: "", seats: 1, term_months: 12, expiry_mode: "block_selling", post_expiry_grace_days: 7, offline_grace_days: 14, updates_until_term_end: true, price_centimes: null };

function PlanDialog({ plan, onClose }: { plan: Plan | null; onClose: () => void }) {
  const qc = useQueryClient();
  const [form, setForm] = useState<PlanFields>(plan ?? NEW);
  const [price, setPrice] = useState(toTyped(plan?.price_centimes));
  const price_centimes = price.trim() ? toCentimes(price) : 0;
  const set = (change: Partial<PlanFields>) => setForm({ ...form, ...change });
  const save = useMutation({
    mutationFn: () => {
      const { name, seats, term_months, expiry_mode, post_expiry_grace_days, offline_grace_days, updates_until_term_end } = form;
      const terms = { seats, term_months, expiry_mode, post_expiry_grace_days, offline_grace_days, updates_until_term_end, price_centimes };
      return plan ? plansApi.update(plan.plan_id, terms) : plansApi.create({ name, ...terms });
    },
    onSuccess: () => { toast.success("Formule enregistrée."); void qc.invalidateQueries({ queryKey: ["plans"] }); onClose(); },
  });
  return (
    <FormDialog title={plan ? `Modifier ${plan.name}` : "Nouvelle formule"} description={plan ? "Compte pour les prochaines ventes. Les licences déjà vendues gardent leurs conditions." : undefined} submit="Enregistrer" busy={save.isPending} disabled={form.name.trim().length < 2 || price_centimes === null} onSubmit={() => save.mutate()} onClose={onClose}>
      {!plan && <Field label="Nom"><Input autoFocus maxLength={60} placeholder="1 PC - 12 mois" value={form.name} onChange={(e) => set({ name: e.target.value })} /></Field>}
      <Field label="Prix (DA)" help={price_centimes === null ? "Ce n'est pas un montant." : "Proposé à la vente et au renouvellement ; le vendeur peut le changer."}><Input inputMode="decimal" aria-invalid={price_centimes === null} value={price} onChange={(e) => setPrice(e.target.value)} /></Field>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Nombre de PC"><Input type="number" min={1} max={1000} required value={form.seats} onChange={(e) => set({ seats: e.target.valueAsNumber })} /></Field>
        <Field label="Durée en mois" help="Vide : sans fin."><Input type="number" min={1} max={120} value={form.term_months ?? ""} onChange={(e) => set({ term_months: e.target.value ? Number(e.target.value) : null })} /></Field>
      </div>
      <Field label="Quand la licence est finie" help={EXPIRY_MODES[form.expiry_mode].help}>
        <Select value={form.expiry_mode} onChange={(e) => set({ expiry_mode: e.target.value as ExpiryMode })}>{(Object.keys(EXPIRY_MODES) as ExpiryMode[]).map((m) => <option key={m} value={m}>{EXPIRY_MODES[m].name}</option>)}</Select>
      </Field>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Jours de plus après la fin"><Input type="number" min={0} max={365} required value={form.post_expiry_grace_days} onChange={(e) => set({ post_expiry_grace_days: e.target.valueAsNumber })} /></Field>
        <Field label="Jours permis sans internet"><Input type="number" min={0} max={365} required value={form.offline_grace_days} onChange={(e) => set({ offline_grace_days: e.target.valueAsNumber })} /></Field>
      </div>
      <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={form.updates_until_term_end} onChange={(e) => set({ updates_until_term_end: e.target.checked })} />Nouvelles versions seulement pendant la licence</label>
    </FormDialog>
  );
}

/** What is sold: how many PCs, how long, and what happens at the end. */
export default function PlansPage() {
  const { user } = useAuth();
  const qc = useQueryClient();
  const [edited, setEdited] = useState<Plan | "new" | null>(null);
  const query = useQuery({ queryKey: ["plans"], queryFn: plansApi.list });
  const toggle = useMutation({ mutationFn: (p: Plan) => plansApi.update(p.plan_id, { is_active: !p.is_active }), onSuccess: (p) => { toast.success(p.is_active ? "De nouveau en vente." : "Retirée de la vente."); void qc.invalidateQueries({ queryKey: ["plans"] }); } });
  return (
    <div className="space-y-4">
      <PageHeader title="Formules" description="Ce que vous vendez : combien de PC, pour combien de temps, et ce qui se passe à la fin." actions={isOwner(user?.role) && <Button onClick={() => setEdited("new")}>Nouvelle formule</Button>} />
      <RecordTable query={query} rows={query.data} rowKey={(p) => p.plan_id} empty="Aucune formule. Créez-en une pour pouvoir vendre une licence." columns={[
        { title: "Formule", cell: (p) => <span className="font-medium">{p.name}</span> },
        { title: "PC", cell: (p) => p.seats },
        { title: "Prix", cell: (p) => (p.price_centimes ? formatDinars(p.price_centimes) : "-") },
        { title: "Durée", cell: (p) => termName(p.term_months) },
        { title: "À la fin", cell: (p) => `${EXPIRY_MODES[p.expiry_mode].name}, après ${p.post_expiry_grace_days} j` },
        { title: "Sans internet", cell: (p) => `${p.offline_grace_days} j` },
        { title: "État", cell: (p) => (p.is_active ? <Badge variant="success">En vente</Badge> : <Badge variant="secondary">Retirée</Badge>) },
        { title: "", className: "space-x-1 text-right", cell: (p) => isOwner(user?.role) && (
          <>
            <Button size="sm" variant="outline" onClick={() => setEdited(p)}>Modifier</Button>
            <Button size="sm" variant="outline" disabled={toggle.isPending} onClick={() => toggle.mutate(p)}>{p.is_active ? "Retirer de la vente" : "Remettre en vente"}</Button>
          </>
        ) },
      ]} />
      {edited && <PlanDialog plan={edited === "new" ? null : edited} onClose={() => setEdited(null)} />}
    </div>
  );
}
