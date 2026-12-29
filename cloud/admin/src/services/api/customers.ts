import { apiClient, type Page } from "./client";

export interface CustomerFields { business_name: string; contact: string; city: string; note: string }
export interface Customer extends CustomerFields { customer_id: string; created_at: string | null }

export const customersApi = {
  list: async (params: object) => (await apiClient.get<Page<Customer & { licenses: number }>>("/admin/customers", { params })).data,
  get: async (id: string) => (await apiClient.get<Customer>(`/admin/customers/${id}`)).data,
  /** Sent by the server to the address in the customer's record; returns that address. */
  email: async (id: string, subject: string, body: string) => (await apiClient.post<{ sent_to: string }>(`/admin/customers/${id}/email`, { subject, body })).data.sent_to,
  create: async (fields: CustomerFields) => (await apiClient.post<Customer>("/admin/customers", fields)).data,
  update: async (id: string, fields: CustomerFields) => (await apiClient.patch<Customer>(`/admin/customers/${id}`, fields)).data,
  /** Only a customer who never had a licence. */
  remove: async (id: string) => { await apiClient.delete(`/admin/customers/${id}`); },
};
