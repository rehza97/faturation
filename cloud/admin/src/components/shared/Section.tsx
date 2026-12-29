import type { ReactNode } from "react";

interface Props {
  title: string;
  /** How many things wait here. Shown in the marker colour, and not at all when there are none. */
  count?: number;
  action?: ReactNode;
  children: ReactNode;
}

/** One titled part of a page. */
export function Section({ title, count = 0, action, children }: Props) {
  return (
    <section className="space-y-2.5">
      <div className="flex min-h-7 items-center gap-2">
        <h2 className="text-base font-semibold">{title}</h2>
        {count > 0 && <span className="min-w-6 rounded-sm bg-marker px-1.5 text-center text-sm font-semibold text-marker-foreground tabular-nums">{count}</span>}
        {action && <div className="ml-auto text-sm">{action}</div>}
      </div>
      {children}
    </section>
  );
}
