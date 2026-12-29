import { apiClient, type Page } from "./client";

export interface Device { device_id: string; license_id: string; customer_id: string; customer_name: string; plan_name: string; license_status: string; installation_id: string; pc_name: string; label: string; last_backup_at: string | null; backup_is_off: boolean; app_version: string; status: string; activated_at: string; last_seen: string | null; revoked_at: string | null }

export const devicesApi = {
  list: async (params: object) => (await apiClient.get<Page<Device>>("/admin/devices", { params })).data,
  rename: async (id: string, label: string) => { await apiClient.patch(`/admin/devices/${id}`, { label }); },
  revoke: async (id: string) => (await apiClient.post(`/admin/devices/${id}/revoke`)).data,
};
