import { useState } from "react";
import { Menu } from "lucide-react";
import { Navigate, NavLink, Outlet, useLocation } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { canSell, canSupport, isOwner, ROLE_NAMES, type Role } from "@/types/user";

interface Entry { to: string; label: string; allowed?: (role?: Role) => boolean }

const GROUPS: { title: string; entries: Entry[] }[] = [
  { title: "Ventes", entries: [{ to: "/", label: "Accueil" }, { to: "/customers", label: "Clients" }, { to: "/licenses", label: "Licences" }, { to: "/payments", label: "Paiements", allowed: canSell }, { to: "/plans", label: "Formules" }] },
  { title: "Magasins", entries: [{ to: "/shops", label: "Magasins en service" }, { to: "/devices", label: "PC activés" }, { to: "/backups", label: "Sauvegardes", allowed: canSupport }, { to: "/restores", label: "Restaurations", allowed: canSupport }] },
  { title: "Programme", entries: [{ to: "/releases", label: "Versions", allowed: isOwner }, { to: "/errors", label: "Erreurs", allowed: canSupport }] },
  { title: "Administration", entries: [{ to: "/team", label: "Équipe", allowed: isOwner }, { to: "/logins", label: "Connexions", allowed: isOwner }, { to: "/audit", label: "Journal", allowed: isOwner }, { to: "/account", label: "Mon compte" }] },
];

export default function DashboardLayout() {
  const { user, logout } = useAuth();
  const { pathname } = useLocation();
  const [open, setOpen] = useState(false); // the menu on a telephone

  const groups = GROUPS.map((g) => ({ ...g, entries: g.entries.filter((e) => !e.allowed || e.allowed(user?.role)) })).filter((g) => g.entries.length > 0);
  if (user?.must_enroll_2fa && pathname !== "/account") return <Navigate to="/account" replace />;
  return (
    <div className="flex min-h-screen flex-col md:flex-row">
      <aside className="bg-brand-navy p-3 text-white md:w-56 md:shrink-0 md:p-4">
        <div className="flex items-center justify-between">
          <span className="px-3 font-semibold">Facturation &amp; Caisse</span>
          <button type="button" aria-label="Menu" aria-expanded={open} className="rounded p-2 md:hidden" onClick={() => setOpen(!open)}><Menu className="size-5" /></button>
        </div>
        <nav className={`${open ? "block" : "hidden"} mt-4 space-y-5 md:block`} onClick={() => setOpen(false)}>
          {groups.map((g) => (
            <div key={g.title}>
              <div className="px-3 pb-1 text-xs text-white/60">{g.title}</div>
              {g.entries.map((e) => (
                <NavLink key={e.to} to={e.to} end={e.to === "/"} className={({ isActive }) => `block rounded-md px-3 py-1.5 text-sm ${isActive ? "bg-white font-medium text-brand-navy" : "hover:bg-white/10"}`}>{e.label}</NavLink>
              ))}
            </div>
          ))}
        </nav>
      </aside>
      <div className="min-w-0 flex-1">
        <header className="flex items-center justify-end gap-3 border-b bg-card px-4 py-2 text-sm sm:px-6">
          <span className="truncate text-muted-foreground">{user?.name || user?.email} ({user && ROLE_NAMES[user.role]})</span>
          <Button variant="outline" size="sm" onClick={logout}>Quitter</Button>
        </header>
        <main className="p-4 sm:p-6"><Outlet /></main>
      </div>
    </div>
  );
}
