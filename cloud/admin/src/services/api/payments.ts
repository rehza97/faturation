import { apiClient, type Page } from "./client";

export const PAYMENT_METHODS = { cash: "Espèces", ccp: "CCP", baridimob: "BaridiMob", transfer: "Virement", cheque: "Chèque", other: "Autre" } as const;
export type PaymentMethod = keyof typeof PAYMENT_METHODS;
export interface NewPayment { amount_centimes: number; method: PaymentMethod; reference: string; paid_on?: string }
export interface Payment { payment_id: string; license_id: string; customer_id: string; customer_name: string; customer_city: string; plan_name: string; license_expires_at: string | null; receipt_number: string; amount_centimes: number; method: PaymentMethod; reference: string; paid_on: string; recorded_by: string; recorded_at: string; cancelled_at: string | null; cancel_reason: string }

export const paymentsApi = {
  list: async (params: object) => (await apiClient.get<Page<Payment> & { sum_centimes: number }>("/admin/payments", { params })).data,
  get: async (id: string) => (await apiClient.get<Payment>(`/admin/payments/${id}`)).data,
  add: async (license_id: string, payment: NewPayment) => (await apiClient.post<Payment>(`/admin/licenses/${license_id}/payments`, payment)).data,
  /** It stays in the list with its reason; the receipt number is never used again. */
  cancel: async (id: string, reason: string) => (await apiClient.post<Payment>(`/admin/payments/${id}/cancel`, { reason })).data,
};
