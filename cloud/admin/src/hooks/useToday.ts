import { useQuery } from "@tanstack/react-query";
import { systemApi } from "@/services/api/admin";
import { licensesApi } from "@/services/api/licenses";
import { shopsApi } from "@/services/api/shops";

const EVERY_MINUTE = 60_000;
const FIRST_FEW = 6;

/** What waits for somebody: licences that end, money to collect, shops to call. The menu and the home page share it. */
export function useToday() {
  const overview = useQuery({ queryKey: ["overview"], queryFn: systemApi.overview, refetchInterval: EVERY_MINUTE });
  const unpaid = useQuery({ queryKey: ["licenses", "today"], queryFn: () => licensesApi.list({ state: "unpaid", limit: FIRST_FEW }), refetchInterval: EVERY_MINUTE });
  const shops = useQuery({ queryKey: ["shops", "today"], queryFn: () => shopsApi.list({ attention: true, limit: FIRST_FEW }), refetchInterval: EVERY_MINUTE });
  return { overview, unpaid, shops };
}
