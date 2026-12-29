import { Ellipsis } from "lucide-react";
import { Button } from "@/components/ui/button";
import { DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuSeparator, DropdownMenuTrigger } from "@/components/ui/dropdown-menu";

export interface RowAction { label: string; onClick: () => void; disabled?: boolean; danger?: boolean }
type Maybe = RowAction | false | null | undefined;

interface Props {
  /** Whose line this is: "Épicerie Nour". Says what the menu is about to people who do not see the screen. */
  of: string;
  /** The one thing done most often here. */
  main?: Maybe;
  /** Everything else. Whatever takes something away goes last, on its own. */
  more?: Maybe[];
}

/** What can be done to one line of a list: one button, and a menu for the rest. */
export function RowActions({ of, main, more = [] }: Props) {
  const others = more.filter((a): a is RowAction => !!a);
  const usual = others.filter((a) => !a.danger), dangerous = others.filter((a) => a.danger);
  const item = (a: RowAction) => <DropdownMenuItem key={a.label} variant={a.danger ? "destructive" : "default"} disabled={a.disabled} onSelect={a.onClick}>{a.label}</DropdownMenuItem>;
  return (
    <div className="row-actions flex items-center gap-1">
      {main && <Button size="sm" variant="outline" disabled={main.disabled} onClick={main.onClick}>{main.label}</Button>}
      {others.length > 0 && (
        // Not modal: an item often opens a window, and two layers must not both hold the page.
        <DropdownMenu modal={false}>
          <DropdownMenuTrigger asChild><Button size="icon-sm" variant={main ? "ghost" : "outline"} aria-label={`Autres actions pour ${of}`}><Ellipsis /></Button></DropdownMenuTrigger>
          <DropdownMenuContent align="end" className="min-w-52">
            {usual.map(item)}
            {usual.length > 0 && dangerous.length > 0 && <DropdownMenuSeparator />}
            {dangerous.map(item)}
          </DropdownMenuContent>
        </DropdownMenu>
      )}
    </div>
  );
}
