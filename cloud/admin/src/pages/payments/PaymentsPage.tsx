import { useState } from "react";
import { PageHeader } from "@/components/shared/PageHeader";
import { SearchBox } from "@/components/shared/SearchBox";
import { PaymentList } from "./PaymentList";

/** What the shops paid for their licences. */
export default function PaymentsPage() {
  const [typed, setTyped] = useState("");
  return (
    <div className="space-y-4">
      <PageHeader title="Paiements" description="L'argent reçu pour les licences. Pour en ajouter un : Licences, puis Encaisser." />
      <SearchBox value={typed} onChange={setTyped} placeholder="Client, numéro de reçu ou de chèque" />
      <PaymentList typed={typed} />
    </div>
  );
}
