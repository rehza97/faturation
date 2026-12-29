import { apiClient, type Page } from "./client";

export type IssueStatus = "open" | "resolved" | "ignored";
export const ISSUE_PLACES: Record<IssueStatus, string> = { open: "À traiter", resolved: "Corrigées", ignored: "Ignorées" };
export interface ErrorIssue { fingerprint: string; kind: string; title: string; status: IssueStatus; count: number; first_seen: string; last_seen: string; last_version: string; resolved_in_version: string | null; regressed: boolean; affected_installs: number }
export interface ErrorEvent { id: string; message: string; stack: string; breadcrumbs: { ts: string; type: string; name: string }[]; context: Record<string, string>; app_version: string; os_release: string; installation_id: string; shop_name: string; customer_name: string; user_note: string; occurred_at: string; is_proven: boolean }
export interface IssueDetail extends ErrorIssue { versions: Record<string, number>; events: ErrorEvent[] }
export interface Release { version: string; status: "draft" | "published" | "blocked"; notes: string; rollout_percent: number; is_security: boolean; is_mandatory: boolean; released_at: string | null; halted_at: string | null; halt_reason: string; files: { name: string; size: number; sha256: string }[]; steps: Record<string, number> }
export interface ReleaseFields { notes: string; is_security: boolean; is_mandatory: boolean; rollout_percent: number }
export interface LoginRow { id: string; at: string; email: string; ip: string; success: boolean; reason: string }
export interface AuditRow { id: string; actor: string; action: string; target_type: string; target_id: string; customer_name: string; detail: Record<string, unknown>; at: string }
export interface Health { backups: { configured: boolean; age_hours?: number; count?: number; last_attempt_ok?: boolean }; alert_channels: string[]; jobs: { name: string; last_status: string; last_finished_at: string | null; last_error: string }[]; environment: string; free_disk_gb: number | null }
/** What this server can do. */
export interface Options { can_email: boolean; vendor_name: string; vendor_details: string }
export interface Overview {
  customers: number; licenses: number; suspended: number; devices: number; open_errors: number; owed_centimes: number; without_backup: number; versions: Record<string, number>;
  ending: { license_id: string; customer_id: string; business_name: string; contact: string; plan_name: string; expires_at: string }[];
  silent: { device_id: string; business_name: string; contact: string; last_seen: string }[];
}

export const errorsApi = {
  list: async (params: object) => (await apiClient.get<Page<ErrorIssue>>("/admin/errors", { params })).data,
  /** The server writes in the journal that this person looked at it. */
  detail: async (fingerprint: string) => (await apiClient.get<IssueDetail>(`/admin/errors/${fingerprint}`)).data,
  setStatus: async (fingerprint: string, status: IssueStatus, resolved_in_version?: string) => (await apiClient.patch(`/admin/errors/${fingerprint}`, { status, resolved_in_version })).data,
};
export const releasesApi = {
  list: async () => (await apiClient.get<Release[]>("/admin/releases")).data,
  create: async (version: string, fields: ReleaseFields) => (await apiClient.post("/admin/releases", { version, ...fields })).data,
  update: async (version: string, fields: Partial<ReleaseFields>) => (await apiClient.patch(`/admin/releases/${version}`, fields)).data,
  upload: async (version: string, file: File, onPercent: (percent: number) => void) => {
    const form = new FormData();
    form.append("file", file);
    return (await apiClient.post(`/admin/releases/${version}/files`, form, { onUploadProgress: (e) => onPercent(Math.round((e.progress ?? 0) * 100)) })).data;
  },
  publish: async (version: string) => (await apiClient.post(`/admin/releases/${version}/publish`)).data,
  block: async (version: string) => (await apiClient.post(`/admin/releases/${version}/block`)).data,
  remove: async (version: string) => { await apiClient.delete(`/admin/releases/${version}`); },
};
export const securityApi = {
  logins: async (params: object) => (await apiClient.get<Page<LoginRow>>("/admin/security/logins", { params })).data,
  policy: async () => (await apiClient.get<{ require_2fa: boolean; ip_allowlist: string[] }>("/admin/security/policy")).data,
};
export const auditApi = { list: async (params: object) => (await apiClient.get<Page<AuditRow>>("/admin/audit", { params })).data };
export const systemApi = {
  overview: async () => (await apiClient.get<Overview>("/admin/system/overview")).data,
  options: async () => (await apiClient.get<Options>("/admin/system/options")).data,
  testAlert: async () => (await apiClient.post<{ delivered: string[]; failed: string[] }>("/admin/system/test-alert")).data,
  health: async () => (await apiClient.get<Health>("/admin/system/health")).data,
};
