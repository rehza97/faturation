import { useState } from "react";
import { Select } from "@/components/shared/Field";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { usePages } from "@/hooks/usePages";
import { auditDetails } from "@/lib/auditDetails";
import { formatMoment } from "@/lib/format";
import { auditApi, type AuditRow } from "@/services/api/admin";

const SUBJECTS: Record<string, string> = { "": "Tout", "customer.": "Clients", "license.": "Licences", "payment.": "Paiements", "device.": "PC", "restore.": "Restaurations", "plan.": "Formules", "release.": "Versions", "error.": "Erreurs", "account.": "Équipe", "system.": "Serveur" };
const ACTIONS: Record<string, string> = {
  "customer.create": "Client ajouté", "customer.update": "Client modifié", "customer.delete": "Client supprimé", "customer.email": "E-mail au client",
  "payment.record": "Paiement reçu", "payment.cancel": "Paiement annulé", "restore.prepare": "Restauration préparée", "restore.cancel": "Restauration arrêtée",
  "license.create": "Licence vendue", "license.renew": "Licence renouvelée", "license.status": "État de la licence", "license.end_date": "Date de fin changée", "license.note": "Note de la licence", "license.billed": "Prix corrigé", "license.rotate_secret": "Nouvelle clé", "license.apply_plan_terms": "Conditions de la formule",
  "device.revoke": "PC libéré", "device.rename": "PC nommé", "plan.create": "Formule créée", "plan.update": "Formule modifiée",
  "release.create": "Version créée", "release.update": "Version modifiée", "release.file": "Fichier envoyé", "release.publish": "Version publiée", "release.block": "Version bloquée", "release.delete": "Brouillon supprimé", "release.auto_halt": "Version arrêtée par le serveur",
  "error.view_context": "Erreur consultée", "error.update": "Erreur rangée",
  "account.first_owner": "Premier compte", "account.create": "Personne ajoutée", "account.update": "Personne modifiée", "account.password_reset": "Mot de passe donné", "account.password_change": "Mot de passe changé", "account.2fa_on": "Double vérification activée", "account.2fa_off": "Double vérification enlevée", "system.retention": "Vieilles données effacées", "system.test_alert": "Essai d'alerte",
};
const WITHOUT_NAME = ["license", "device", "error_issue"]; // known by a long number only
const subject = (r: AuditRow) => r.customer_name || (WITHOUT_NAME.includes(r.target_type) ? r.target_id.slice(0, 8) : r.target_id);

/** Who did what in this panel. Never holds a password or a key. */
export default function AuditPage() {
  const [action, setAction] = useState("");
  const { query, rows, pager } = usePages("audit", auditApi.list, { action: action || undefined });
  return (
    <div className="space-y-5">
      <PageHeader title="Journal" description="Qui a fait quoi dans ce panneau, et quand." />
      <Select aria-label="Sujet" className="sm:max-w-56" value={action} onChange={(e) => setAction(e.target.value)}>{Object.entries(SUBJECTS).map(([key, name]) => <option key={key} value={key}>{name}</option>)}</Select>
      <RecordTable query={query} rows={rows} rowKey={(r) => r.id} empty="Rien pour ce sujet." columns={[
        { title: "Quand", cell: (r) => formatMoment(r.at) },
        { title: "Qui", cell: (r) => (r.actor === "system" ? "Le serveur" : r.actor) },
        { title: "Action", cell: (r) => ACTIONS[r.action] ?? r.action },
        { title: "Sur quoi", cell: (r) => <div className="whitespace-normal md:min-w-64 text-muted-foreground" title={`${r.target_id} ${auditDetails(r.action, r.detail)}`}>{[subject(r), auditDetails(r.action, r.detail)].filter(Boolean).join(", ")}</div> },
      ]} />
      {pager}
    </div>
  );
}
