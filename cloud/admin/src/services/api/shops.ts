import { apiClient, type Page } from "./client";
import type { Customer } from "./customers";

export interface Shop extends Customer { pcs: number; last_seen: string; last_backup_at: string | null; app_version: string; problems: number; is_silent: boolean; is_unsaved: boolean; backup_is_off: boolean; is_suspended: boolean }

export const shopsApi = { list: async (params: object) => (await apiClient.get<Page<Shop>>("/admin/shops", { params })).data };
