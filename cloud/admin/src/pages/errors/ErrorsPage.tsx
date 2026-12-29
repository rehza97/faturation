import { useState } from "react";
import { Choices } from "@/components/shared/Choices";
import { PageHeader } from "@/components/shared/PageHeader";
import { ISSUE_PLACES, type IssueStatus } from "@/services/api/admin";
import { ErrorList } from "./ErrorList";

/** Problems reported by the PCs; the same problem is one line however often it comes. */
export default function ErrorsPage() {
  const [status, setStatus] = useState<IssueStatus>("open");
  return (
    <div className="space-y-5">
      <PageHeader title="Erreurs" description="Les problèmes signalés par les PC. Une erreur corrigée qui revient s'affiche de nouveau ici." />
      <div className="flex"><Choices label="Quelles erreurs" names={ISSUE_PLACES} value={status} onChange={setStatus} /></div>
      <ErrorList status={status} />
    </div>
  );
}
