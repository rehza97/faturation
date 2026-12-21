import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PageHeader } from "@/components/shared/PageHeader";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { errorsApi } from "@/services/api/admin";

export default function ErrorsPage() {
  const [status, setStatus] = useState("open");
  const qc = useQueryClient();
  const { data } = useQuery({ queryKey: ["errors", status], queryFn: () => errorsApi.list(status) });
  const set = useMutation({ mutationFn: ({ fp, s }: { fp: string; s: string }) => errorsApi.setStatus(fp, s), onSuccess: () => qc.invalidateQueries({ queryKey: ["errors"] }) });
  return (
    <div className="space-y-4">
      <PageHeader title="App errors" description="Crashes and errors reported by desktop installations, grouped by fingerprint." />
      <div className="flex gap-2">{["open", "resolved", "ignored"].map((s) => <Button key={s} size="sm" variant={s === status ? "default" : "outline"} onClick={() => setStatus(s)}>{s}</Button>)}</div>
      <Table>
        <TableHeader><TableRow><TableHead>Issue</TableHead><TableHead>Kind</TableHead><TableHead>Count</TableHead><TableHead>Installs</TableHead><TableHead>Last version</TableHead><TableHead /></TableRow></TableHeader>
        <TableBody>
          {data?.items.map((i) => (
            <TableRow key={i.fingerprint}>
              <TableCell>{i.title} {i.regressed && <Badge variant="destructive">regressed</Badge>}</TableCell>
              <TableCell>{i.kind}</TableCell><TableCell>{i.count}</TableCell><TableCell>{i.affected_installs}</TableCell><TableCell>{i.last_version}</TableCell>
              <TableCell className="space-x-1">
                {i.status !== "resolved" && <Button size="sm" variant="outline" onClick={() => set.mutate({ fp: i.fingerprint, s: "resolved" })}>Resolve</Button>}
                {i.status !== "ignored" && <Button size="sm" variant="ghost" onClick={() => set.mutate({ fp: i.fingerprint, s: "ignored" })}>Ignore</Button>}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  );
}
