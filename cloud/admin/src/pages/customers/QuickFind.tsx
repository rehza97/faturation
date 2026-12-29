import { useEffect, useState } from "react";
import { Search } from "lucide-react";
import { useNavigate } from "react-router-dom";
import { Command, CommandInput, CommandItem, CommandList } from "@/components/ui/command";
import { Dialog, DialogContent, DialogDescription, DialogTitle } from "@/components/ui/dialog";
import { usePages } from "@/hooks/usePages";
import { errorText } from "@/lib/errorText";
import { customersApi } from "@/services/api/customers";

const SHOWN = 8;

function Finder({ onClose }: { onClose: () => void }) {
  const nav = useNavigate();
  const [typed, setTyped] = useState("");
  const [pointed, setPointed] = useState("");
  const { query, rows } = usePages("customers", customersApi.list, { q: typed });
  const found = rows?.slice(0, SHOWN) ?? [];
  const marked = found.some((c) => c.customer_id === pointed) ? pointed : found[0]?.customer_id ?? ""; // Enter always opens a line that is on the screen
  return (
    <Dialog open onOpenChange={(open) => { if (!open) onClose(); }}>
      <DialogContent showCloseButton={false} className="top-[12vh] translate-y-0 gap-0 overflow-hidden p-0 sm:max-w-xl">
        <DialogTitle className="sr-only">Chercher un client</DialogTitle>
        <DialogDescription className="sr-only">Tapez un nom, une ville ou un téléphone, puis choisissez.</DialogDescription>
        <Command shouldFilter={false} value={marked} onValueChange={setPointed} className="[&_[data-slot=command-input-wrapper]]:h-13">
          <CommandInput autoFocus className="text-base" placeholder="Nom, ville ou téléphone" value={typed} onValueChange={setTyped} />
          <CommandList className="max-h-[60vh] p-1.5">
            {query.isError && <p role="alert" className="p-3 text-sm text-destructive">{errorText(query.error)}</p>}
            {rows?.length === 0 && <p className="p-3 text-sm text-muted-foreground">Aucun client ne correspond.</p>}
            {found.map((c) => (
              <CommandItem key={c.customer_id} value={c.customer_id} className="flex-wrap justify-between gap-x-4 gap-y-0 px-3 py-2" onSelect={() => { nav(`/shops/${c.customer_id}`); onClose(); }}>
                <span><span className="font-semibold">{c.business_name}</span>{c.city && <span className="text-muted-foreground">, {c.city}</span>}</span>
                <span className="text-muted-foreground tabular-nums">{c.contact}</span>
              </CommandItem>
            ))}
          </CommandList>
        </Command>
      </DialogContent>
    </Dialog>
  );
}

/** The telephone rings: from any page, find who is calling and open everything about that shop. */
export function QuickFind() {
  const [open, setOpen] = useState(false);
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k" && !document.querySelector("[role=dialog]")) { e.preventDefault(); setOpen(true); }
    };
    addEventListener("keydown", onKey);
    return () => removeEventListener("keydown", onKey);
  }, []);
  return (
    <>
      <button type="button" onClick={() => setOpen(true)} className="flex h-10 w-full items-center gap-2.5 rounded-md border bg-card px-3 text-left text-sm text-muted-foreground outline-none hover:border-input focus-visible:ring-[3px] focus-visible:ring-ring/50 sm:max-w-md">
        <Search aria-hidden className="size-4" />Qui appelle ? Chercher un client<kbd className="ml-auto hidden font-sans text-xs sm:inline">Ctrl K</kbd>
      </button>
      {open && <Finder onClose={() => setOpen(false)} />}
    </>
  );
}
