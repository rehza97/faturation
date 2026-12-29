import { toast } from "sonner";

/** Puts a text in the clipboard and says whether it worked. */
export async function copyText(text: string, done: string) {
  try { await navigator.clipboard.writeText(text); toast.success(done); } catch { toast.error("La copie n'a pas marché : sélectionnez le texte à la main."); }
}
