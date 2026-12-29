import { useEffect } from "react";
import { useQuery } from "@tanstack/react-query";
import { useParams } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { errorText } from "@/lib/errorText";
import { formatDate } from "@/lib/format";
import { formatDinars } from "@/lib/money";
import { systemApi } from "@/services/api/admin";
import { PAYMENT_METHODS, paymentsApi } from "@/services/api/payments";

/** One sheet for the customer. The browser prints it, or saves it as a PDF to send. */
export default function ReceiptPage() {
  const { id = "" } = useParams();
  const options = useQuery({ queryKey: ["options"], queryFn: systemApi.options });
  const payment = useQuery({ queryKey: ["payments", id], queryFn: () => paymentsApi.get(id) });
  const number = payment.data?.receipt_number;
  useEffect(() => { if (number) document.title = `Reçu ${number}`; }, [number]); // the name of the PDF file
  const failed = payment.error ?? options.error;
  if (failed) return <p role="alert" className="p-6">{errorText(failed)}</p>;
  if (!payment.data || !options.data) return <p className="p-6 text-muted-foreground">Chargement...</p>;
  const p = payment.data;
  const lines: [string, string][] = [
    ["Reçu de", [p.customer_name, p.customer_city].filter(Boolean).join(", ")],
    ["Pour", `Licence du programme${p.plan_name && `, formule ${p.plan_name}`}`],
    ["Moyen de paiement", [PAYMENT_METHODS[p.method], p.reference].filter(Boolean).join(", ")],
    ["Date du paiement", formatDate(p.paid_on)],
  ];
  return (
    <main className="mx-auto max-w-2xl space-y-8 bg-white p-6 text-black sm:p-10">
      <div className="flex justify-end gap-2 print:hidden"><Button onClick={() => window.print()}>Imprimer ou enregistrer en PDF</Button></div>
      <header className="flex flex-wrap justify-between gap-4">
        <div><p className="text-lg font-semibold">{options.data.vendor_name}</p><p className="text-sm whitespace-pre-line">{options.data.vendor_details}</p></div>
        <div className="sm:text-right"><h1 className="text-xl font-bold">Reçu de paiement</h1><p>N° {p.receipt_number}</p></div>
      </header>
      {p.cancelled_at && <p className="border-2 border-red-700 p-3 text-center font-bold text-red-700">ANNULÉ LE {formatDate(p.cancelled_at)}</p>}
      <dl className="divide-y border-y">
        {lines.map(([name, value]) => <div key={name} className="grid gap-1 py-2 sm:grid-cols-[12rem_1fr]"><dt className="text-neutral-600">{name}</dt><dd>{value}</dd></div>)}
        <div className="grid gap-1 py-3 text-lg font-bold sm:grid-cols-[12rem_1fr]"><dt>Montant</dt><dd>{formatDinars(p.amount_centimes)}</dd></div>
      </dl>
      <p className="text-right">Signature et cachet</p>
      <p className="pt-16 text-xs text-neutral-600">Ce reçu prouve un paiement ; il ne remplace pas une facture.</p>
    </main>
  );
}
