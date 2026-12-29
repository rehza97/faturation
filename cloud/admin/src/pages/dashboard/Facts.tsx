import type { ReactNode } from "react";
import { Link } from "react-router-dom";

export interface Fact { name: string; value: ReactNode; to?: string }

/** A short column of names and values. A line with an address opens the list behind its number. */
export function Facts({ facts, children }: { facts: Fact[]; children?: ReactNode }) {
  return (
    <div className="overflow-hidden rounded-lg border bg-card">
      <dl className="divide-y text-sm">
        {facts.map(({ name, value, to }) => (
          <div key={name} className="relative flex items-baseline justify-between gap-4 px-4 py-2.5 has-[a:hover]:bg-muted/60">
            <dt>{to ? <Link to={to} className="after:absolute after:inset-0">{name}</Link> : name}</dt>
            <dd className="text-right font-semibold tabular-nums">{value}</dd>
          </div>
        ))}
      </dl>
      {children}
    </div>
  );
}
