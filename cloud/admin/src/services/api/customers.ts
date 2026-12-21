import { apiClient } from "./client";

export interface Customer { customer_id: string; business_name: string; contact: string; status: string }

export const customersApi = {
  list: async () => (await apiClient.get<{ items: Customer[] }>("/admin/customers")).data.items,
  create: async (business_name: string, contact = "") => (await apiClient.post<Customer>("/admin/customers", { business_name, contact })).data,
};
