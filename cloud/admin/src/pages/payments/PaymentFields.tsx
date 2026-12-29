import { Field, Select } from "@/components/shared/Field";
import { Input } from "@/components/ui/input";
import { toCentimes } from "@/lib/money";
import { PAYMENT_METHODS, type NewPayment, type PaymentMethod } from "@/services/api/payments";

export interface TypedPayment { amount: string; method: PaymentMethod; reference: string; paidOn: string }

const today = () => new Date().toLocaleDateString("en-CA"); // 2026-12-29, in the time of this PC
export const emptyPayment = (amount = ""): TypedPayment => ({ amount, method: "cash", reference: "", paidOn: today() });

/** The payment to send; null when nothing was paid, undefined when the amount is not valid. */
export function readPayment(typed: TypedPayment): NewPayment | null | undefined {
  if (!typed.amount.trim()) return null;
  const amount_centimes = toCentimes(typed.amount);
  if (amount_centimes === null || !typed.paidOn) return undefined;
  return amount_centimes === 0 ? null : { amount_centimes, method: typed.method, reference: typed.reference.trim(), paid_on: typed.paidOn };
}

/** Money received: how much, how and when. */
export function PaymentFields({ label, help, typed, onChange }: { label: string; help?: string; typed: TypedPayment; onChange: (typed: TypedPayment) => void }) {
  const set = (change: Partial<TypedPayment>) => onChange({ ...typed, ...change });
  const isWrong = readPayment(typed) === undefined;
  return (
    <>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label={label} help={isWrong ? "Montant ou date non valable." : help}><Input inputMode="decimal" aria-invalid={isWrong} value={typed.amount} onChange={(e) => set({ amount: e.target.value })} /></Field>
        <Field label="Moyen de paiement"><Select value={typed.method} onChange={(e) => set({ method: e.target.value as PaymentMethod })}>{Object.entries(PAYMENT_METHODS).map(([key, name]) => <option key={key} value={key}>{name}</option>)}</Select></Field>
      </div>
      <div className="grid gap-4 sm:grid-cols-2">
        <Field label="Reçu le"><Input type="date" max={today()} value={typed.paidOn} onChange={(e) => set({ paidOn: e.target.value })} /></Field>
        <Field label="Numéro du chèque ou de l'opération"><Input maxLength={120} value={typed.reference} onChange={(e) => set({ reference: e.target.value })} /></Field>
      </div>
    </>
  );
}
