import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { toast } from "sonner";
import { Field } from "@/components/shared/Field";
import { FormDialog } from "@/components/shared/FormDialog";
import { RecordTable } from "@/components/shared/RecordTable";
import { RowActions } from "@/components/shared/RowActions";
import { Badge } from "@/components/ui/badge";
import { Input } from "@/components/ui/input";
import { usePages } from "@/hooks/usePages";
import { formatDate } from "@/lib/format";
import { formatDinars } from "@/lib/money";
import { PAYMENT_METHODS, paymentsApi, type Payment } from "@/services/api/payments";

function CancelDialog({ payment, onClose }: { payment: Payment; onClose: () => void }) {
  const qc = useQueryClient();
  const [reason, setReason] = useState("");
  const cancel = useMutation({ mutationFn: () => paymentsApi.cancel(payment.payment_id, reason), onSuccess: () => { toast.success("Paiement annulé."); void qc.invalidateQueries(); onClose(); } });
  return (
    <FormDialog danger title={`Annuler le reçu ${payment.receipt_number} ?`} description={`${formatDinars(payment.amount_centimes)} de ${payment.customer_name}. Le montant redevient à payer. La ligne reste visible avec la raison, et cela ne se défait pas.`} submit="Annuler ce paiement" leave="Retour" busy={cancel.isPending} disabled={reason.trim().length < 3} onSubmit={() => cancel.mutate()} onClose={onClose}>
      <Field label="Raison"><Input autoFocus maxLength={300} placeholder="Erreur de saisie, chèque sans provision..." value={reason} onChange={(e) => setReason(e.target.value)} /></Field>
    </FormDialog>
  );
}

/** The payments of one customer, or of everybody. */
export function PaymentList({ customerId, typed = "" }: { customerId?: string; typed?: string }) {
  const [cancelled, setCancelled] = useState<Payment | null>(null);
  const { query, rows, pager } = usePages("payments", paymentsApi.list, { q: typed, customer_id: customerId });
  return (
    <div className="space-y-3">
      {!!query.data?.total && <p className="text-sm">Reçu en tout : <strong>{formatDinars(query.data.sum_centimes)}</strong></p>}
      <RecordTable query={query} rows={rows} rowKey={(p) => p.payment_id} empty={typed ? "Aucun paiement ne correspond." : "Aucun paiement."} columns={[
        { title: "Reçu", cell: (p) => <Link className="underline" target="_blank" to={`/receipts/${p.payment_id}`}>{p.receipt_number}</Link> },
        { title: "Date", cell: (p) => formatDate(p.paid_on) },
        ...(customerId ? [] : [{ title: "Client", cell: (p: Payment) => <Link className="font-semibold underline" to={`/shops/${p.customer_id}`}>{p.customer_name}</Link> }]),
        { title: "Formule", cell: (p) => p.plan_name || "-" },
        { title: "Moyen", cell: (p) => <>{PAYMENT_METHODS[p.method]}{p.reference && <div className="text-xs text-muted-foreground">{p.reference}</div>}</> },
        { title: "Montant", cell: (p) => <span className={`whitespace-nowrap tabular-nums ${p.cancelled_at ? "line-through" : ""}`}>{formatDinars(p.amount_centimes)}</span> },
        { title: "Saisi par", cell: (p) => p.recorded_by },
        { title: "", className: "text-right", cell: (p) => (p.cancelled_at ? <span title={p.cancel_reason}><Badge variant="secondary">Annulé</Badge><div className="max-w-48 truncate md:ml-auto text-xs text-muted-foreground">{p.cancel_reason}</div></span> : <RowActions of={`le reçu ${p.receipt_number}`} more={[{ label: "Voir le reçu", onClick: () => window.open(`/receipts/${p.payment_id}`, "_blank", "noopener") }, { label: "Annuler ce paiement", danger: true, onClick: () => setCancelled(p) }]} />) },
      ]} />
      {pager}
      {cancelled && <CancelDialog payment={cancelled} onClose={() => setCancelled(null)} />}
    </div>
  );
}
