import type { ComponentProps, ReactNode } from "react";
import { cn } from "@/lib/utils";

/** A label above one input, with an optional line of help below. */
export function Field({ label, help, className, children }: { label: string; help?: string; className?: string; children: ReactNode }) {
  return (
    <div className={cn("space-y-1", className)}>
      <label className="block space-y-1 text-sm font-medium"><span>{label}</span>{children}</label>
      {help && <p className="text-xs text-muted-foreground">{help}</p>}
    </div>
  );
}

/** The browser's own list box, dressed like the other inputs. */
export function Select({ className, ...props }: ComponentProps<"select">) {
  return <select className={cn("h-9 w-full rounded-md border border-input bg-background px-2 text-sm font-normal shadow-xs", className)} {...props} />;
}
