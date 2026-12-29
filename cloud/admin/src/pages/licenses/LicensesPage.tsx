import { useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Choices } from "@/components/shared/Choices";
import { PageHeader } from "@/components/shared/PageHeader";
import { SearchBox } from "@/components/shared/SearchBox";
import { Button } from "@/components/ui/button";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { canSell } from "@/types/user";
import { KeyDialog, type ShownKey } from "./KeyDialog";
import { SellDialog } from "./LicenseDialogs";
import { LicenseList } from "./LicenseList";

const STATES = { all: "Toutes", ending: "Finissent bientôt", unpaid: "À encaisser", stopped: "Suspendues" };
type State = keyof typeof STATES;

/** Sell a licence and find one. The address keeps the search, so other pages can link to it. */
export default function LicensesPage() {
  const { user } = useAuth();
  const [params, setParams] = useSearchParams();
  const [shownKey, setShownKey] = useState<ShownKey | null>(null);
  const typed = params.get("q") ?? "", asked = params.get("state") ?? "";
  const state: State = asked in STATES ? (asked as State) : "all";
  const selling = params.get("sell"); // a customer, or "new"
  const change = (name: string, value: string) => { const next = new URLSearchParams(params); if (value) next.set(name, value); else next.delete(name); setParams(next, { replace: true }); };
  return (
    <div className="space-y-5">
      <PageHeader title="Licences" description="Vendez une licence, donnez la clé au client, encaissez, renouvelez." actions={canSell(user?.role) && <Button onClick={() => change("sell", "new")}>Vendre une licence</Button>} />
      <div className="flex flex-wrap items-center gap-3">
        <SearchBox value={typed} onChange={(q) => change("q", q)} placeholder="Client, formule ou note" />
        <Choices label="État" names={STATES} value={state} onChange={(s) => change("state", s === "all" ? "" : s)} />
      </div>
      <LicenseList typed={typed} state={state === "all" ? "" : state} />
      {selling && <SellDialog customerId={selling === "new" ? "" : selling} onSold={(key) => { change("sell", ""); setShownKey(key); }} onClose={() => change("sell", "")} />}
      {shownKey && <KeyDialog shown={shownKey} onClose={() => setShownKey(null)} />}
    </div>
  );
}
