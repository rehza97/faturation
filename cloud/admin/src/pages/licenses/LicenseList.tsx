import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { toast } from "sonner";
import { FormDialog } from "@/components/shared/FormDialog";
import { RecordTable } from "@/components/shared/RecordTable";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { usePages } from "@/hooks/usePages";
import { daysUntil, formatDate } from "@/lib/format";
import { formatDinars } from "@/lib/money";
import { PaymentDialog } from "@/pages/payments/PaymentDialog";
import { licensesApi, owed, type License } from "@/services/api/licenses";
import { plansApi } from "@/services/api/plans";
import { canSell, isOwner } from "@/types/user";
import { KeyDialog, type ShownKey } from "./KeyDialog";
import { EditLicenseDialog, RenewDialog } from "./LicenseDialogs";

type Step = "pay" | "renew" | "edit" | "key" | "suspend" | "terms";
const TERMS = ["seat_limit:seats", "term_months:term_months", "expiry_mode:expiry_mode", "post_expiry_grace_days:post_expiry_grace_days", "offline_grace_days:offline_grace_days"].map((t) => t.split(":"));

function State({ license }: { license: License }) {
  if (license.status !== "active") return <Badge variant="destructive">{license.status === "suspended" ? "Suspendue" : "Annulée"}</Badge>;
  return license.expires_at && daysUntil(license.expires_at) <= 0 ? <Badge variant="warning">Terminée</Badge> : <Badge variant="success">Active</Badge>;
}

function Money({ license }: { license: License }) {
  const left = owed(license);
  if (left > 0) return <span className="font-medium whitespace-nowrap text-destructive">Reste {formatDinars(left)}</span>;
  return <span className="whitespace-nowrap">{license.billed_centimes ? `Payée (${formatDinars(license.billed_centimes)})` : "-"}</span>;
}

/** The licences of one customer, or of everybody, with everything that can be done to them. */
export function LicenseList({ customerId, typed = "", state = "" }: { customerId?: string; typed?: string; state?: string }) {
  const { user } = useAuth();
  const qc = useQueryClient();
  const [open, setOpen] = useState<{ step: Step; license: License } | null>(null);
  const [shownKey, setShownKey] = useState<ShownKey | null>(null);
  const { query, rows, pager } = usePages("licenses", licensesApi.list, { q: typed, state: state || undefined, customer_id: customerId });
  const plans = useQuery({ queryKey: ["plans"], queryFn: plansApi.list });
  const close = () => setOpen(null);
  const done = (text: string) => { toast.success(text); void qc.invalidateQueries(); };

  const setStatus = useMutation({ mutationFn: (l: License) => licensesApi.update(l.license_id, { status: l.status === "active" ? "suspended" : "active" }), onSuccess: (l) => done(l.status === "active" ? "Licence réactivée." : "Licence suspendue."), onSettled: close });
  const newKey = useMutation({ mutationFn: (l: License) => licensesApi.newKey(l.license_id), onSuccess: (made, l) => setShownKey({ key: made.activation_key, message: made.message, customerId: l.customer_id, customer: l.customer_name, contact: l.customer_contact, isReplacement: true }), onSettled: close });
  const applyTerms = useMutation({ mutationFn: (l: License) => licensesApi.applyPlanTerms(l.license_id), onSuccess: () => done("Conditions de la formule appliquées."), onSettled: close });

  /** True when the plan was changed after this licence was sold. */
  const isBehindPlan = (l: License) => {
    const plan = plans.data?.find((p) => p.plan_id === l.plan_id);
    return !!plan && TERMS.some(([own, theirs]) => l[own as keyof License] !== plan[theirs as keyof typeof plan]);
  };

  return (
    <div className="space-y-3">
      <RecordTable query={query} rows={rows} rowKey={(l) => l.license_id} empty={typed || state ? "Aucune licence ne correspond." : "Aucune licence vendue."} columns={[
        ...(customerId ? [] : [{ title: "Client", cell: (l: License) => <Link className="font-medium underline" to={`/shops/${l.customer_id}`}>{l.customer_name}</Link> }]),
        { title: "Formule", cell: (l) => <>{l.plan_name || "-"}<div className="text-xs text-muted-foreground">Vendue le {formatDate(l.issued_at)}</div>{l.note && <div className="max-w-60 truncate text-xs text-muted-foreground" title={l.note}>{l.note}</div>}</> },
        { title: "PC", cell: (l) => `${l.seats_used} sur ${l.seat_limit}` },
        { title: "Fin", cell: (l) => formatDate(l.expires_at, "Sans fin") },
        { title: "Paiement", cell: (l) => <Money license={l} /> },
        { title: "État", cell: (l) => <State license={l} /> },
        { title: "", cell: (l) => canSell(user?.role) && (
          <div className="flex min-w-72 flex-wrap justify-end gap-1">
            {owed(l) > 0 && <Button size="sm" onClick={() => setOpen({ step: "pay", license: l })}>Encaisser</Button>}
            {l.expires_at && <Button size="sm" onClick={() => setOpen({ step: "renew", license: l })}>Renouveler</Button>}
            <Button size="sm" variant="outline" onClick={() => setOpen({ step: "edit", license: l })}>Modifier</Button>
            <Button size="sm" variant="outline" onClick={() => setOpen({ step: "key", license: l })}>Nouvelle clé</Button>
            {isOwner(user?.role) && isBehindPlan(l) && <Button size="sm" variant="outline" onClick={() => setOpen({ step: "terms", license: l })}>Mettre à jour la formule</Button>}
            {l.status === "active"
              ? <Button size="sm" variant="destructive" onClick={() => setOpen({ step: "suspend", license: l })}>Suspendre</Button>
              : <Button size="sm" variant="outline" disabled={setStatus.isPending} onClick={() => setStatus.mutate(l)}>Réactiver</Button>}
          </div>
        ) },
      ]} />
      {pager}
      {open?.step === "pay" && <PaymentDialog license={open.license} onClose={close} />}
      {open?.step === "renew" && <RenewDialog license={open.license} onClose={close} />}
      {open?.step === "edit" && <EditLicenseDialog license={open.license} onClose={close} />}
      {open?.step === "key" && <FormDialog title={`Nouvelle clé pour ${open.license.customer_name} ?`} description="À faire si la clé est perdue ou connue d'autres personnes. L'ancienne ne marchera plus. Les PC déjà activés continuent." submit="Créer une nouvelle clé" busy={newKey.isPending} onSubmit={() => newKey.mutate(open.license)} onClose={close} />}
      {open?.step === "suspend" && <FormDialog danger title={`Suspendre ${open.license.customer_name} ?`} description="À la prochaine vérification, ses PC appliquent la règle de fin de la formule. Ses données restent. Vous pouvez réactiver à tout moment." submit="Suspendre" busy={setStatus.isPending} onSubmit={() => setStatus.mutate(open.license)} onClose={close} />}
      {open?.step === "terms" && <FormDialog title="Donner les conditions actuelles de la formule ?" description={`La formule ${open.license.plan_name} a changé depuis la vente. ${open.license.customer_name} recevra le nombre de PC, la durée et les règles d'aujourd'hui. Sa date de fin ne change pas.`} submit="Appliquer" busy={applyTerms.isPending} onSubmit={() => applyTerms.mutate(open.license)} onClose={close} />}
      {shownKey && <KeyDialog shown={shownKey} onClose={() => setShownKey(null)} />}
    </div>
  );
}
