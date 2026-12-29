import { apiClient, type Page } from "./client";
import type { NewPayment } from "./payments";
import type { ExpiryMode } from "./plans";

export type LicenseStatus = "active" | "suspended" | "revoked";
export interface License { license_id: string; customer_id: string; customer_name: string; customer_contact: string; plan_id: string | null; plan_name: string; seat_limit: number; seats_used: number; term_months: number | null; expiry_mode: ExpiryMode; offline_grace_days: number; post_expiry_grace_days: number; status: LicenseStatus; issued_at: string; expires_at: string | null; note: string; billed_centimes: number; paid_centimes: number }
/** Returned exactly once: the server keeps no key. */
export interface NewKey { activation_key: string; message: string }
export interface Price { price_centimes: number; payment?: NewPayment }

export const owed = (l: License) => l.billed_centimes - l.paid_centimes;

const at = (id: string) => `/admin/licenses/${id}`;

export const licensesApi = {
  list: async (params: object) => (await apiClient.get<Page<License>>("/admin/licenses", { params })).data,
  create: async (customer_id: string, plan_id: string, price: Price) => (await apiClient.post<License & NewKey & { payment_id: string | null }>("/admin/licenses", { customer_id, plan_id, ...price })).data,
  update: async (id: string, changes: { status?: LicenseStatus; expires_at?: string; note?: string; billed_centimes?: number }) => (await apiClient.patch<License>(at(id), changes)).data,
  renew: async (id: string, months: number, price: Price) => (await apiClient.post<License & { payment_id: string | null }>(`${at(id)}/renew`, { months, ...price })).data,
  /** Owner only. Brings the licence to its plan's CURRENT terms; returns what changed. Plain plan edits never do this. */
  applyPlanTerms: async (id: string) => (await apiClient.post<License & { changes: Record<string, [unknown, unknown]> }>(`${at(id)}/apply-plan-terms`)).data,
  newKey: async (id: string) => (await apiClient.post<NewKey>(`${at(id)}/rotate-secret`)).data,
};
