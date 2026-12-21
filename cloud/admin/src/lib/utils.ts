import { clsx, type ClassValue } from "clsx"
import { twMerge } from "tailwind-merge"

export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs))
}

const PLACEHOLDER_IMAGE = "https://placehold.co/400x400/e8f5f0/1e3a5f?text=Product"

/** Backend origin for resolving relative image paths (e.g. /uploads/...) */
export function getBackendOrigin(): string {
  const apiUrl = import.meta.env.VITE_API_URL || "http://localhost:8000/api/v1"
  return apiUrl.replace(/\/api\/v1\/?$/, "") || "http://localhost:8000"
}

/**
 * Resolve product image path to a full URL the browser can load.
 * Use for all product main_image and images[] in the admin.
 */
export function resolveImageUrl(path: string | undefined | null): string {
  if (!path || typeof path !== "string") return PLACEHOLDER_IMAGE
  if (path.startsWith("http://") || path.startsWith("https://") || path.startsWith("blob:")) return path
  const origin = getBackendOrigin()
  return path.startsWith("/") ? `${origin}${path}` : `${origin}/${path}`
}

/**
 * Convert a string to a URL-friendly slug
 */
export function slugify(text: string): string {
  return text
    .toString()
    .toLowerCase()
    .trim()
    .replace(/\s+/g, "-") // Replace spaces with -
    .replace(/[^\w\-]+/g, "") // Remove all non-word chars
    .replace(/\-\-+/g, "-") // Replace multiple - with single -
    .replace(/^-+/, "") // Trim - from start of text
    .replace(/-+$/, "") // Trim - from end of text
}
