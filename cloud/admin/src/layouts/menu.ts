import { Archive, BadgeCheck, CircleUser, ClipboardList, House, KeyRound, LogIn, Monitor, Package, RotateCcw, Store, Tags, TriangleAlert, Users, Wallet, type LucideIcon } from "lucide-react";
import { canSell, canSupport, isOwner, type Role } from "@/types/user";

export interface Entry { to: string; label: string; icon: LucideIcon; allowed?: (role?: Role) => boolean }

/** The menu of the panel, in the order of the work: today, selling, helping, the program, this panel. */
const GROUPS: { title: string; entries: Entry[] }[] = [
  { title: "", entries: [{ to: "/", label: "Aujourd'hui", icon: House }] },
  { title: "Ventes", entries: [
    { to: "/customers", label: "Clients", icon: Users },
    { to: "/licenses", label: "Licences", icon: KeyRound },
    { to: "/payments", label: "Paiements", icon: Wallet, allowed: canSell },
    { to: "/plans", label: "Formules", icon: Tags },
  ] },
  { title: "Magasins", entries: [
    { to: "/shops", label: "Magasins en service", icon: Store },
    { to: "/devices", label: "PC activés", icon: Monitor },
    { to: "/backups", label: "Sauvegardes", icon: Archive, allowed: canSupport },
    { to: "/restores", label: "Restaurations", icon: RotateCcw, allowed: canSupport },
  ] },
  { title: "Programme", entries: [
    { to: "/releases", label: "Versions", icon: Package, allowed: isOwner },
    { to: "/errors", label: "Erreurs", icon: TriangleAlert, allowed: canSupport },
  ] },
  { title: "Administration", entries: [
    { to: "/team", label: "Équipe", icon: BadgeCheck, allowed: isOwner },
    { to: "/logins", label: "Connexions", icon: LogIn, allowed: isOwner },
    { to: "/audit", label: "Journal", icon: ClipboardList, allowed: isOwner },
    { to: "/account", label: "Mon compte", icon: CircleUser },
  ] },
];

/** False for a page of the menu that is not for this role, typed or kept as a bookmark. */
export const mayOpen = (pathname: string, role?: Role) => {
  const entry = GROUPS.flatMap((g) => g.entries).find((e) => e.to === pathname);
  return !entry?.allowed || entry.allowed(role);
};

/** What this role may open; the server refuses the rest anyway. */
export const menuFor = (role?: Role) =>
  GROUPS.map((g) => ({ ...g, entries: g.entries.filter((e) => !e.allowed || e.allowed(role)) })).filter((g) => g.entries.length > 0);
