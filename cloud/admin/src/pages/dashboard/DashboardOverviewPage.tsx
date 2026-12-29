import { useState } from "react";
import { Link } from "react-router-dom";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { RowActions } from "@/components/shared/RowActions";
import { Section } from "@/components/shared/Section";
import { Badge } from "@/components/ui/badge";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { useToday } from "@/hooks/useToday";
import { daysUntil, formatDate, formatMoment, formatToday, plural } from "@/lib/format";
import { formatDinars } from "@/lib/money";
import { PaymentDialog } from "@/pages/payments/PaymentDialog";
import { ShopState } from "@/pages/shops/ShopState";
import type { Overview } from "@/services/api/admin";
import { owed, type License } from "@/services/api/licenses";
import { canSell, canSupport } from "@/types/user";
import { Facts } from "./Facts";
import { FirstSteps } from "./FirstSteps";
import { RemindDialog } from "./RemindDialog";
import { ServerState } from "./ServerState";

function ShopLink({ id, name, contact }: { id: string; name: string; contact: string }) {
  return <><Link className="font-semibold underline" to={`/shops/${id}`}>{name}</Link><div className="text-[0.8125rem] font-normal text-muted-foreground">{contact}</div></>;
}
const More = ({ to }: { to: string }) => <Link to={to} className="text-primary underline underline-offset-3">Tout voir</Link>;

function TimeLeft({ end }: { end: string }) {
  const days = daysUntil(end);
  return <>{formatDate(end)} {days <= 0 ? <Badge variant="destructive">Terminée</Badge> : <span className="text-muted-foreground">dans {plural(days, "jour")}</span>}</>;
}

/** Who to call today and why; the figures of the business stand beside it. */
export default function DashboardOverviewPage() {
  const { user } = useAuth();
  const { overview, unpaid, shops } = useToday();
  const [reminded, setReminded] = useState<Overview["ending"][number] | null>(null);
  const [paying, setPaying] = useState<License | null>(null);
  const data = overview.data;
  const sells = canSell(user?.role), helps = canSupport(user?.role);
  const ending = data?.ending.length ?? 0, toCollect = sells ? unpaid.data?.total ?? 0 : 0, toCall = shops.data?.total ?? 0;
  const isKnown = !!data && !!unpaid.data && !!shops.data;
  const isNew = isKnown && sells && data.licenses + data.suspended === 0 && ending === 0;
  const work = [ending > 0 && `${plural(ending, "licence")} à renouveler`, toCollect > 0 && data && `${formatDinars(data.owed_centimes)} à encaisser`, toCall > 0 && `${plural(toCall, "magasin")} à appeler`].filter(Boolean);

  return (
    <div className="space-y-6">
      <PageHeader title={formatToday()} description={!isKnown || isNew ? undefined : work.length ? `${work.join(", ")}.` : "Rien ne vous attend. Tous les magasins vont bien."} />
      <div className="grid items-start gap-8 xl:grid-cols-[minmax(0,1fr)_20rem]">
        <div className="min-w-0 space-y-8">
          {isNew ? <FirstSteps customers={data.customers} /> : (
            <>
              <Section title="À renouveler" count={ending}>
                <RecordTable query={overview} rows={data?.ending} rowKey={(l) => l.license_id} empty="Aucune licence ne se termine dans les 30 jours." columns={[
                  { title: "Magasin", cell: (l) => <ShopLink id={l.customer_id} name={l.business_name} contact={l.contact} /> },
                  { title: "Formule", cell: (l) => l.plan_name },
                  { title: "Fin", cell: (l) => <TimeLeft end={l.expires_at} /> },
                  { title: "", className: "text-right", cell: (l) => <RowActions of={l.business_name} main={{ label: "Prévenir", onClick: () => setReminded(l) }} /> },
                ]} />
              </Section>
              {sells && (
                <Section title="À encaisser" count={toCollect} action={toCollect > 0 && <More to="/licenses?state=unpaid" />}>
                  <RecordTable query={unpaid} rows={unpaid.data?.items} rowKey={(l) => l.license_id} empty="Tout est payé." columns={[
                    { title: "Magasin", cell: (l) => <ShopLink id={l.customer_id} name={l.customer_name} contact={l.customer_contact} /> },
                    { title: "Vendue le", cell: (l) => formatDate(l.issued_at) },
                    { title: "Reste", cell: (l) => <><strong>{formatDinars(owed(l))}</strong> <span className="text-muted-foreground">sur {formatDinars(l.billed_centimes)}</span></> },
                    { title: "", className: "text-right", cell: (l) => <RowActions of={l.customer_name} main={{ label: "Encaisser", onClick: () => setPaying(l) }} /> },
                  ]} />
                </Section>
              )}
              <Section title="À appeler" count={toCall} action={toCall > 0 && <More to="/shops?attention=1" />}>
                <RecordTable query={shops} rows={shops.data?.items} rowKey={(s) => s.customer_id} empty="Tous les magasins en service vont bien." columns={[
                  { title: "Magasin", cell: (s) => <ShopLink id={s.customer_id} name={s.business_name} contact={s.contact} /> },
                  { title: "Vu", cell: (s) => formatMoment(s.last_seen) },
                  { title: "Pourquoi", cell: (s) => <ShopState shop={s} /> },
                ]} />
              </Section>
            </>
          )}
        </div>
        <aside className="grid gap-8 md:grid-cols-2 xl:grid-cols-1">
          {data && (
            <Section title="En ce moment">
              <Facts facts={[
                { name: "Clients", value: data.customers, to: "/customers" },
                { name: "Licences actives", value: data.licenses, to: "/licenses" },
                { name: "Licences suspendues", value: data.suspended, to: "/licenses?state=stopped" },
                { name: "PC activés", value: data.devices, to: "/devices" },
                ...(helps ? [{ name: "Erreurs à traiter", value: data.open_errors, to: "/errors" }] : []),
                ...Object.entries(data.versions).map(([version, pcs]) => ({ name: version ? `Version ${version}` : "Version inconnue", value: `${pcs} PC` })),
              ]} />
            </Section>
          )}
          {helps && <ServerState />}
        </aside>
      </div>
      {reminded && <RemindDialog licence={reminded} onClose={() => setReminded(null)} />}
      {paying && <PaymentDialog license={paying} onClose={() => setPaying(null)} />}
    </div>
  );
}
