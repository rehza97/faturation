import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { RecordTable } from "@/components/shared/RecordTable";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { usePages } from "@/hooks/usePages";
import { formatMoment } from "@/lib/format";
import { errorsApi, ISSUE_PLACES, type ErrorIssue, type IssueStatus } from "@/services/api/admin";
import { IssueDialog } from "./IssueDialog";

/** The problems of one customer, or of everybody, that stand in one place. */
export function ErrorList({ customerId, status }: { customerId?: string; status: IssueStatus }) {
  const qc = useQueryClient();
  const [shown, setShown] = useState<ErrorIssue | null>(null);
  const { query, rows, pager } = usePages("errors", errorsApi.list, { status, customer_id: customerId });
  const move = useMutation({ mutationFn: ({ issue, to }: { issue: ErrorIssue; to: IssueStatus }) => errorsApi.setStatus(issue.fingerprint, to, to === "resolved" ? issue.last_version : undefined), onSuccess: (_, { to }) => { toast.success(`Rangée dans « ${ISSUE_PLACES[to]} ».`); void qc.invalidateQueries(); } });
  return (
    <div className="space-y-3">
      <RecordTable query={query} rows={rows} rowKey={(i) => i.fingerprint} empty="Rien ici." columns={[
        { title: "Problème", cell: (i) => <><button type="button" className="block max-w-md truncate text-left underline" title={i.title} onClick={() => setShown(i)}>{i.title}</button>{i.regressed && <Badge variant="destructive">Revenue</Badge>}</> },
        { title: "Partie", cell: (i) => i.kind },
        { title: "Fois", cell: (i) => i.count },
        { title: "PC", cell: (i) => i.affected_installs },
        { title: "Version", cell: (i) => i.last_version || "-" },
        { title: "Dernière fois", cell: (i) => formatMoment(i.last_seen) },
        { title: "", className: "space-x-1 text-right", cell: (i) => (
          <>
            {i.status !== "open" && <Button size="sm" variant="outline" disabled={move.isPending} onClick={() => move.mutate({ issue: i, to: "open" })}>Rouvrir</Button>}
            {i.status !== "resolved" && <Button size="sm" variant="outline" disabled={move.isPending} onClick={() => move.mutate({ issue: i, to: "resolved" })}>Corrigée</Button>}
            {i.status !== "ignored" && <Button size="sm" variant="ghost" disabled={move.isPending} onClick={() => move.mutate({ issue: i, to: "ignored" })}>Ignorer</Button>}
          </>
        ) },
      ]} />
      {pager}
      {shown && <IssueDialog issue={shown} onClose={() => setShown(null)} />}
    </div>
  );
}
