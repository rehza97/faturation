/** The contact line of a customer, one way to reach them per line. */
export function Contact({ value }: { value: string }) {
  const ways = value.split(/[,;]\s*/).filter(Boolean);
  return ways.length ? <>{ways.map((way, i) => <div key={way} className={i ? "text-muted-foreground" : undefined}>{way}</div>)}</> : "-";
}
