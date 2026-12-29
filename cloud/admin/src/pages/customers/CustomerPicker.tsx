import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { usePages } from "@/hooks/usePages";
import { customersApi, type Customer } from "@/services/api/customers";

const SHOWN = 6;

/** Finds one customer among many: type a part of the name, the town or the telephone, then click. */
export function CustomerPicker({ customerId, onPick }: { customerId: string; onPick: (customer: Customer | null) => void }) {
  const [typed, setTyped] = useState("");
  const chosen = useQuery({ queryKey: ["customers", customerId], queryFn: () => customersApi.get(customerId), enabled: !!customerId });
  const { query, rows } = usePages("customers", customersApi.list, { q: typed });
  if (customerId) return <div className="flex items-center justify-between rounded-md border px-3 py-1.5 text-sm"><span className="font-medium">{chosen.data ? `${chosen.data.business_name}${chosen.data.city && ` (${chosen.data.city})`}` : "Chargement..."}</span><Button type="button" size="sm" variant="ghost" onClick={() => onPick(null)}>Changer</Button></div>;
  return (
    <div className="space-y-1">
      <Input autoFocus type="search" aria-label="Chercher un client" placeholder="Nom, ville ou téléphone" value={typed} onChange={(e) => setTyped(e.target.value)} />
      <div className="divide-y rounded-md border text-sm">
        {rows?.slice(0, SHOWN).map((c) => <button key={c.customer_id} type="button" className="block w-full px-3 py-1.5 text-left hover:bg-muted" onClick={() => onPick(c)}>{c.business_name}{c.city && ` (${c.city})`}</button>)}
        {rows?.length === 0 && <p className="px-3 py-1.5 text-muted-foreground">Aucun client ne correspond : ajoutez-le dans Clients.</p>}
        {(query.data?.total ?? 0) > SHOWN && <p className="px-3 py-1.5 text-xs text-muted-foreground">{query.data!.total - SHOWN} de plus : tapez quelques lettres.</p>}
      </div>
    </div>
  );
}
