import { apiClient } from "./client";

export interface License { license_id: string; customer_id: string; plan_id: string | null; seat_limit: number; plan_name: string; expiry_mode: string; offline_grace_days: number; seats_used: number; status: string; issued_at: string; expires_at: string | null; entitlement_version: number }

export const licensesApi = {
  list: async () => (await apiClient.get<{ items: License[] }>("/admin/licenses")).data.items,
  /** Returns the licence plus its activation key. The key is shown by the server exactly once. */
  create: async (customer_id: string, plan_id: string) => (await apiClient.post<License & { activation_key: string }>("/admin/licenses", { customer_id, plan_id })).data,
  setStatus: async (id: string, status: "active" | "suspended" | "revoked") => (await apiClient.patch<License>(`/admin/licenses/${id}`, { status })).data,
  renew: async (id: string) => (await apiClient.post<License>(`/admin/licenses/${id}/renew`)).data,
  /** Owner only. Brings the licence to its plan's CURRENT terms; returns what changed. Plain plan edits never do this. */
  applyPlanTerms: async (id: string) => (await apiClient.post<License & { changes: Record<string, [unknown, unknown]> }>(`/admin/licenses/${id}/apply-plan-terms`)).data,
  rotateSecret: async (id: string) => (await apiClient.post<{ activation_key: string }>(`/admin/licenses/${id}/rotate-secret`)).data,
};
