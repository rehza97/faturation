import { useQuery } from "@tanstack/react-query";
import { Link, useParams } from "react-router-dom";
import { PageHeader } from "@/components/shared/PageHeader";
import { Section } from "@/components/shared/Section";
import { Button } from "@/components/ui/button";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { whatsAppNumber } from "@/lib/contact";
import { errorText } from "@/lib/errorText";
import { BackupList } from "@/pages/backups/BackupList";
import { DeviceList } from "@/pages/devices/DeviceList";
import { ErrorList } from "@/pages/errors/ErrorList";
import { LicenseList } from "@/pages/licenses/LicenseList";
import { PaymentList } from "@/pages/payments/PaymentList";
import { customersApi } from "@/services/api/customers";
import { canSell, canSupport } from "@/types/user";

/** Everything about one shop on one page: what to have open while its owner is on the telephone. */
export default function ShopPage() {
  const { id = "" } = useParams();
  const { user } = useAuth();
  const { data: shop, error } = useQuery({ queryKey: ["customers", id], queryFn: () => customersApi.get(id) });
  if (error) return <p role="alert">{errorText(error)}</p>;
  if (!shop) return <p className="text-muted-foreground">Chargement...</p>;
  const whatsApp = whatsAppNumber(shop.contact);
  return (
    <div className="space-y-8">
      <PageHeader title={shop.business_name} description={[shop.city, shop.contact].filter(Boolean).join(", ")} above={[{ label: "Clients", to: "/customers" }]}
        actions={
          <>
            {whatsApp && <Button variant="outline" asChild><a target="_blank" rel="noreferrer" href={`https://wa.me/${whatsApp}`}>WhatsApp</a></Button>}
            {whatsApp && <Button variant="outline" asChild><a href={`tel:+${whatsApp}`}>Appeler</a></Button>}
            {canSell(user?.role) && <Button asChild><Link to={`/licenses?sell=${id}`}>Vendre une licence</Link></Button>}
          </>
        } />
      {shop.note && <p className="max-w-[80ch] rounded-lg border bg-card px-4 py-3 text-sm whitespace-pre-line">{shop.note}</p>}
      <Section title="Licences"><LicenseList customerId={id} /></Section>
      <Section title="PC"><DeviceList customerId={id} /></Section>
      {canSell(user?.role) && <Section title="Paiements"><PaymentList customerId={id} /></Section>}
      {canSupport(user?.role) && <Section title="Sauvegardes en ligne"><BackupList customerId={id} /></Section>}
      {canSupport(user?.role) && <Section title="Erreurs à traiter"><ErrorList customerId={id} status="open" /></Section>}
    </div>
  );
}
