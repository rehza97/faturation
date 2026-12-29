import type { ReactNode } from "react";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { errorText } from "@/lib/errorText";

export interface Column<T> { title: string; cell: (row: T) => ReactNode; className?: string }

interface Props<T> {
  /** The answer of useQuery, or the part of it that is needed. */
  query: { isPending: boolean; isError: boolean; error: unknown; refetch: () => unknown };
  rows: T[] | undefined;
  rowKey: (row: T) => string;
  columns: Column<T>[];
  /** What to say when there is nothing to show. */
  empty: string;
}

/** Every list of the panel: loading, a failed load, an empty list and the rows all look the same everywhere. */
export function RecordTable<T>({ query, rows, rowKey, columns, empty }: Props<T>) {
  if (query.isError)
    return <div role="alert" className="flex items-center gap-3 rounded-lg border border-destructive/40 bg-card p-4 text-sm">{errorText(query.error)}<Button size="sm" variant="outline" onClick={() => query.refetch()}>Réessayer</Button></div>;
  if (query.isPending || !rows) return <p className="p-4 text-sm text-muted-foreground">Chargement...</p>;
  if (rows.length === 0) return <p className="rounded-lg border border-dashed bg-card p-6 text-center text-sm text-muted-foreground">{empty}</p>;
  return (
    <div className="rounded-lg border bg-card">
      <Table>
        <TableHeader><TableRow>{columns.map((c) => <TableHead key={c.title}>{c.title}</TableHead>)}</TableRow></TableHeader>
        <TableBody>{rows.map((r) => <TableRow key={rowKey(r)}>{columns.map((c) => <TableCell key={c.title} className={c.className}>{c.cell(r)}</TableCell>)}</TableRow>)}</TableBody>
      </Table>
    </div>
  );
}
