import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { SearchBox } from "@/components/shared/SearchBox";
import { Badge } from "@/components/ui/badge";
import { usePages } from "@/hooks/usePages";
import { formatMoment, plural } from "@/lib/format";
import { shopsApi, type Shop } from "@/services/api/shops";

function Attention({ shop: s }: { shop: Shop }) {
  const reasons = [s.is_silent && "Sans nouvelles", s.is_unsaved && "Sauvegarde en retard", s.problems > 0 && plural(s.problems, "erreur")].filter(Boolean);
  return reasons.length ? <div className="flex flex-wrap gap-1">{reasons.map((r) => <Badge key={String(r)} variant="warning">{r}</Badge>)}</div> : <Badge variant="success">Tout va bien</Badge>;
}

/** The shops that run the program, and which of them need a call. */
export default function ShopsPage() {
  const [params, setParams] = useSearchParams();
  const [typed, setTyped] = useState("");
  const attention = params.has("attention");
  const { query, rows, pager } = usePages("shops", shopsApi.list, { q: typed, attention });
  return (
    <div className="space-y-4">
      <PageHeader title="Magasins en service" description="Ceux qui ont au moins un PC activé. Pour plusieurs PC, la ligne montre celui qui va le moins bien." />
      <div className="flex flex-wrap items-center gap-4">
        <SearchBox value={typed} onChange={setTyped} placeholder="Nom, ville ou téléphone" />
        <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={attention} onChange={(e) => setParams(e.target.checked ? { attention: "1" } : {}, { replace: true })} />Seulement ceux à voir</label>
      </div>
      <RecordTable query={query} rows={rows} rowKey={(s) => s.customer_id} empty={typed || attention ? "Aucun magasin dans ce cas." : "Aucun PC activé pour le moment."} columns={[
        { title: "Magasin", cell: (s) => <><Link className="font-medium underline" to={`/shops/${s.customer_id}`}>{s.business_name}</Link>{s.city && <div className="text-xs text-muted-foreground">{s.city}</div>}</> },
        { title: "Contact", cell: (s) => s.contact || "-" },
        { title: "PC", cell: (s) => s.pcs },
        { title: "Version", cell: (s) => s.app_version || "-" },
        { title: "Vu", cell: (s) => formatMoment(s.last_seen) },
        { title: "Sauvegarde en ligne", cell: (s) => (s.backup_is_off ? "Éteinte par le magasin" : formatMoment(s.last_backup_at, "Aucune")) },
        { title: "État", cell: (s) => <Attention shop={s} /> },
      ]} />
      {pager}
    </div>
  );
}
