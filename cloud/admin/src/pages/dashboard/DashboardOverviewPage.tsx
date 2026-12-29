import { useState, type ReactNode } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { toast } from "sonner";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { daysUntil, formatDate, formatMoment, formatNumber, plural } from "@/lib/format";
import { formatDinars } from "@/lib/money";
import { systemApi, type Overview } from "@/services/api/admin";
import { canSell, canSupport, isOwner } from "@/types/user";
import { RemindDialog } from "./RemindDialog";

const JOB_NAMES: Record<string, string> = { "error-spikes": "Surveillance des erreurs", "auto-halt": "Arrêt d'une mauvaise version", "backup-watch": "Surveillance des copies", "server-copy": "Deuxième copie sur ce serveur", "daily-message": "Message du matin", "licence-reminders": "Rappels aux magasins", retention: "Nettoyage des vieilles données" };
const CHANNELS: Record<string, string> = { telegram: "Telegram", email: "E-mail", webhook: "Webhook", sms: "SMS" };
const channelNames = (names: string[]) => names.map((n) => CHANNELS[n] ?? n).join(", ");
const STALE_HOURS = 36;
const LOW_DISK_GB = 5;

function Figure({ to, label, value, alert }: { to: string; label: string; value: number | string | undefined; alert?: boolean }) {
  return (
    <Link to={to} className="rounded-lg border bg-card p-4 hover:border-foreground/40">
      <div className={`text-2xl font-semibold ${alert && value ? "text-destructive" : ""}`}>{value ?? "..."}</div>
      <div className="text-sm text-muted-foreground">{label}</div>
    </Link>
  );
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return <section className="space-y-2"><h2 className="font-semibold">{title}</h2>{children}</section>;
}

/** Proves that a real alert would arrive. */
function TestAlert() {
  const test = useMutation({ mutationFn: systemApi.testAlert, onSuccess: ({ delivered, failed }) => {
    if (delivered.length) toast.success(`Message envoyé par ${channelNames(delivered)}. Regardez s'il est arrivé.`);
    if (failed.length) toast.error(`Rien n'est parti par ${channelNames(failed)} : vérifiez deploy/api.env.`);
  } });
  return <Button size="sm" variant="outline" disabled={test.isPending} onClick={() => test.mutate()}>{test.isPending ? "Un instant..." : "Envoyer un essai"}</Button>;
}

function ServerState() {
  const { user } = useAuth();
  const { data } = useQuery({ queryKey: ["health"], queryFn: systemApi.health, refetchInterval: 60_000 });
  if (!data) return null;
  const b = data.backups;
  const isStale = !b.configured || (b.age_hours ?? Infinity) > STALE_HOURS || b.last_attempt_ok === false;
  const lines: [string, ReactNode, boolean][] = [
    ["Copie de la base", b.configured && b.age_hours !== undefined ? `${plural(b.count ?? 0, "copie")}, la dernière il y a ${Math.round(b.age_hours)} h` : "Aucune copie", isStale],
    ["Alertes", <>{channelNames(data.alert_channels) || "Personne n'est prévenu : aucun canal réglé"}{isOwner(user?.role) && data.alert_channels.length > 0 && <TestAlert />}</>, data.alert_channels.length === 0],
    ...(data.free_disk_gb === null ? [] : [["Place libre sur le disque", `${formatNumber(data.free_disk_gb)} Go`, data.free_disk_gb < LOW_DISK_GB] as [string, ReactNode, boolean]]),
    ...data.jobs.map((j): [string, ReactNode, boolean] => [JOB_NAMES[j.name] ?? j.name, j.last_status === "error" ? j.last_error : `Passé ${formatMoment(j.last_finished_at, "jamais")}`, j.last_status === "error"]),
  ];
  return (
    <Section title="Le serveur">
      <dl className="divide-y rounded-lg border bg-card text-sm">
        {lines.map(([name, value, isBad]) => <div key={name} className="flex flex-wrap items-center justify-between gap-2 px-3 py-2"><dt>{name}</dt><dd className="flex items-center gap-2 text-muted-foreground">{value}{isBad && <Badge variant="destructive">À voir</Badge>}</dd></div>)}
      </dl>
    </Section>
  );
}

/** What is going on, and who to call today. */
export default function DashboardOverviewPage() {
  const { user } = useAuth();
  const query = useQuery({ queryKey: ["overview"], queryFn: systemApi.overview, refetchInterval: 60_000 });
  const [reminded, setReminded] = useState<Overview["ending"][number] | null>(null);
  const data = query.data;
  return (
    <div className="space-y-6">
      <PageHeader title="Accueil" />
      <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
        <Figure to="/customers" label="Clients" value={data?.customers} />
        <Figure to="/licenses" label="Licences actives" value={data?.licenses} />
        <Figure to="/licenses?state=stopped" label="Licences suspendues" value={data?.suspended} />
        {canSell(user?.role) && <Figure to="/licenses?state=unpaid" label="À encaisser" value={data && formatDinars(data.owed_centimes)} />}
        <Figure to="/devices" label="PC activés" value={data?.devices} />
        <Figure to={canSupport(user?.role) ? "/errors" : "/"} label="Erreurs ouvertes" value={data?.open_errors} alert />
        <Figure to="/shops?attention=1" label="PC sans sauvegarde en ligne depuis 7 jours" value={data?.without_backup} alert />
      </div>
      <Section title="À renouveler dans les 30 jours">
        <RecordTable query={query} rows={data?.ending} rowKey={(l) => l.license_id} empty="Aucune licence ne se termine bientôt." columns={[
          { title: "Client", cell: (l) => <Link className="underline" to={`/shops/${l.customer_id}`}>{l.business_name}</Link> },
          { title: "Contact", cell: (l) => l.contact || "-" },
          { title: "Formule", cell: (l) => l.plan_name },
          { title: "Fin", cell: (l) => <>{formatDate(l.expires_at)} {daysUntil(l.expires_at) <= 0 ? <Badge variant="destructive">Terminée</Badge> : <span className="text-muted-foreground">({daysUntil(l.expires_at)} j)</span>}</> },
          { title: "", className: "text-right", cell: (l) => <Button size="sm" variant="outline" onClick={() => setReminded(l)}>Prévenir</Button> },
        ]} />
      </Section>
      <Section title="PC sans nouvelles depuis 14 jours">
        <RecordTable query={query} rows={data?.silent} rowKey={(d) => d.device_id} empty="Tous les PC ont donné de leurs nouvelles." columns={[
          { title: "Client", cell: (d) => d.business_name },
          { title: "Contact", cell: (d) => d.contact || "-" },
          { title: "Vu", cell: (d) => formatMoment(d.last_seen) },
        ]} />
      </Section>
      {data && Object.keys(data.versions).length > 0 && (
        <Section title="Versions installées">
          <p className="text-sm">{Object.entries(data.versions).map(([v, n]) => `${v || "inconnue"} : ${n} PC`).join("   ·   ")}</p>
        </Section>
      )}
      {canSupport(user?.role) && <ServerState />}
      {reminded && <RemindDialog licence={reminded} onClose={() => setReminded(null)} />}
    </div>
  );
}
