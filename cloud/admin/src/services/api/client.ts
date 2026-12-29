import axios from "axios";
import { API_URL, TOKEN_KEY } from "@/lib/constants";

/** One page of a long list, and how many lines there are in all. */
export interface Page<T> { total: number; items: T[] }

export const apiClient = axios.create({ baseURL: API_URL, withCredentials: false });

apiClient.interceptors.request.use((config) => {
  const token = localStorage.getItem(TOKEN_KEY);
  if (token) config.headers.Authorization = `Bearer ${token}`;
  return config;
});

apiClient.interceptors.response.use(
  (r) => r,
  (error) => {
    if (error.response?.status === 401 && !location.pathname.startsWith("/login")) {
      localStorage.removeItem(TOKEN_KEY);
      location.assign("/login");
    }
    return Promise.reject(error);
  },
);
