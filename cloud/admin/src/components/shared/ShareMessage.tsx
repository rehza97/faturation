import { useMutation, useQuery } from "@tanstack/react-query";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { emailIn, whatsAppNumber } from "@/lib/contact";
import { copyText } from "@/lib/copyText";
import { systemApi } from "@/services/api/admin";
import { customersApi } from "@/services/api/customers";

interface Props { customerId: string; contact: string; subject: string; message: string }

/** A message for a customer, with every way to send it: WhatsApp, e-mail, or copy it anywhere else. */
export function ShareMessage({ customerId, contact, subject, message }: Props) {
  const options = useQuery({ queryKey: ["options"], queryFn: systemApi.options, staleTime: Infinity });
  const send = useMutation({ mutationFn: () => customersApi.email(customerId, subject, message), onSuccess: (to) => { toast.success(`Envoyé à ${to}.`); } });
  const phone = whatsAppNumber(contact), email = emailIn(contact);
  return (
    <div className="space-y-2 text-sm">
      <div className="text-muted-foreground">Message pour le client :</div>
      <pre className="rounded-md border p-3 font-sans whitespace-pre-wrap [overflow-wrap:anywhere]">{message}</pre>
      <div className="flex flex-wrap gap-2">
        <Button size="sm" asChild><a target="_blank" rel="noreferrer" href={`https://wa.me/${phone ?? ""}?text=${encodeURIComponent(message)}`}>WhatsApp{!phone && " (choisir le contact)"}</a></Button>
        {email && options.data?.can_email && <Button type="button" size="sm" variant="outline" disabled={send.isPending || send.isSuccess} onClick={() => send.mutate()}>{send.isPending ? "Un instant..." : send.isSuccess ? "E-mail envoyé" : `E-mail à ${email}`}</Button>}
        {email && options.data && !options.data.can_email && <Button size="sm" variant="outline" asChild><a href={`mailto:${email}?subject=${encodeURIComponent(subject)}&body=${encodeURIComponent(message)}`}>E-mail à {email}</a></Button>}
        <Button type="button" size="sm" variant="outline" onClick={() => copyText(message, "Message copié.")}>Copier le message</Button>
      </div>
    </div>
  );
}
