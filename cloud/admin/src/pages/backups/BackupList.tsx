import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { FormDialog } from "@/components/shared/FormDialog";
import { InfoDialog } from "@/components/shared/InfoDialog";
import { RecordTable } from "@/components/shared/RecordTable";
import { RowActions } from "@/components/shared/RowActions";
import { ShareMessage } from "@/components/shared/ShareMessage";
import { Badge } from "@/components/ui/badge";
import { usePages } from "@/hooks/usePages";
import { formatMoment, formatSize } from "@/lib/format";
import { backupsApi, type ShopBackup } from "@/services/api/backups";

/** The backups of one customer, or of everybody. Nobody here can open them: only the shop's recovery code does. */
export function BackupList({ customerId, typed = "" }: { customerId?: string; typed?: string }) {
  const qc = useQueryClient();
  const [chosen, setChosen] = useState<ShopBackup | null>(null);
  const [ready, setReady] = useState<{ message: string; backup: ShopBackup } | null>(null);
  const { query, rows, pager } = usePages("backups", backupsApi.list, { q: typed, customer_id: customerId });
  const prepare = useMutation({ mutationFn: (b: ShopBackup) => backupsApi.prepareRestore(b.backup_id), onSuccess: (message, backup) => { setReady({ message, backup }); void qc.invalidateQueries({ queryKey: ["restores"] }); }, onSettled: () => setChosen(null) });
  return (
    <div className="space-y-3">
      {!customerId && !!query.data?.used_bytes && <p className="text-sm">Place prise sur le serveur : <strong>{formatSize(query.data.used_bytes)}</strong></p>}
      <RecordTable query={query} rows={rows} rowKey={(b) => b.backup_id} empty={typed ? "Aucune sauvegarde ne correspond." : "Aucune sauvegarde reçue."} columns={[
        ...(customerId ? [] : [{ title: "Client", cell: (b: ShopBackup) => <Link className="font-semibold underline" to={`/shops/${b.customer_id}`}>{b.customer_name}</Link> }]),
        { title: "PC", cell: (b) => b.pc_name || "-" },
        { title: "Faite le", cell: (b) => formatMoment(b.made_at) },
        { title: "Reçue le", cell: (b) => formatMoment(b.received_at) },
        { title: "Taille", cell: (b) => formatSize(b.size) },
        { title: "État", cell: (b) => (b.damaged_at ? <Badge variant="destructive">Abîmée</Badge> : <Badge variant="success">Bonne</Badge>) },
        { title: "", className: "text-right", cell: (b) => !b.damaged_at && <RowActions of={b.customer_name} main={{ label: "Rendre au magasin", onClick: () => setChosen(b) }} /> },
      ]} />
      {pager}
      {chosen && <FormDialog title={`Rendre cette sauvegarde à ${chosen.customer_name} ?`} description={`Sauvegarde du ${formatMoment(chosen.made_at)}. Vous recevrez un message avec une adresse secrète à envoyer au client. Le fichier ne s'ouvre qu'avec le code de récupération du magasin ; rien ne change sur son PC tant qu'il ne restaure pas lui-même. Un nouveau PC doit d'abord être activé : libérez l'ancien, et créez une nouvelle clé si la sienne est perdue.`} submit="Préparer" busy={prepare.isPending} onSubmit={() => prepare.mutate(chosen)} onClose={() => setChosen(null)} />}
      {ready && <InfoDialog title={`Restauration pour ${ready.backup.customer_name}`} description="Envoyez ce message maintenant : l'adresse ne sera plus affichée." onClose={() => setReady(null)}><ShareMessage customerId={ready.backup.customer_id} contact={ready.backup.customer_contact} subject="Votre sauvegarde" message={ready.message} /></InfoDialog>}
    </div>
  );
}
