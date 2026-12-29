import type { ReactNode } from "react";
import { Button } from "@/components/ui/button";
import { Skeleton } from "@/components/ui/skeleton";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { errorText } from "@/lib/errorText";

export interface Column<T> { title: string; cell: (row: T) => ReactNode; className?: string }

interface Props<T> {
  /** The answer of useQuery, or the part of it that is needed. */
  query: { isPending: boolean; isError: boolean; error: unknown; refetch: () => unknown };
  rows: T[] | undefined;
  rowKey: (row: T) => string;
  /** The first one names the line; the one without a title holds what can be done to it. */
  columns: Column<T>[];
  /** What to say when there is nothing to show. */
  empty: ReactNode;
}

const WAITING = ["w-1/3", "w-1/2", "w-2/5"];

/** Every list of the panel: loading, a failed load, an empty list and the rows all look the same everywhere. */
export function RecordTable<T>({ query, rows, rowKey, columns, empty }: Props<T>) {
  if (query.isError)
    return <div role="alert" className="flex flex-wrap items-center gap-3 rounded-lg border border-destructive/40 bg-card p-4 text-sm">{errorText(query.error)}<Button size="sm" variant="outline" onClick={() => query.refetch()}>Réessayer</Button></div>;
  if (query.isPending || !rows)
    return <div role="status" className="space-y-4 rounded-lg border bg-card p-5"><span className="sr-only">Chargement...</span>{WAITING.map((width) => <Skeleton key={width} className={`h-4 ${width}`} />)}</div>;
  if (rows.length === 0) return <div className="rounded-lg border bg-card px-5 py-8 text-center text-sm text-muted-foreground">{empty}</div>;
  return (
    <div className="records overflow-hidden rounded-lg border bg-card">
      <Table>
        <TableHeader><TableRow className="hover:bg-transparent">{columns.map((c) => <TableHead key={c.title}>{c.title || <span className="sr-only">Actions</span>}</TableHead>)}</TableRow></TableHeader>
        <TableBody>{rows.map((r) => <TableRow key={rowKey(r)}>{columns.map((c) => <TableCell key={c.title} data-label={c.title} className={c.className}><div>{c.cell(r)}</div></TableCell>)}</TableRow>)}</TableBody>
      </Table>
    </div>
  );
}
