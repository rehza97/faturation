import { apiClient } from "./client";

export type ExpiryMode = "warn_only" | "block_selling" | "read_only";

/** What each expiry mode does on the PC (see docs/adr/0006-product-policies.md). */
export const EXPIRY_MODES: Record<ExpiryMode, { name: string; help: string }> = {
  warn_only: { name: "Avertir seulement", help: "Tout continue ; un message demande de renouveler." },
  block_selling: { name: "Bloquer les ventes", help: "Plus de nouvelles ventes ni factures ; le reste fonctionne (crédits, retours, stock, clôture, sauvegarde)." },
  read_only: { name: "Consultation seule", help: "Plus rien ne s'enregistre, sauf la clôture de la caisse ; on peut toujours consulter, imprimer et sauvegarder." },
};

export interface PlanFields { name: string; seats: number; term_months: number | null; expiry_mode: ExpiryMode; post_expiry_grace_days: number; offline_grace_days: number; updates_until_term_end: boolean; price_centimes: number | null }
export interface Plan extends PlanFields { plan_id: string; is_active: boolean }

export const termName = (months: number | null) => (months ? `${months} mois` : "Sans fin");

export const plansApi = {
  list: async () => (await apiClient.get<{ items: Plan[] }>("/admin/plans")).data.items,
  create: async (plan: PlanFields) => (await apiClient.post<Plan>("/admin/plans", plan)).data,
  update: async (id: string, changes: Partial<Plan>) => (await apiClient.patch<Plan>(`/admin/plans/${id}`, changes)).data,
};
