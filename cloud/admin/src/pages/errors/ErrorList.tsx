import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { RecordTable } from "@/components/shared/RecordTable";
import { RowActions } from "@/components/shared/RowActions";
import { Badge } from "@/components/ui/badge";
import { usePages } from "@/hooks/usePages";
import { formatMoment } from "@/lib/format";
import { errorsApi, ISSUE_PLACES, type ErrorIssue, type IssueStatus } from "@/services/api/admin";
import { IssueDialog } from "./IssueDialog";

/** The part of the program that reported it. */
const KINDS: Record<string, string> = { ui: "Écran", service: "Service", rpc: "Écran et service", http: "Internet", crash: "Arrêt du programme", server: "Serveur" };
const EMPTY: Record<IssueStatus, string> = { open: "Aucune erreur à traiter.", resolved: "Aucune erreur corrigée pour le moment.", ignored: "Aucune erreur ignorée." };

/** The problems of one customer, or of everybody, that stand in one place. */
export function ErrorList({ customerId, status }: { customerId?: string; status: IssueStatus }) {
  const qc = useQueryClient();
  const [shown, setShown] = useState<ErrorIssue | null>(null);
  const { query, rows, pager } = usePages("errors", errorsApi.list, { status, customer_id: customerId });
  const move = useMutation({ mutationFn: ({ issue, to }: { issue: ErrorIssue; to: IssueStatus }) => errorsApi.setStatus(issue.fingerprint, to, to === "resolved" ? issue.last_version : undefined), onSuccess: (_, { to }) => { toast.success(`Rangée dans « ${ISSUE_PLACES[to]} ».`); void qc.invalidateQueries(); } });
  const to = (issue: ErrorIssue, place: IssueStatus, label: string) => ({ label, disabled: move.isPending, onClick: () => move.mutate({ issue, to: place }) });
  return (
    <div className="space-y-3">
      <RecordTable query={query} rows={rows} rowKey={(i) => i.fingerprint} empty={EMPTY[status]} columns={[
        { title: "Problème", cell: (i) => <><button type="button" className="block max-w-full truncate text-left font-semibold text-primary underline decoration-primary/30 underline-offset-3 hover:decoration-current md:max-w-md" title={i.title} onClick={() => setShown(i)}>{i.title}</button>{i.regressed && <Badge variant="destructive">Revenue</Badge>}</> },
        { title: "Partie", cell: (i) => KINDS[i.kind] ?? i.kind },
        { title: "Fois", cell: (i) => i.count },
        { title: "PC", cell: (i) => i.affected_installs },
        { title: "Version", cell: (i) => i.last_version || "-" },
        { title: "Dernière fois", cell: (i) => formatMoment(i.last_seen) },
        { title: "", className: "text-right", cell: (i) => (
          <RowActions of={i.title} main={i.status === "open" ? to(i, "resolved", "Corrigée") : to(i, "open", "Rouvrir")}
            more={[{ label: "Voir les rapports", onClick: () => setShown(i) }, i.status === "ignored" && to(i, "resolved", "Corrigée"), i.status !== "ignored" && to(i, "ignored", "Ignorer")]} />
        ) },
      ]} />
      {pager}
      {shown && <IssueDialog issue={shown} onClose={() => setShown(null)} />}
    </div>
  );
}
