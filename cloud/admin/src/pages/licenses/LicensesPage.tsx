import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PageHeader } from "@/components/shared/PageHeader";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { customersApi } from "@/services/api/customers";
import { licensesApi } from "@/services/api/licenses";
import { plansApi } from "@/services/api/plans";

/** Licences: create one from a plan, hand the activation key to the shop, renew, suspend. */
export default function LicensesPage() {
  const qc = useQueryClient();
  const [customerId, setCustomerId] = useState("");
  const [planId, setPlanId] = useState("");
  const [shownKey, setShownKey] = useState<{ key: string; note: string } | null>(null);
  const customers = useQuery({ queryKey: ["customers"], queryFn: customersApi.list });
  const plans = useQuery({ queryKey: ["plans"], queryFn: plansApi.list });
  const licenses = useQuery({ queryKey: ["licenses"], queryFn: licensesApi.list });
  const refresh = () => qc.invalidateQueries({ queryKey: ["licenses"] });
  const create = useMutation({ mutationFn: () => licensesApi.create(customerId, planId), onSuccess: (l) => { setShownKey({ key: l.activation_key, note: "New licence" }); refresh(); } });
  const act = useMutation({ mutationFn: (f: () => Promise<unknown>) => f(), onSuccess: refresh });
  const rotate = useMutation({ mutationFn: (id: string) => licensesApi.rotateSecret(id), onSuccess: (r) => setShownKey({ key: r.activation_key, note: "New key (the old one no longer works)" }) });
  const customerName = (id: string) => customers.data?.find((c) => c.customer_id === id)?.business_name ?? id.slice(0, 8);
  const planName = (id: string | null) => plans.data?.items.find((p) => p.plan_id === id)?.name ?? "-";

  return (
    <div className="space-y-4">
      <PageHeader title="Licenses" description="One licence per customer and plan. Activation keys are shown once." />
      <div className="flex gap-2 max-w-3xl">
        <select className="h-9 flex-1 rounded-md border bg-background px-2 text-sm" value={customerId} onChange={(e) => setCustomerId(e.target.value)}>
          <option value="">Customer…</option>{customers.data?.map((c) => <option key={c.customer_id} value={c.customer_id}>{c.business_name}</option>)}
        </select>
        <select className="h-9 flex-1 rounded-md border bg-background px-2 text-sm" value={planId} onChange={(e) => setPlanId(e.target.value)}>
          <option value="">Plan…</option>{plans.data?.items.filter((p) => p.is_active).map((p) => <option key={p.plan_id} value={p.plan_id}>{p.name} ({p.seats} seats)</option>)}
        </select>
        <Button onClick={() => create.mutate()} disabled={!customerId || !planId}>Create licence</Button>
      </div>

      {shownKey && (
        <div className="rounded-md border border-amber-500 p-3 text-sm space-y-2 max-w-3xl">
          <div className="font-medium">{shownKey.note} - copy this activation key now. It cannot be shown again.</div>
          <code className="block break-all rounded bg-muted p-2">{shownKey.key}</code>
          <div className="flex gap-2"><Button size="sm" onClick={() => navigator.clipboard.writeText(shownKey.key)}>Copy</Button><Button size="sm" variant="outline" onClick={() => setShownKey(null)}>I have saved it</Button></div>
        </div>
      )}

      <Table>
        <TableHeader><TableRow><TableHead>Customer</TableHead><TableHead>Plan</TableHead><TableHead>Seats</TableHead><TableHead>Expires</TableHead><TableHead>Status</TableHead><TableHead /></TableRow></TableHeader>
        <TableBody>
          {licenses.data?.map((l) => (
            <TableRow key={l.license_id}>
              <TableCell>{customerName(l.customer_id)}</TableCell>
              <TableCell>{planName(l.plan_id)}</TableCell>
              <TableCell>{l.seats_used} / {l.seat_limit}</TableCell>
              <TableCell>{l.expires_at ? new Date(l.expires_at).toLocaleDateString() : "perpetual"}</TableCell>
              <TableCell><Badge variant={l.status === "active" ? "default" : "destructive"}>{l.status}</Badge></TableCell>
              <TableCell className="space-x-1">
                {l.expires_at && <Button size="sm" variant="outline" onClick={() => act.mutate(() => licensesApi.renew(l.license_id))}>Renew</Button>}
                <Button size="sm" variant="outline" title="Give this licence the plan's current terms (the sold end date is kept)"
                  onClick={() => window.confirm("Apply the plan's CURRENT terms to this licence? PCs will see the change at their next check.") && act.mutate(() => licensesApi.applyPlanTerms(l.license_id))}>Apply plan terms</Button>
                <Button size="sm" variant="outline" onClick={() => rotate.mutate(l.license_id)}>New key</Button>
                {l.status === "active"
                  ? <Button size="sm" variant="destructive" onClick={() => act.mutate(() => licensesApi.setStatus(l.license_id, "suspended"))}>Suspend</Button>
                  : <Button size="sm" onClick={() => act.mutate(() => licensesApi.setStatus(l.license_id, "active"))}>Reactivate</Button>}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  );
}
