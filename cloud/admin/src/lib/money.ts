/** Money travels as whole centimes, so no rounding error can appear. */
const LARGEST = 10_000_000_000;

/** "12 500,50 DA" */
export const formatDinars = (centimes: number) =>
  `${(centimes / 100).toLocaleString("fr-FR", { minimumFractionDigits: centimes % 100 ? 2 : 0, maximumFractionDigits: 2 })} DA`;

/** What a person typed ("12 500", "99,5"), or null when it is not an amount. */
export function toCentimes(typed: string): number | null {
  const text = typed.replace(/\s/g, "").replace(",", ".");
  if (!/^\d+(\.\d{1,2})?$/.test(text)) return null;
  const centimes = Math.round(Number(text) * 100);
  return centimes <= LARGEST ? centimes : null;
}

/** The text to put in an input for an amount. */
export const toTyped = (centimes: number | null | undefined) => (centimes ? String(centimes / 100).replace(".", ",") : "");
