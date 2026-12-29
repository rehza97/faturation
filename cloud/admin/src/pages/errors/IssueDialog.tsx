import { useQuery } from "@tanstack/react-query";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { errorText } from "@/lib/errorText";
import { formatMoment } from "@/lib/format";
import { errorsApi, type ErrorEvent, type ErrorIssue } from "@/services/api/admin";

function EventDetail({ event: e }: { event: ErrorEvent }) {
  const context = Object.entries(e.context);
  return (
    <details className="rounded-md border p-3 text-sm">
      <summary className="cursor-pointer">{formatMoment(e.occurred_at)}, {e.customer_name || e.shop_name || "magasin inconnu"}, version {e.app_version || "inconnue"}{e.user_note && " (avec un message)"}{!e.is_proven && " (PC non vérifié)"}</summary>
      <div className="mt-3 space-y-3">
        {!e.is_proven && <p className="text-xs text-muted-foreground">Ce PC n'a pas prouvé qui il est (programme pas activé, ancienne version, ou faux rapport). Il ne compte ni pour les alertes ni pour l'arrêt d'une version.</p>}
        {e.user_note && <p className="rounded bg-muted p-2">{e.user_note}</p>}
        <p>{e.message}</p>
        <p className="font-mono text-xs text-muted-foreground">{e.installation_id} {e.os_release}</p>
        {e.breadcrumbs.length > 0 && <ol className="list-inside list-decimal text-xs">{e.breadcrumbs.map((b, i) => <li key={i}>{formatMoment(b.ts)} {b.type} {b.name}</li>)}</ol>}
        {context.length > 0 && <dl className="grid grid-cols-[auto_1fr] gap-x-3 text-xs">{context.map(([k, v]) => <div key={k} className="contents"><dt className="text-muted-foreground">{k}</dt><dd className="break-all">{v}</dd></div>)}</dl>}
        {e.stack && <pre className="max-h-72 overflow-auto rounded bg-muted p-2 text-xs">{e.stack}</pre>}
      </div>
    </details>
  );
}

/** Everything the PCs sent about one problem. The server writes in the journal who looked. */
export function IssueDialog({ issue, onClose }: { issue: ErrorIssue; onClose: () => void }) {
  const query = useQuery({ queryKey: ["error", issue.fingerprint], queryFn: () => errorsApi.detail(issue.fingerprint), staleTime: Infinity });
  return (
    <Dialog open onOpenChange={(open) => { if (!open) onClose(); }}>
      <DialogContent className="max-h-[90vh] grid-cols-[minmax(0,1fr)] overflow-y-auto sm:max-w-3xl">
        <DialogHeader><DialogTitle>{issue.title}</DialogTitle><DialogDescription>{issue.count} fois sur {issue.affected_installs} PC, depuis le {formatMoment(issue.first_seen)}. Les 50 derniers rapports :</DialogDescription></DialogHeader>
        {query.isError ? <p role="alert" className="text-sm text-destructive">{errorText(query.error)}</p> : query.data ? query.data.events.map((e) => <EventDetail key={e.id} event={e} />) : <p className="text-sm text-muted-foreground">Chargement...</p>}
      </DialogContent>
    </Dialog>
  );
}
