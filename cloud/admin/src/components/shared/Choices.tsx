import { cn } from "@/lib/utils";

interface Props<K extends string> {
  /** What is being chosen, for people who do not see the screen. */
  label: string;
  names: Record<K, string>;
  value: K;
  onChange: (key: K) => void;
}

/** A few ways to filter one list, all visible at once. */
export function Choices<K extends string>({ label, names, value, onChange }: Props<K>) {
  return (
    <div role="group" aria-label={label} className="flex max-w-full flex-wrap gap-0.5 rounded-md bg-secondary p-0.5">
      {(Object.keys(names) as K[]).map((key) => (
        <button key={key} type="button" aria-pressed={key === value} onClick={() => onChange(key)}
          className={cn("h-8 rounded-sm px-3 text-sm whitespace-nowrap outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50", key === value ? "bg-card font-semibold text-primary" : "text-secondary-foreground hover:text-primary")}>{names[key]}</button>
      ))}
    </div>
  );
}
