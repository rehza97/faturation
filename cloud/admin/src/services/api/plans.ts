import { apiClient } from "./client";

export type ExpiryMode = "warn_only" | "block_selling" | "read_only";

/** What each expiry mode does on the PC (see docs/adr/0006-product-policies.md). */
export const EXPIRY_MODE_HELP: Record<ExpiryMode, string> = {
  warn_only: "Everything keeps working; a permanent banner asks to renew.",
  block_selling: "New sales are refused; debts, refunds, stock, closing the drawer, reports and backup still work.",
  read_only: "Nothing is written except closing a drawer, backup/restore and activation; viewing and exporting still work.",
};

export interface NewPlan { name: string; seats: number; term_months: number | null; expiry_mode: ExpiryMode; post_expiry_grace_days: number; offline_grace_days: number; updates_until_term_end: boolean }
export interface Plan extends NewPlan { plan_id: string; is_active: boolean }

export const plansApi = {
  list: async () => (await apiClient.get<{ items: Plan[] }>("/admin/plans")).data,
  create: async (plan: NewPlan) => (await apiClient.post<Plan>("/admin/plans", plan)).data,
  update: async (id: string, changes: Partial<Plan>) => (await apiClient.patch<Plan>(`/admin/plans/${id}`, changes)).data,
};
