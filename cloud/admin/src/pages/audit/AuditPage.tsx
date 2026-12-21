import { useQuery } from "@tanstack/react-query";
import { PageHeader } from "@/components/shared/PageHeader";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { auditApi } from "@/services/api/admin";

export default function AuditPage() {
  const { data } = useQuery({ queryKey: ["audit"], queryFn: () => auditApi.list() });
  return (
    <div className="space-y-4">
      <PageHeader title="Audit log" description="Every privileged admin action. Never contains secrets." />
      <Table>
        <TableHeader><TableRow><TableHead>When</TableHead><TableHead>Actor</TableHead><TableHead>Action</TableHead><TableHead>Target</TableHead></TableRow></TableHeader>
        <TableBody>{data?.items.map((r) => <TableRow key={r.id}><TableCell>{new Date(r.at).toLocaleString()}</TableCell><TableCell>{r.actor}</TableCell><TableCell>{r.action}</TableCell><TableCell>{r.target_type} {r.target_id}</TableCell></TableRow>)}</TableBody>
      </Table>
    </div>
  );
}
