import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PageHeader } from "@/components/shared/PageHeader";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { devicesApi } from "@/services/api/devices";

/** Activated PCs. Revoking one frees its seat; the PC's data is untouched but it can no longer validate. */
export default function DevicesPage() {
  const qc = useQueryClient();
  const { data } = useQuery({ queryKey: ["devices"], queryFn: devicesApi.list });
  const revoke = useMutation({ mutationFn: (id: string) => devicesApi.revoke(id), onSuccess: () => qc.invalidateQueries({ queryKey: ["devices"] }) });
  return (
    <div className="space-y-4">
      <PageHeader title="Devices" description="PCs that activated a licence." />
      <Table>
        <TableHeader><TableRow><TableHead>Installation</TableHead><TableHead>Machine</TableHead><TableHead>Last seen</TableHead><TableHead>Status</TableHead><TableHead /></TableRow></TableHeader>
        <TableBody>
          {data?.map((d) => (
            <TableRow key={d.device_id}>
              <TableCell className="font-mono text-xs">{d.installation_id}</TableCell>
              <TableCell>{d.public_identity || "-"}</TableCell>
              <TableCell>{d.last_seen ? new Date(d.last_seen).toLocaleString() : "never"}</TableCell>
              <TableCell><Badge variant={d.status === "active" ? "default" : "secondary"}>{d.status}</Badge></TableCell>
              <TableCell>{d.status === "active" && <Button size="sm" variant="destructive" onClick={() => revoke.mutate(d.device_id)}>Revoke</Button>}</TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  );
}
