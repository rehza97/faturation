import type { ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link, useParams } from "react-router-dom";
import { PageHeader } from "@/components/shared/PageHeader";
import { Button } from "@/components/ui/button";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { errorText } from "@/lib/errorText";
import { BackupList } from "@/pages/backups/BackupList";
import { DeviceList } from "@/pages/devices/DeviceList";
import { ErrorList } from "@/pages/errors/ErrorList";
import { LicenseList } from "@/pages/licenses/LicenseList";
import { PaymentList } from "@/pages/payments/PaymentList";
import { customersApi } from "@/services/api/customers";
import { canSell, canSupport } from "@/types/user";

function Section({ title, children }: { title: string; children: ReactNode }) {
  return <section className="space-y-2"><h2 className="font-semibold">{title}</h2>{children}</section>;
}

/** Everything about one shop on one page: what to have open while its owner is on the telephone. */
export default function ShopPage() {
  const { id = "" } = useParams();
  const { user } = useAuth();
  const { data: shop, error } = useQuery({ queryKey: ["customers", id], queryFn: () => customersApi.get(id) });
  if (error) return <p role="alert">{errorText(error)}</p>;
  if (!shop) return <p className="text-muted-foreground">Chargement...</p>;
  return (
    <div className="space-y-6">
      <PageHeader title={shop.business_name} description={[shop.city, shop.contact].filter(Boolean).join(", ")} breadcrumbs={[{ label: "Clients", href: "/customers" }, { label: shop.business_name }]}
        actions={canSell(user?.role) && <Button asChild><Link to={`/licenses?sell=${id}`}>Vendre une licence</Link></Button>} />
      {shop.note && <p className="rounded-md bg-muted p-3 text-sm whitespace-pre-line">{shop.note}</p>}
      <Section title="Licences"><LicenseList customerId={id} /></Section>
      <Section title="PC"><DeviceList customerId={id} /></Section>
      {canSell(user?.role) && <Section title="Paiements"><PaymentList customerId={id} /></Section>}
      {canSupport(user?.role) && <Section title="Sauvegardes en ligne"><BackupList customerId={id} /></Section>}
      {canSupport(user?.role) && <Section title="Erreurs à traiter"><ErrorList customerId={id} status="open" /></Section>}
    </div>
  );
}
