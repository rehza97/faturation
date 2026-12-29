import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Choices } from "@/components/shared/Choices";
import { Contact } from "@/components/shared/Contact";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { SearchBox } from "@/components/shared/SearchBox";
import { usePages } from "@/hooks/usePages";
import { formatMoment } from "@/lib/format";
import { shopsApi } from "@/services/api/shops";
import { ShopState } from "./ShopState";

const FILTERS = { all: "Tous", attention: "À appeler" };

/** The shops that run the program, and which of them need a call. */
export default function ShopsPage() {
  const [params, setParams] = useSearchParams();
  const [typed, setTyped] = useState("");
  const attention = params.has("attention");
  const { query, rows, pager } = usePages("shops", shopsApi.list, { q: typed, attention });
  return (
    <div className="space-y-5">
      <PageHeader title="Magasins en service" description="Ceux qui ont au moins un PC activé. Pour plusieurs PC, la ligne montre celui qui va le moins bien." />
      <div className="flex flex-wrap items-center gap-3">
        <SearchBox value={typed} onChange={setTyped} placeholder="Nom, ville ou téléphone" />
        <Choices label="Quels magasins" names={FILTERS} value={attention ? "attention" : "all"} onChange={(f) => setParams(f === "attention" ? { attention: "1" } : {}, { replace: true })} />
      </div>
      <RecordTable query={query} rows={rows} rowKey={(s) => s.customer_id} empty={typed || attention ? "Aucun magasin dans ce cas." : "Aucun PC activé pour le moment."} columns={[
        { title: "Magasin", cell: (s) => <><Link className="font-semibold underline" to={`/shops/${s.customer_id}`}>{s.business_name}</Link>{s.city && <div className="text-xs text-muted-foreground">{s.city}</div>}</> },
        { title: "Contact", cell: (s) => <Contact value={s.contact} /> },
        { title: "PC", cell: (s) => s.pcs },
        { title: "Version", cell: (s) => s.app_version || "-" },
        { title: "Vu", cell: (s) => formatMoment(s.last_seen) },
        { title: "Sauvegarde en ligne", cell: (s) => (s.backup_is_off ? "Éteinte par le magasin" : formatMoment(s.last_backup_at, "Aucune")) },
        { title: "État", cell: (s) => <ShopState shop={s} /> },
      ]} />
      {pager}
    </div>
  );
}
