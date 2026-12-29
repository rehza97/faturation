import axios from "axios";

/** What the server refuses, in words the person can act on. */
const TEXTS: Record<string, string> = {
  customer_exists: "Un client porte déjà ce nom.",
  customer_has_licenses: "Ce client a une licence : il ne peut plus être supprimé.",
  license_is_perpetual: "Cette licence n'a pas de fin.",
  license_has_no_plan: "Cette licence n'a pas de formule.",
  plan_inactive: "Cette formule n'est plus vendue.",
  customer_has_no_email: "Il n'y a pas d'adresse e-mail dans la fiche de ce client.",
  mail_not_configured: "Ce serveur ne sait pas encore envoyer d'e-mail (voir deploy/README.md).",
  mail_failed: "L'e-mail n'est pas parti. Envoyez le message autrement.",
  payment_already_cancelled: "Ce paiement est déjà annulé.",
  backup_not_found: "Cette sauvegarde n'existe plus.",
  backup_damaged: "Ce fichier est abîmé : choisissez une autre sauvegarde.",
  no_alert_channel: "Aucun canal d'alerte n'est réglé (voir deploy/README.md).",
  email_taken: "Cette adresse e-mail a déjà un compte.",
  last_owner: "Il faut toujours au moins un propriétaire actif.",
  use_own_password_change: "Changez votre propre mot de passe dans Mon compte.",
  wrong_password: "Le mot de passe actuel n'est pas le bon.",
  second_factor_required: "Activez d'abord la double vérification dans Mon compte.",
  release_not_draft: "Une version publiée ne se supprime pas ; vous pouvez la bloquer.",
  "a plan with this name already exists": "Une formule porte déjà ce nom.",
  "version already exists": "Cette version existe déjà.",
  "upload an installer first": "Envoyez d'abord le fichier d'installation.",
  file_not_installer: "Ce fichier n'est pas l'installateur de Facturation & Caisse.",
  installer_other_version: "Cet installateur porte un autre numéro que cette version.",
  installer_for_testers: "Cet installateur est pour les testeurs : il marche sans clé. N'en donnez pas aux magasins.",
  "unsafe file name": "Nom de fichier refusé : lettres, chiffres, points et tirets seulement.",
  "invalid email or password": "E-mail ou mot de passe incorrect.",
  "account disabled": "Ce compte est bloqué.",
  "invalid code": "Code incorrect.",
  "invalid or expired token": "Trop de temps a passé : recommencez.",
  "invalid bootstrap token": "Le code d'installation n'est pas le bon.",
  "first admin already created": "Le premier compte existe déjà : connectez-vous.",
  "insufficient role": "Votre rôle ne permet pas cette action.",
  "network address not allowed for the admin panel": "Cette connexion internet n'est pas autorisée.",
  "file too large": "Le fichier est trop gros.",
};

const BY_STATUS: Record<number, string> = {
  413: "Le fichier est trop gros.",
  422: "Une valeur est vide ou n'est pas valable.",
  429: "Trop d'essais. Attendez une minute.",
  502: "Le serveur ne répond pas pour le moment. Réessayez dans un instant.",
  503: "Le serveur ne répond pas pour le moment. Réessayez dans un instant.",
  504: "Le serveur ne répond pas pour le moment. Réessayez dans un instant.",
};

/** The sentence to show for anything that went wrong while talking to the server. */
export function errorText(error: unknown): string {
  if (!axios.isAxiosError(error)) return "Une erreur inattendue s'est produite.";
  if (!error.response) return "Le serveur ne répond pas. Vérifiez la connexion internet.";
  const detail: unknown = error.response.data?.detail;
  const code = typeof detail === "string" ? detail : (detail as { code?: string } | undefined)?.code;
  return (code && TEXTS[code]) || BY_STATUS[error.response.status] || `Le serveur a refusé (erreur ${error.response.status}).`;
}
