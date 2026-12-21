import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PageHeader } from "@/components/shared/PageHeader";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { EXPIRY_MODE_HELP, plansApi, type ExpiryMode, type NewPlan } from "@/services/api/plans";

const EMPTY: NewPlan = { name: "", seats: 1, term_months: 12, expiry_mode: "read_only", post_expiry_grace_days: 7, offline_grace_days: 14, updates_until_term_end: true };

/** Licence plans: the admin defines the types of licence; their values are signed into every entitlement. */
export default function PlansPage() {
  const qc = useQueryClient();
  const [form, setForm] = useState<NewPlan>(EMPTY);
  const [error, setError] = useState("");
  const { data } = useQuery({ queryKey: ["plans"], queryFn: plansApi.list });
  const refresh = () => qc.invalidateQueries({ queryKey: ["plans"] });
  const create = useMutation({
    mutationFn: () => plansApi.create(form),
    onSuccess: () => { setForm(EMPTY); setError(""); refresh(); },
    onError: () => setError("Could not create the plan (name already used, or a value is out of range)."),
  });
  const toggle = useMutation({ mutationFn: (p: { id: string; active: boolean }) => plansApi.update(p.id, { is_active: p.active }), onSuccess: refresh });
  const set = <K extends keyof NewPlan>(key: K, value: NewPlan[K]) => setForm((f) => ({ ...f, [key]: value }));
  const num = (v: string) => Number(v) || 0;

  return (
    <div className="space-y-4">
      <PageHeader title="Licence plans" description="Each plan sets seats, term, what happens at expiry, and how long a PC may stay offline." />

      <div className="grid gap-2 md:grid-cols-4 max-w-4xl">
        <Input placeholder="Plan name" value={form.name} onChange={(e) => set("name", e.target.value)} />
        <Input type="number" min={1} title="Seats (PCs)" placeholder="Seats" value={form.seats} onChange={(e) => set("seats", num(e.target.value))} />
        <Input type="number" min={1} title="Term in months (empty = perpetual)" placeholder="Months (empty = perpetual)" value={form.term_months ?? ""} onChange={(e) => set("term_months", e.target.value ? num(e.target.value) : null)} />
        <select className="h-9 rounded-md border bg-background px-2 text-sm" value={form.expiry_mode} onChange={(e) => set("expiry_mode", e.target.value as ExpiryMode)}>
          {(Object.keys(EXPIRY_MODE_HELP) as ExpiryMode[]).map((m) => <option key={m} value={m}>{m}</option>)}
        </select>
        <Input type="number" min={0} title="Days after the end date before the expiry mode applies" placeholder="Post-expiry grace (days)" value={form.post_expiry_grace_days} onChange={(e) => set("post_expiry_grace_days", num(e.target.value))} />
        <Input type="number" min={0} title="Days a PC may run without reaching the cloud" placeholder="Offline grace (days)" value={form.offline_grace_days} onChange={(e) => set("offline_grace_days", num(e.target.value))} />
        <label className="flex items-center gap-2 text-sm"><input type="checkbox" checked={form.updates_until_term_end} onChange={(e) => set("updates_until_term_end", e.target.checked)} />Updates only until term end</label>
        <Button onClick={() => create.mutate()} disabled={form.name.trim().length < 2}>Create plan</Button>
      </div>
      <p className="text-sm text-muted-foreground">{EXPIRY_MODE_HELP[form.expiry_mode]}</p>
      {error && <p className="text-sm text-destructive">{error}</p>}

      <Table>
        <TableHeader><TableRow><TableHead>Plan</TableHead><TableHead>Seats</TableHead><TableHead>Term</TableHead><TableHead>At expiry</TableHead><TableHead>Offline grace</TableHead><TableHead /></TableRow></TableHeader>
        <TableBody>
          {data?.items.map((p) => (
            <TableRow key={p.plan_id}>
              <TableCell>{p.name} {!p.is_active && <Badge variant="secondary">inactive</Badge>}</TableCell>
              <TableCell>{p.seats}</TableCell>
              <TableCell>{p.term_months ? `${p.term_months} months` : "perpetual"}</TableCell>
              <TableCell>{p.expiry_mode} (after {p.post_expiry_grace_days} d)</TableCell>
              <TableCell>{p.offline_grace_days} days</TableCell>
              <TableCell><Button size="sm" variant="outline" onClick={() => toggle.mutate({ id: p.plan_id, active: !p.is_active })}>{p.is_active ? "Deactivate" : "Activate"}</Button></TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  );
}
