import { toast } from "sonner";

const receiptPath = (paymentId: string) => `/receipts/${paymentId}`;

/** Says that something is done and, when money came in, offers its receipt. */
export function announceReceipt(done: string, paymentId: string | null) {
  toast.success(done, paymentId ? { duration: 15_000, action: { label: "Voir le reçu", onClick: () => window.open(receiptPath(paymentId), "_blank") } } : undefined);
}
