import type { ComponentProps, ReactNode } from "react";
import { cn } from "@/lib/utils";

/** A label above one input, with an optional line of help below. */
export function Field({ label, help, className, children }: { label: string; help?: string; className?: string; children: ReactNode }) {
  return (
    <div className={cn("space-y-1.5", className)}>
      <label className="block space-y-1.5 text-sm font-medium"><span className="block">{label}</span>{children}</label>
      {help && <p className="text-xs text-muted-foreground">{help}</p>}
    </div>
  );
}

/** The browser's own list box, dressed like the other inputs. */
export function Select({ className, ...props }: ComponentProps<"select">) {
  return <select className={cn("h-9 w-full rounded-md border border-input bg-card px-2 text-sm font-normal outline-none focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50", className)} {...props} />;
}
