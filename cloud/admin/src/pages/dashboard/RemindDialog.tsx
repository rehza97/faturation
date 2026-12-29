import { InfoDialog } from "@/components/shared/InfoDialog";
import { ShareMessage } from "@/components/shared/ShareMessage";
import { daysUntil, formatDate } from "@/lib/format";
import type { Overview } from "@/services/api/admin";

/** Tells a shop, by the way it reads best, that its licence ends. */
export function RemindDialog({ licence: l, onClose }: { licence: Overview["ending"][number]; onClose: () => void }) {
  const end = formatDate(l.expires_at);
  const message = `Bonjour,\nLa licence du programme Facturation & Caisse de ${l.business_name} ${daysUntil(l.expires_at) <= 0 ? `est finie depuis le ${end}` : `se termine le ${end}`}. Répondez à ce message pour la renouveler. Vos données restent sur votre PC dans tous les cas.`;
  return <InfoDialog title={`Prévenir ${l.business_name}`} onClose={onClose}><ShareMessage customerId={l.customer_id} contact={l.contact} subject="Votre licence" message={message} /></InfoDialog>;
}
