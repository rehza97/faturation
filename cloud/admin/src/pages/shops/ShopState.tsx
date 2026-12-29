import { Badge } from "@/components/ui/badge";
import { plural } from "@/lib/format";
import type { Shop } from "@/services/api/shops";

/** Why a shop needs a call, or that it needs none. */
export function ShopState({ shop: s }: { shop: Shop }) {
  if (s.is_suspended) return <Badge variant="destructive">Licence suspendue</Badge>;
  const reasons = [s.is_silent && "Sans nouvelles", s.is_unsaved && "Sauvegarde en retard", s.problems > 0 && plural(s.problems, "erreur")].filter((r) => r !== false);
  if (reasons.length === 0) return <Badge variant="success">Tout va bien</Badge>;
  return <div className="flex flex-wrap gap-1">{reasons.map((r) => <Badge key={r} variant="warning">{r}</Badge>)}</div>;
}
