import { apiClient, type Page } from "./client";

export interface ShopBackup { backup_id: string; customer_id: string; customer_name: string; customer_contact: string; pc_name: string; shop_name: string; made_at: string; received_at: string; size: number; damaged_at: string | null }
export interface RestoreLink { link_id: string; customer_id: string; customer_name: string; backup_made_at: string; created_by: string; created_at: string; expires_at: string; cancelled_at: string | null; downloads: number; last_download_at: string | null; is_open: boolean }

export const backupsApi = {
  list: async (params: object) => (await apiClient.get<Page<ShopBackup> & { used_bytes: number }>("/admin/backups", { params })).data,
  /** The message holds the secret address; the server shows it only this once. */
  prepareRestore: async (id: string) => (await apiClient.post<{ message: string }>(`/admin/backups/${id}/restore-link`)).data.message,
};
export const restoresApi = {
  list: async (params: object) => (await apiClient.get<Page<RestoreLink>>("/admin/restores", { params })).data,
  cancel: async (id: string) => { await apiClient.post(`/admin/restores/${id}/cancel`); },
};
