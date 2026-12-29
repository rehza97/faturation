import { InfoDialog } from "@/components/shared/InfoDialog";
import { ShareMessage } from "@/components/shared/ShareMessage";
import { Button } from "@/components/ui/button";
import { copyText } from "@/lib/copyText";

export interface ShownKey { key: string; message: string; customerId: string; customer: string; contact: string; isReplacement: boolean; paymentId?: string | null }

/** The only moment the key can be read. */
export function KeyDialog({ shown, onClose }: { shown: ShownKey; onClose: () => void }) {
  return (
    <InfoDialog title={`Clé d'activation de ${shown.customer}`} close="C'est noté" onClose={onClose}
      description={`Envoyez-la maintenant : elle ne sera plus jamais affichée.${shown.isReplacement ? " L'ancienne clé ne marche plus ; les PC déjà activés continuent." : ""}`}>
      <button type="button" title="Copier la clé" className="block w-full rounded-md bg-muted p-3 text-center font-mono text-xl font-semibold tracking-wide break-words hover:bg-accent" onClick={() => copyText(shown.key, "Clé copiée.")}>{shown.key}</button>
      <ShareMessage customerId={shown.customerId} contact={shown.contact} subject="Votre clé d'activation" message={shown.message} />
      {shown.paymentId && <Button size="sm" variant="outline" asChild><a target="_blank" rel="noreferrer" href={`/receipts/${shown.paymentId}`}>Voir le reçu du paiement</a></Button>}
    </InfoDialog>
  );
}
