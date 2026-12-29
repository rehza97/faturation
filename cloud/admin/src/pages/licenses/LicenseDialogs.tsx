import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Field, Select } from "@/components/shared/Field";
import { FormDialog } from "@/components/shared/FormDialog";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { formatDate, dayOf, endOfDay } from "@/lib/format";
import { toCentimes, toTyped } from "@/lib/money";
import { CustomerPicker } from "@/pages/customers/CustomerPicker";
import { announceReceipt } from "@/pages/payments/announceReceipt";
import { emptyPayment, PaymentFields, readPayment } from "@/pages/payments/PaymentFields";
import { customersApi } from "@/services/api/customers";
import { licensesApi, type License } from "@/services/api/licenses";
import { EXPIRY_MODES, plansApi, termName } from "@/services/api/plans";
import type { ShownKey } from "./KeyDialog";

/** The price and what is paid of it at once. `value` is undefined while something typed is not valid. */
function usePrice(offered: number | null | undefined) {
  const [typed, setTyped] = useState<string | null>(null); // null: nobody changed the price of the plan
  const [payment, setPayment] = useState(emptyPayment);
  const text = typed ?? toTyped(offered);
  const price = text.trim() ? toCentimes(text) : 0;
  const paid = readPayment(payment);
  const fields = (
    <>
      <Field label="Prix (DA)" help={price === null ? "Ce n'est pas un montant." : "Vide : gratuit."}><Input inputMode="decimal" aria-invalid={price === null} value={text} onChange={(e) => setTyped(e.target.value)} /></Field>
      <PaymentFields label="Payé maintenant (DA)" help="Vide : rien. Le reste est à encaisser plus tard." typed={payment} onChange={setPayment} />
    </>
  );
  return { fields, value: price === null || paid === undefined ? undefined : { price_centimes: price, ...(paid ? { payment: paid } : {}) } };
}

/** Picks a customer and a plan; the server answers with the key. */
export function SellDialog({ customerId, onSold, onClose }: { customerId: string; onSold: (key: ShownKey) => void; onClose: () => void }) {
  const qc = useQueryClient();
  const plans = useQuery({ queryKey: ["plans"], queryFn: plansApi.list });
  const [customer, setCustomer] = useState(customerId);
  const [planId, setPlanId] = useState("");
  const offered = plans.data?.filter((p) => p.is_active) ?? [];
  const plan = offered.find((p) => p.plan_id === planId);
  const price = usePrice(plan?.price_centimes);
  const sell = useMutation({
    mutationFn: async () => {
      const buyer = await qc.fetchQuery({ queryKey: ["customers", customer], queryFn: () => customersApi.get(customer) }); // first: nothing may fail after the key is made
      return { buyer, sold: await licensesApi.create(customer, planId, price.value!) };
    },
    onSuccess: ({ sold, buyer }) => {
      void qc.invalidateQueries();
      onSold({ key: sold.activation_key, message: sold.message, customerId: customer, customer: buyer.business_name, contact: buyer.contact, isReplacement: false, paymentId: sold.payment_id });
    },
  });
  return (
    <FormDialog title="Vendre une licence" submit="Créer la licence" busy={sell.isPending} disabled={!customer || !planId || !price.value} onSubmit={() => sell.mutate()} onClose={onClose}>
      <div className="space-y-1 text-sm font-medium"><span>Client</span><CustomerPicker customerId={customer} onPick={(c) => setCustomer(c?.customer_id ?? "")} /></div>
      <Field label="Formule" help={plan ? `${plan.seats} PC, ${termName(plan.term_months).toLowerCase()}. À la fin : ${EXPIRY_MODES[plan.expiry_mode].name.toLowerCase()}.` : plans.data && !offered.length ? "Aucune formule en vente : créez-en une dans Formules." : undefined}>
        <Select value={planId} onChange={(e) => setPlanId(e.target.value)}><option value="">Choisir...</option>{offered.map((p) => <option key={p.plan_id} value={p.plan_id}>{p.name}</option>)}</Select>
      </Field>
      {price.fields}
    </FormDialog>
  );
}

/** Adds paid months after the present end, or from today when it has already passed. */
export function RenewDialog({ license, onClose }: { license: License; onClose: () => void }) {
  const qc = useQueryClient();
  const plans = useQuery({ queryKey: ["plans"], queryFn: plansApi.list });
  const [months, setMonths] = useState(String(license.term_months ?? 12));
  const price = usePrice(plans.data?.find((p) => p.plan_id === license.plan_id)?.price_centimes);
  const renew = useMutation({ mutationFn: () => licensesApi.renew(license.license_id, Number(months), price.value!), onSuccess: (l) => { announceReceipt(`Renouvelée jusqu'au ${formatDate(l.expires_at)}.`, l.payment_id); void qc.invalidateQueries(); onClose(); } });
  return (
    <FormDialog title={`Renouveler ${license.customer_name}`} description={`Fin actuelle : ${formatDate(license.expires_at)}. Les mois s'ajoutent après cette date, ou à partir d'aujourd'hui si elle est passée.`} submit="Renouveler" busy={renew.isPending} disabled={!(Number(months) >= 1) || !price.value || plans.isPending} onSubmit={() => renew.mutate()} onClose={onClose}>
      <Field label="Nombre de mois"><Input autoFocus type="number" min={1} max={120} value={months} onChange={(e) => setMonths(e.target.value)} /></Field>
      {price.fields}
    </FormDialog>
  );
}

/** A note, and corrections of the end date or of the price. */
export function EditLicenseDialog({ license, onClose }: { license: License; onClose: () => void }) {
  const qc = useQueryClient();
  const before = license.expires_at ? dayOf(license.expires_at) : "";
  const [end, setEnd] = useState(before);
  const [note, setNote] = useState(license.note);
  const [billed, setBilled] = useState(toTyped(license.billed_centimes));
  const billed_centimes = billed.trim() ? toCentimes(billed) : 0;
  const save = useMutation({
    mutationFn: () => licensesApi.update(license.license_id, { note, billed_centimes: billed_centimes!, ...(end && end !== before ? { expires_at: endOfDay(end) } : {}) }),
    onSuccess: () => { toast.success("Licence enregistrée."); void qc.invalidateQueries(); onClose(); },
  });
  return (
    <FormDialog title={`Licence de ${license.customer_name}`} submit="Enregistrer" busy={save.isPending} disabled={billed_centimes === null} onSubmit={() => save.mutate()} onClose={onClose}>
      {before && <Field label="Date de fin" help="Pour offrir quelques jours ou corriger une erreur. Pour un paiement, utilisez Renouveler."><Input type="date" required value={end} onChange={(e) => setEnd(e.target.value)} /></Field>}
      <Field label="Prix total depuis la vente (DA)" help={billed_centimes === null ? "Ce n'est pas un montant." : "La vente et tous les renouvellements. À changer pour une remise ou une erreur."}><Input inputMode="decimal" aria-invalid={billed_centimes === null} value={billed} onChange={(e) => setBilled(e.target.value)} /></Field>
      <Field label="Note"><Textarea maxLength={1000} placeholder="Accord, rappel..." value={note} onChange={(e) => setNote(e.target.value)} /></Field>
    </FormDialog>
  );
}
