import type { ReactNode } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { toast } from "sonner";
import { Section } from "@/components/shared/Section";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { formatMoment, formatNumber, plural } from "@/lib/format";
import { systemApi } from "@/services/api/admin";
import { isOwner } from "@/types/user";
import { Facts, type Fact } from "./Facts";

const JOB_NAMES: Record<string, string> = { "error-spikes": "Surveillance des erreurs", "auto-halt": "Arrêt d'une mauvaise version", "backup-watch": "Surveillance des copies", "server-copy": "Deuxième copie sur ce serveur", "daily-message": "Message du matin", "licence-reminders": "Rappels aux magasins", retention: "Nettoyage des vieilles données" };
const CHANNELS: Record<string, string> = { telegram: "Telegram", email: "E-mail", webhook: "Webhook", sms: "SMS" };
const channelNames = (names: string[]) => names.map((n) => CHANNELS[n] ?? n).join(", ");
const STALE_HOURS = 36;
const LOW_DISK_GB = 5;

/** Proves that a real alert would arrive. */
function TestAlert() {
  const test = useMutation({ mutationFn: systemApi.testAlert, onSuccess: ({ delivered, failed }) => {
    if (delivered.length) toast.success(`Message envoyé par ${channelNames(delivered)}. Regardez s'il est arrivé.`);
    if (failed.length) toast.error(`Rien n'est parti par ${channelNames(failed)} : vérifiez deploy/api.env.`);
  } });
  return <Button size="sm" variant="outline" disabled={test.isPending} onClick={() => test.mutate()}>{test.isPending ? "Un instant..." : "Essayer les alertes"}</Button>;
}

/** Whether the server saves itself, warns somebody, and does its own work. What goes well stays folded. */
export function ServerState() {
  const { user } = useAuth();
  const { data } = useQuery({ queryKey: ["health"], queryFn: systemApi.health, refetchInterval: 60_000 });
  if (!data) return null;
  const b = data.backups;
  const toSee = (isBad: boolean, value: ReactNode) => (isBad ? <>{value} <Badge variant="warning">À voir</Badge></> : value);
  const isStale = !b.configured || (b.age_hours ?? Infinity) > STALE_HOURS || b.last_attempt_ok === false;
  const facts: Fact[] = [
    { name: "Copie de la base", value: toSee(isStale, b.configured && b.age_hours !== undefined ? `${plural(b.count ?? 0, "copie")}, il y a ${Math.round(b.age_hours)} h` : "Aucune copie") },
    { name: "Alertes", value: toSee(data.alert_channels.length === 0, channelNames(data.alert_channels) || "Personne n'est prévenu") },
    ...(data.free_disk_gb === null ? [] : [{ name: "Place libre", value: toSee(data.free_disk_gb < LOW_DISK_GB, `${formatNumber(data.free_disk_gb)} Go`) }]),
  ];
  const jobs = data.jobs.map((j) => ({ name: JOB_NAMES[j.name] ?? j.name, value: j.last_status === "error" ? toSee(true, j.last_error) : formatMoment(j.last_finished_at, "jamais") }));
  const failed = data.jobs.filter((j) => j.last_status === "error").length;
  return (
    <Section title="Le serveur" action={isOwner(user?.role) && data.alert_channels.length > 0 && <TestAlert />}>
      <Facts facts={facts}>
        {jobs.length > 0 && (
          <details open={failed > 0} className="border-t px-4 py-2.5 text-sm">
            <summary className="text-muted-foreground">{failed ? `${plural(failed, "tâche")} en échec` : "Tâches automatiques : tout est passé"}</summary>
            <dl className="mt-2 space-y-1.5">{jobs.map((j) => <div key={j.name} className="flex flex-wrap justify-between gap-x-3"><dt>{j.name}</dt><dd className="text-muted-foreground tabular-nums">{j.value}</dd></div>)}</dl>
          </details>
        )}
      </Facts>
    </Section>
  );
}
