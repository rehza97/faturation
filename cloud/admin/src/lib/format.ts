/** Dates and numbers as they are written in the program: French, day first, 24 hours. */
const LOCALE = "fr-FR";

export const formatNumber = (n: number) => n.toLocaleString(LOCALE);
export const formatDate = (iso: string | null | undefined, none = "-") => (iso ? new Date(iso).toLocaleDateString(LOCALE) : none);
export const formatMoment = (iso: string | null | undefined, none = "-") =>
  iso ? new Date(iso).toLocaleString(LOCALE, { dateStyle: "short", timeStyle: "short" }) : none;
/** "Mardi 29 décembre". */
export const formatToday = () => { const day = new Date().toLocaleDateString(LOCALE, { weekday: "long", day: "numeric", month: "long" }); return day[0].toUpperCase() + day.slice(1); };
/** A date for a date field, in the time of this PC: the same day as the one shown elsewhere. */
export const dayOf = (iso: string) => new Date(iso).toLocaleDateString("sv-SE");
/** The last second of a day typed in a date field. */
export const endOfDay = (day: string) => new Date(`${day}T23:59:59`).toISOString();
/** "1 échec", "3 échecs". In French zero is singular too. */
export const plural = (n: number, one: string, many = `${one}s`) => `${formatNumber(n)} ${Math.abs(n) < 2 ? one : many}`;
export const formatSize = (bytes: number) => `${formatNumber(Math.round(bytes / 100_000) / 10)} Mo`;

/** The start of an installation number: enough to tell the PCs of one shop apart. */
export const shortInstallation = (id: string) => id.slice(0, 13);

/** The name a person knows a PC by: the one given here, else the one of Windows. */
export const pcName = (d: { label: string; pc_name: string; installation_id: string }) => d.label || d.pc_name || shortInstallation(d.installation_id);

/** Whole days from now, negative once the moment has passed. */
export const daysUntil = (iso: string) => Math.ceil((new Date(iso).getTime() - Date.now()) / 86_400_000);
