import { useQuery } from "@tanstack/react-query";
import { PageHeader } from "@/components/shared/PageHeader";
import { Badge } from "@/components/ui/badge";
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card";
import { systemApi } from "@/services/api/admin";

export default function DashboardOverviewPage() {
  const { data } = useQuery({ queryKey: ["health"], queryFn: systemApi.health, refetchInterval: 30_000 });
  const b = data?.backups;
  const stale = b?.configured && ((b.age_hours ?? Infinity) > 36 || b.last_attempt_ok === false);
  return (
    <div className="space-y-4">
      <PageHeader title="System health" description="Backups, scheduled jobs and alert channels." />
      <div className="grid gap-4 md:grid-cols-3">
        <Card><CardHeader><CardTitle>Database backups</CardTitle></CardHeader><CardContent className="text-sm">
          {!b?.configured ? "Sidecar not mounted" : <>{b.count} dumps, newest {b.age_hours?.toFixed(1)}h ago {stale && <Badge variant="destructive">stale</Badge>}</>}
        </CardContent></Card>
        <Card><CardHeader><CardTitle>Alert channels</CardTitle></CardHeader><CardContent className="text-sm">{data?.alert_channels.join(", ") || <Badge variant="destructive">none configured</Badge>}</CardContent></Card>
        <Card><CardHeader><CardTitle>Environment</CardTitle></CardHeader><CardContent className="text-sm">{data?.environment}</CardContent></Card>
      </div>
      <Card><CardHeader><CardTitle>Scheduled jobs</CardTitle></CardHeader><CardContent className="space-y-1 text-sm">
        {data?.jobs.map((j) => <div key={j.name} className="flex justify-between"><span>{j.name}</span><span>{j.last_status === "error" ? <Badge variant="destructive" title={j.last_error}>error</Badge> : j.last_status}</span></div>)}
      </CardContent></Card>
    </div>
  );
}
