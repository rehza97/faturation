import { apiClient } from "./client";

export interface Device { device_id: string; license_id: string; installation_id: string; public_identity: string; status: string; last_seen: string | null; revoked_at: string | null }

export const devicesApi = {
  list: async () => (await apiClient.get<{ items: Device[] }>("/admin/devices")).data.items,
  revoke: async (id: string) => (await apiClient.post(`/admin/devices/${id}/revoke`)).data,
};
