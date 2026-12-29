import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { FormDialog } from "@/components/shared/FormDialog";
import { formatDinars, toTyped } from "@/lib/money";
import { owed, type License } from "@/services/api/licenses";
import { paymentsApi } from "@/services/api/payments";
import { announceReceipt } from "./announceReceipt";
import { emptyPayment, PaymentFields, readPayment } from "./PaymentFields";

/** Money received for a licence that is already sold. */
export function PaymentDialog({ license, onClose }: { license: License; onClose: () => void }) {
  const qc = useQueryClient();
  const left = Math.max(0, owed(license));
  const [typed, setTyped] = useState(() => emptyPayment(toTyped(left)));
  const payment = readPayment(typed);
  const add = useMutation({
    mutationFn: () => paymentsApi.add(license.license_id, payment!),
    onSuccess: (p) => { announceReceipt("Paiement enregistré.", p.payment_id); void qc.invalidateQueries(); onClose(); },
  });
  return (
    <FormDialog title={`Paiement de ${license.customer_name}`} description={left ? `Il reste ${formatDinars(left)} à payer sur ${formatDinars(license.billed_centimes)}.` : "Cette licence est entièrement payée."} submit="Enregistrer le paiement" busy={add.isPending} disabled={!payment} onSubmit={() => add.mutate()} onClose={onClose}>
      <PaymentFields label="Montant reçu (DA)" typed={typed} onChange={setTyped} />
    </FormDialog>
  );
}
