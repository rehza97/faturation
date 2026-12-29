import { useState } from "react";
import { PageHeader } from "@/components/shared/PageHeader";
import { Button } from "@/components/ui/button";
import { ISSUE_PLACES, type IssueStatus } from "@/services/api/admin";
import { ErrorList } from "./ErrorList";

/** Problems reported by the PCs; the same problem is one line however often it comes. */
export default function ErrorsPage() {
  const [status, setStatus] = useState<IssueStatus>("open");
  return (
    <div className="space-y-4">
      <PageHeader title="Erreurs" description="Les problèmes signalés par les PC. Une erreur corrigée qui revient s'affiche de nouveau ici." />
      <div className="flex gap-2">{(Object.keys(ISSUE_PLACES) as IssueStatus[]).map((s) => <Button key={s} size="sm" aria-pressed={s === status} variant={s === status ? "default" : "outline"} onClick={() => setStatus(s)}>{ISSUE_PLACES[s]}</Button>)}</div>
      <ErrorList status={status} />
    </div>
  );
}
