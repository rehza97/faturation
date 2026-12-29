import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Choices } from "@/components/shared/Choices";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { SearchBox } from "@/components/shared/SearchBox";
import { Badge } from "@/components/ui/badge";
import { usePages } from "@/hooks/usePages";
import { formatMoment } from "@/lib/format";
import { securityApi } from "@/services/api/admin";

const REASONS: Record<string, string> = { bad_password: "Mauvais mot de passe", unknown: "Compte inconnu", inactive: "Compte bloqué", bad_mfa: "Mauvais code" };

const FILTERS = { all: "Tous", refused: "Refusés" };

/** Every try to enter the panel, and the rules of this server. */
export default function LoginsPage() {
  const [failedOnly, setFailedOnly] = useState(false);
  const policy = useQuery({ queryKey: ["policy"], queryFn: securityApi.policy });
  const [typed, setTyped] = useState("");
  const { query, rows, pager } = usePages("logins", securityApi.logins, { q: typed, failed_only: failedOnly });
  return (
    <div className="space-y-5">
      <PageHeader title="Connexions" description="Les essais pour entrer dans ce panneau." />
      {policy.data && <p className="max-w-[80ch] text-sm text-muted-foreground">Double vérification {policy.data.require_2fa ? "obligatoire" : "au choix de chacun"}. Panneau ouvert {policy.data.ip_allowlist.length ? `seulement depuis ${policy.data.ip_allowlist.join(", ")}` : "depuis toute connexion internet"}. Ces règles se changent dans deploy/api.env.</p>}
      <div className="flex flex-wrap items-center gap-3"><SearchBox value={typed} onChange={setTyped} placeholder="E-mail ou adresse internet" /><Choices label="Quels essais" names={FILTERS} value={failedOnly ? "refused" : "all"} onChange={(f) => setFailedOnly(f === "refused")} /></div>
      <RecordTable query={query} rows={rows} rowKey={(r) => r.id} empty="Aucun essai." columns={[
        { title: "Quand", cell: (r) => formatMoment(r.at) },
        { title: "E-mail", cell: (r) => r.email },
        { title: "Adresse internet", cell: (r) => r.ip },
        { title: "Résultat", cell: (r) => (r.success ? "Entré" : <Badge variant="destructive">{REASONS[r.reason] ?? r.reason}</Badge>) },
      ]} />
      {pager}
    </div>
  );
}
