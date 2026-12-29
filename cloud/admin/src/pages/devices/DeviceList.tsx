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
import { useAuth } from "@/features/auth/hooks/useAuth";
import { usePages } from "@/hooks/usePages";
import { formatDate, formatMoment, pcName, shortInstallation } from "@/lib/format";
import { devicesApi, type Device } from "@/services/api/devices";
import { canSupport } from "@/types/user";

function RenameDialog({ device, onClose }: { device: Device; onClose: () => void }) {
  const qc = useQueryClient();
  const [label, setLabel] = useState(device.label);
  const save = useMutation({ mutationFn: () => devicesApi.rename(device.device_id, label), onSuccess: () => { toast.success("Nom enregistré."); void qc.invalidateQueries(); onClose(); } });
  return (
    <FormDialog title="Nommer ce PC" description={`Chez ${device.customer_name}. Nom Windows : ${device.pc_name || "inconnu"}. Votre nom ne se voit que dans ce panneau.`} submit="Enregistrer" busy={save.isPending} onSubmit={() => save.mutate()} onClose={onClose}>
      <Field label="Nom" help="Vide : le nom Windows."><Input autoFocus maxLength={60} placeholder="Caisse 1, bureau..." value={label} onChange={(e) => setLabel(e.target.value)} /></Field>
    </FormDialog>
  );
}

function State({ device: d }: { device: Device }) {
  if (d.status !== "active") return <Badge variant="secondary">Libéré {formatDate(d.revoked_at, "")}</Badge>;
  if (d.license_status !== "active") return <Badge variant="destructive">{d.license_status === "suspended" ? "Suspendue" : "Annulée"}</Badge>;
  return <Badge variant="success">Actif</Badge>;
}

/** The PCs of one customer, or of everybody. */
export function DeviceList({ customerId, typed = "" }: { customerId?: string; typed?: string }) {
  const { user } = useAuth();
  const qc = useQueryClient();
  const [freed, setFreed] = useState<Device | null>(null);
  const [named, setNamed] = useState<Device | null>(null);
  const { query, rows, pager } = usePages("devices", devicesApi.list, { q: typed, customer_id: customerId });
  const free = useMutation({ mutationFn: (id: string) => devicesApi.revoke(id), onSuccess: () => { toast.success("La place est libre."); void qc.invalidateQueries(); }, onSettled: () => setFreed(null) });
  return (
    <div className="space-y-3">
      <RecordTable query={query} rows={rows} rowKey={(d) => d.device_id} empty={typed ? "Aucun PC ne correspond." : "Aucun PC activé."} columns={[
        ...(customerId ? [] : [{ title: "Client", cell: (d: Device) => <Link className="font-semibold underline" to={`/shops/${d.customer_id}`}>{d.customer_name}</Link> }]),
        { title: "PC", cell: (d) => <><div className="font-medium">{pcName(d)}</div><div className="font-mono text-xs text-muted-foreground" title={d.installation_id}>{shortInstallation(d.installation_id)}</div></> },
        { title: "Version", cell: (d) => d.app_version || "-" },
        { title: "Activé", cell: (d) => formatDate(d.activated_at) },
        { title: "Vu", cell: (d) => formatMoment(d.last_seen, "jamais") },
        { title: "Sauvegarde en ligne", cell: (d) => (d.backup_is_off ? "Éteinte par le magasin" : formatMoment(d.last_backup_at, "Aucune")) },
        { title: "État", cell: (d) => <State device={d} /> },
        { title: "", className: "text-right", cell: (d) => canSupport(user?.role) && <RowActions of={pcName(d)} more={[{ label: "Nommer ce PC", onClick: () => setNamed(d) }, d.status === "active" && { label: "Libérer la place", danger: true, onClick: () => setFreed(d) }]} /> },
      ]} />
      {pager}
      {named && <RenameDialog device={named} onClose={() => setNamed(null)} />}
      {freed && <FormDialog danger title={`Libérer ${pcName(freed)} de ${freed.customer_name} ?`} description={`Vu ${formatMoment(freed.last_seen, "jamais")}. Pour un PC en panne, volé ou remplacé. La place sert alors à un autre PC. Celui-ci devra être activé de nouveau ; ses données restent.`} submit="Libérer" busy={free.isPending} onSubmit={() => free.mutate(freed.device_id)} onClose={() => setFreed(null)} />}
    </div>
  );
}
