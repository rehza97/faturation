import { LATN_LOCALE } from '@/lib/format'
import type { LucideIcon } from "lucide-react";
import { TrendingUp, TrendingDown } from "lucide-react";
import { Card, CardContent } from "@/components/ui/card";
import { cn } from "@/lib/utils";

export type StatsCardVariant = "default" | "info" | "success" | "warning" | "danger";

const variantIconClasses: Record<StatsCardVariant, string> = {
  default: "bg-brand-navy/12 text-brand-navy dark:bg-brand-navy/25 dark:text-blue-200",
  info: "bg-blue-100 text-blue-600 dark:bg-blue-950/60 dark:text-blue-300",
  success: "bg-emerald-100 text-emerald-600 dark:bg-emerald-950/60 dark:text-emerald-300",
  warning: "bg-amber-100 text-amber-600 dark:bg-amber-950/60 dark:text-amber-300",
  danger: "bg-rose-100 text-rose-600 dark:bg-rose-950/60 dark:text-rose-300",
};

const variantBorderClasses: Record<StatsCardVariant, string> = {
  default: "",
  info: "border-l-4 border-l-blue-500/70",
  success: "border-l-4 border-l-emerald-500/70",
  warning: "border-l-4 border-l-amber-500/70",
  danger: "border-l-4 border-l-rose-500/70",
};

interface StatsCardProps {
  title: string;
  value: string | number;
  icon: LucideIcon;
  variant?: StatsCardVariant;
  trend?: {
    value: number;
    isPositive: boolean;
  };
  description?: string;
  /** Optional short action label (e.g. "Voir tout") — no href, just for future link wrapper */
  actionLabel?: string;
  /** Optional tooltip (e.g. full number when value is abbreviated like "20 k DZD") */
  valueTitle?: string;
  className?: string;
}

export function StatsCard({
  title,
  value,
  icon: Icon,
  variant = "default",
  trend,
  description,
  actionLabel,
  valueTitle,
  className,
}: StatsCardProps) {
  const displayValue =
    typeof value === "number" && value >= 10_000
      ? value >= 1e9
        ? (value / 1e9).toFixed(1).replace(/\.0$/, "") + " Md"
        : value >= 1e6
          ? (value / 1e6).toFixed(1).replace(/\.0$/, "") + " M"
          : (value / 1e3).toFixed(1).replace(/\.0$/, "") + " k"
      : value

  const cardTooltip =
    valueTitle ??
    (typeof value === "number" && value >= 10_000 ? value.toLocaleString(LATN_LOCALE) : undefined)

  return (
    <Card
      className={cn(
        "overflow-hidden glass-card hover-lift rounded-xl border",
        variantBorderClasses[variant],
        "transition-all duration-200 hover:shadow-md",
        className
      )}
      title={cardTooltip}
    >
      <CardContent className="p-5">
        <div className="flex items-start gap-4">
          {/* Icon with semantic background */}
          <div
            className={cn(
              "flex h-11 w-11 shrink-0 items-center justify-center rounded-xl",
              variantIconClasses[variant]
            )}
          >
            <Icon className="h-5 w-5" strokeWidth={2} />
          </div>

          <div className="min-w-0 flex-1">
            <p className="text-xs font-medium uppercase tracking-wider text-muted-foreground">
              {title}
            </p>
            <p
              className={cn(
                "mt-1 font-semibold tabular-nums tracking-tight text-foreground min-w-0 truncate",
                typeof displayValue === "string" && displayValue.length > 14 ? "text-lg" : "text-2xl"
              )}
            >
              {displayValue}
            </p>

            {trend && (
              <div className="mt-1.5 flex items-center gap-1.5">
                {trend.isPositive ? (
                  <TrendingUp className="h-4 w-4 text-emerald-500" />
                ) : (
                  <TrendingDown className="h-4 w-4 text-rose-500" />
                )}
                <span
                  className={cn(
                    "text-sm font-medium",
                    trend.isPositive ? "text-emerald-600 dark:text-emerald-400" : "text-rose-600 dark:text-rose-400"
                  )}
                >
                  {trend.isPositive ? "+" : ""}
                  {trend.value}%
                </span>
                {description && (
                  <span className="text-muted-foreground text-sm">· {description}</span>
                )}
              </div>
            )}

            {!trend && description && (
              <p className="mt-1 text-muted-foreground text-sm leading-snug">
                {description}
              </p>
            )}

            {actionLabel && (
              <p className="mt-2 text-xs font-medium text-primary hover:underline cursor-pointer">
                {actionLabel}
              </p>
            )}
          </div>
        </div>
      </CardContent>
    </Card>
  );
}
