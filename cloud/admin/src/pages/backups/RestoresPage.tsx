import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { toast } from "sonner";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { RowActions } from "@/components/shared/RowActions";
import { SearchBox } from "@/components/shared/SearchBox";
import { Badge } from "@/components/ui/badge";
import { usePages } from "@/hooks/usePages";
import { formatMoment } from "@/lib/format";
import { restoresApi } from "@/services/api/backups";

/** The secret addresses given to shops, and whether they were used. */
export default function RestoresPage() {
  const qc = useQueryClient();
  const [typed, setTyped] = useState("");
  const { query, rows, pager } = usePages("restores", restoresApi.list, { q: typed });
  const cancel = useMutation({ mutationFn: restoresApi.cancel, onSuccess: () => { toast.success("L'adresse ne marche plus."); void qc.invalidateQueries({ queryKey: ["restores"] }); } });
  return (
    <div className="space-y-5">
      <PageHeader title="Restaurations" description="Les sauvegardes rendues à des magasins. Pour en rendre une : Sauvegardes, puis « Rendre au magasin »." />
      <SearchBox value={typed} onChange={setTyped} placeholder="Client" />
      <RecordTable query={query} rows={rows} rowKey={(r) => r.link_id} empty={typed ? "Rien ne correspond." : "Aucune restauration préparée."} columns={[
        { title: "Client", cell: (r) => <Link className="font-semibold underline" to={`/shops/${r.customer_id}`}>{r.customer_name}</Link> },
        { title: "Sauvegarde du", cell: (r) => formatMoment(r.backup_made_at) },
        { title: "Préparée", cell: (r) => <>{formatMoment(r.created_at)}<div className="text-xs text-muted-foreground">{r.created_by}</div></> },
        { title: "Valable jusqu'au", cell: (r) => formatMoment(r.expires_at) },
        { title: "Téléchargée", cell: (r) => (r.downloads ? `${r.downloads} fois, ${formatMoment(r.last_download_at)}` : "Pas encore") },
        { title: "État", cell: (r) => (r.is_open ? <Badge variant="success">Ouverte</Badge> : <Badge variant="secondary">{r.cancelled_at ? "Arrêtée" : "Terminée"}</Badge>) },
        { title: "", className: "text-right", cell: (r) => r.is_open && <RowActions of={r.customer_name} main={{ label: "Arrêter", disabled: cancel.isPending, onClick: () => cancel.mutate(r.link_id) }} /> },
      ]} />
      {pager}
    </div>
  );
}
