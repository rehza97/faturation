import { useEffect, useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Button } from "@/components/ui/button";
import { formatNumber } from "@/lib/format";
import type { Page } from "@/services/api/client";

const SIZE = 50;
const TYPING_PAUSE_MS = 250;

/** The value once it has stopped changing, so the server is not asked at every key. */
function useSettled<T>(value: T): T {
  const [settled, setSettled] = useState(value);
  useEffect(() => { const timer = setTimeout(() => setSettled(value), TYPING_PAUSE_MS); return () => clearTimeout(timer); }, [value]);
  return settled;
}

/**
 * A list that the server gives page by page. `filters` goes to the server as it is; any change of it goes back to the first page.
 * Put `pager` below the table: it shows nothing while one page is enough.
 */
export function usePages<P extends Page<unknown>>(name: string, load: (params: Record<string, unknown>) => Promise<P>, filters: Record<string, unknown> = {}) {
  const wanted = useSettled(JSON.stringify(filters));
  const [place, setPlace] = useState({ of: wanted, page: 0 });
  const page = place.of === wanted ? place.page : 0;
  const go = (to: number) => setPlace({ of: wanted, page: to });
  const query = useQuery({ queryKey: [name, "page", wanted, page], queryFn: () => load({ ...JSON.parse(wanted), limit: SIZE, offset: page * SIZE }), placeholderData: keepPreviousData });
  const total = query.data?.total ?? 0;
  if (query.data && !query.isPlaceholderData && page > 0 && page * SIZE >= total) go(Math.max(0, Math.ceil(total / SIZE) - 1)); // the last line of this page was removed
  const pager = total > SIZE && (
    <nav aria-label="Pages" className="flex items-center gap-3 text-sm">
      <Button size="sm" variant="outline" disabled={page === 0} onClick={() => go(page - 1)}>Précédent</Button>
      {formatNumber(page * SIZE + 1)} à {formatNumber(Math.min(total, (page + 1) * SIZE))} sur {formatNumber(total)}
      <Button size="sm" variant="outline" disabled={(page + 1) * SIZE >= total} onClick={() => go(page + 1)}>Suivant</Button>
    </nav>
  );
  return { query, rows: query.data?.items as P["items"] | undefined, pager };
}
