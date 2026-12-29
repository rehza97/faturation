import type { Role } from "@/types/user";
import { apiClient } from "./client";

export interface Account { id: string; email: string; name: string; role: Role; is_active: boolean; totp_enabled: boolean; created_at: string }

export const accountsApi = {
  list: async () => (await apiClient.get<{ items: Account[] }>("/admin/accounts")).data.items,
  create: async (body: { email: string; name: string; role: Role; password: string }) => (await apiClient.post<Account>("/admin/accounts", body)).data,
  update: async (id: string, changes: { name?: string; role?: Role; is_active?: boolean }) => (await apiClient.patch<Account>(`/admin/accounts/${id}`, changes)).data,
  resetPassword: async (id: string, password: string, remove_second_factor: boolean) => (await apiClient.post<Account>(`/admin/accounts/${id}/password`, { password, remove_second_factor })).data,
};
