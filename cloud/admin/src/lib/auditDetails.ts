import { formatDate, formatMoment, formatNumber } from "@/lib/format";
import { PAYMENT_METHODS } from "@/services/api/payments";
import { EXPIRY_MODES } from "@/services/api/plans";
import { ROLE_NAMES } from "@/types/user";

/** The names the server uses in the journal, in the words of this panel. */
const NAMES: Record<string, string> = {
  after: "après", amount: "montant", before: "avant", changes: "changements", customer: "client", delivered: "reçu par", expires_at: "fin", expiry_mode: "à la fin",
  fields: "champs", is_active: "en service", is_mandatory: "obligatoire", is_security: "correction de sécurité", made_at: "faite le", method: "moyen", name: "nom", notes: "texte", offline_grace_days: "jours sans internet", plan: "formule",
  post_expiry_grace_days: "jours de plus après la fin", price: "prix", price_centimes: "prix", reason: "raison", receipt: "reçu", rollout_percent: "part des PC", role: "rôle", seats: "PC", second_factor_removed: "double vérification enlevée",
  size: "taille en octets", status: "état", subject: "objet", term_months: "mois", updates_until_term_end: "versions pendant la licence",
  admin_logins: "connexions", audit_log: "lignes du journal", business_name: "nom du magasin", city: "ville", contact: "téléphone et e-mail", error_events: "rapports d'erreur", error_issues: "erreurs", note: "note", notifications_sent: "alertes",
};
const VALUES: Record<string, string> = {
  ...PAYMENT_METHODS, ...ROLE_NAMES, ...Object.fromEntries(Object.entries(EXPIRY_MODES).map(([mode, { name }]) => [mode, name])),
  true: "oui", false: "non", null: "rien", None: "rien", active: "active", suspended: "suspendue", revoked: "annulée", open: "à traiter", resolved: "corrigée", ignored: "ignorée",
};
const IN_DINARS = ["license.billed", "license.create", "license.renew", "payment.record"];
const MONEY = ["price", "amount", "before", "after"];

function valueOf(action: string, key: string, value: unknown): string {
  if (Array.isArray(value)) return value.map((v) => NAMES[String(v)] ?? String(v)).join(", ");
  if (value && typeof value === "object") return auditDetails(action, value as Record<string, unknown>);
  const text = String(value);
  if (key === "price_centimes" && !Number.isNaN(Number(text))) return `${formatNumber(Number(text) / 100)} DA`;
  if (IN_DINARS.includes(action) && MONEY.includes(key) && !Number.isNaN(Number(text))) return `${formatNumber(Number(text))} DA`;
  if (/^\d{4}-\d\d-\d\d[ T]\d\d:/.test(text)) return key === "made_at" ? formatMoment(text) : formatDate(text);
  return VALUES[text] ?? text;
}

/** What a line of the journal says beside its action: "prix : 15 000 DA, reçu : 2026-0001". */
export const auditDetails = (action: string, detail: Record<string, unknown>): string =>
  Object.entries(detail).map(([key, value]) => `${NAMES[key] ?? key} : ${valueOf(action, key, value)}`).join(", ");
