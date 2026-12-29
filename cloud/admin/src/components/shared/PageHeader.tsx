import { useEffect, type ReactNode } from "react";
import { ChevronRight } from "lucide-react";
import { Link } from "react-router-dom";

interface Props {
  title: string;
  description?: ReactNode;
  actions?: ReactNode;
  /** The pages above this one, nearest last. */
  above?: { label: string; to: string }[];
}

/** The top of every page. It also names the browser tab, so several open tabs can be told apart. */
export function PageHeader({ title, description, actions, above = [] }: Props) {
  useEffect(() => { document.title = `${title} - Facturation`; }, [title]);
  return (
    <header className="flex flex-wrap items-start justify-between gap-x-6 gap-y-3">
      <div className="min-w-0 space-y-1">
        {above.map((page) => (
          <Link key={page.to} to={page.to} className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground">{page.label}<ChevronRight aria-hidden className="size-3.5" /></Link>
        ))}
        <h1 className="text-[1.625rem] leading-tight font-bold tracking-[-0.01em]">{title}</h1>
        {description && <div className="max-w-[80ch] text-muted-foreground">{description}</div>}
      </div>
      {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
    </header>
  );
}
