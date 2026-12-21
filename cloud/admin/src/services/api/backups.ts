import { apiClient } from "./client";

export const backupsApi = {
  list: async () => (await apiClient.get("/backups")).data,
};
