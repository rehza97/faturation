import { apiClient } from "./client";

export interface Page<T> { total: number; items: T[] }
export interface ErrorIssue { fingerprint: string; kind: string; title: string; status: string; count: number; last_seen: string; last_version: string; regressed: boolean; affected_installs: number }
export interface Release { version: string; status: string; rollout_percent: number; is_security: boolean; is_mandatory: boolean; rpc_version: number; released_at: string | null; halted_at: string | null; halt_reason: string; files: { name: string; size: number; sha256: string }[] }
export interface LoginRow { at: string; email: string; ip: string; success: boolean; reason: string }
export interface AuditRow { id: string; actor: string; action: string; target_type: string; target_id: string; at: string }
export interface Health { backups: { configured: boolean; age_hours?: number; count?: number; last_attempt_ok?: boolean }; alert_channels: string[]; jobs: { name: string; every_seconds: number; last_status: string; last_finished_at: string | null; last_error: string }[]; environment: string }

export const errorsApi = {
  list: async (status?: string) => (await apiClient.get<Page<ErrorIssue>>("/admin/errors", { params: { status } })).data,
  setStatus: async (fp: string, status: string, resolved_in_version?: string) => (await apiClient.patch(`/admin/errors/${fp}`, { status, resolved_in_version })).data,
};
export const releasesApi = {
  list: async () => (await apiClient.get<Release[]>("/admin/releases")).data,
  create: async (version: string, notes = "") => (await apiClient.post("/admin/releases", { version, notes })).data,
  upload: async (version: string, file: File) => { const f = new FormData(); f.append("file", file); return (await apiClient.post(`/admin/releases/${version}/files`, f)).data; },
  publish: async (version: string) => (await apiClient.post(`/admin/releases/${version}/publish`)).data,
  block: async (version: string) => (await apiClient.post(`/admin/releases/${version}/block`)).data,
  setRollout: async (version: string, rollout_percent: number) => (await apiClient.patch(`/admin/releases/${version}`, { rollout_percent })).data,
};
export const securityApi = {
  logins: async (failedOnly = false) => (await apiClient.get<LoginRow[]>("/admin/security/logins", { params: { failed_only: failedOnly } })).data,
  policy: async () => (await apiClient.get<{ require_2fa: boolean; ip_allowlist: string[] }>("/admin/security/policy")).data,
};
export const auditApi = { list: async (action?: string) => (await apiClient.get<Page<AuditRow>>("/admin/audit", { params: { action } })).data };
export const systemApi = { health: async () => (await apiClient.get<Health>("/admin/system/health")).data };
