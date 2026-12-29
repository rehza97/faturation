import { useState } from "react";
import { LogOut, Menu, X } from "lucide-react";
import { Navigate, NavLink, Outlet, useLocation } from "react-router-dom";
import { Brand } from "@/components/shared/Brand";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { useToday } from "@/hooks/useToday";
import { cn } from "@/lib/utils";
import { QuickFind } from "@/pages/customers/QuickFind";
import { ROLE_NAMES } from "@/types/user";
import { mayOpen, menuFor } from "./menu";

/** The menu, with how many shops and errors wait. */
function Navigation({ onLeave }: { onLeave: () => void }) {
  const { user } = useAuth();
  const { overview, shops } = useToday();
  const waiting: Record<string, number | undefined> = { "/shops": shops.data?.total, "/errors": overview.data?.open_errors };
  return (
    <nav aria-label="Menu" className="space-y-4" onClick={onLeave}>
      {menuFor(user?.role).map((group) => (
        <div key={group.title}>
          {group.title && <div className="px-2.5 pb-1 text-[0.8125rem] text-sidebar-foreground/70">{group.title}</div>}
          {group.entries.map(({ to, label, icon: Icon }) => (
            <NavLink key={to} to={to} end={to === "/"} className={({ isActive }) => cn("flex h-9 items-center gap-2.5 rounded-md px-2.5 text-sm md:h-8", isActive ? "bg-white font-semibold text-primary" : "hover:bg-white/10 hover:text-white")}>
              <Icon aria-hidden className="size-4 shrink-0" />{label}
              {!!waiting[to] && <span className="ml-auto min-w-5 rounded-sm bg-marker px-1 text-center text-xs font-semibold text-marker-foreground tabular-nums">{waiting[to]}<span className="sr-only"> à voir</span></span>}
            </NavLink>
          ))}
        </div>
      ))}
    </nav>
  );
}

export default function DashboardLayout() {
  const { user, logout } = useAuth();
  const { pathname } = useLocation();
  const [open, setOpen] = useState(false); // the menu on a telephone
  const mustEnroll = !!user?.must_enroll_2fa;

  if (mustEnroll && pathname !== "/account") return <Navigate to="/account" replace />;
  if (!mayOpen(pathname, user?.role)) return <Navigate to="/" replace />;
  return (
    <div className="min-h-screen md:grid md:grid-cols-[15rem_minmax(0,1fr)]">
      <aside className="sticky top-0 z-30 flex max-h-screen flex-col bg-sidebar text-sidebar-foreground md:h-screen">
        <div className="flex h-14 shrink-0 items-center justify-between px-4">
          <Brand />
          <button type="button" aria-label={open ? "Fermer le menu" : "Ouvrir le menu"} aria-expanded={open} className="-mr-2 rounded-md p-2.5 text-white md:hidden" onClick={() => setOpen(!open)}>{open ? <X className="size-5" /> : <Menu className="size-5" />}</button>
        </div>
        <div className={cn("min-h-0 flex-1 flex-col md:flex", open ? "flex" : "hidden")}>
          <div className="flex-1 overflow-y-auto [scrollbar-color:rgb(255_255_255/0.3)_transparent] [scrollbar-width:thin] px-2.5 pt-1 pb-4">{!mustEnroll && <Navigation onLeave={() => setOpen(false)} />}</div>
          <div className="flex items-center gap-2 border-t border-white/15 px-4 py-3 text-sm">
            <div className="min-w-0 flex-1"><div className="truncate font-semibold text-white">{user?.name || user?.email}</div><div className="text-[0.8125rem] text-sidebar-foreground/80">{user && ROLE_NAMES[user.role]}</div></div>
            <button type="button" onClick={logout} aria-label="Quitter" title="Quitter" className="rounded-md p-2 hover:bg-white/10 hover:text-white"><LogOut className="size-4" /></button>
          </div>
        </div>
      </aside>
      <div className="min-w-0">
        {!mustEnroll && <div className="mx-auto w-full max-w-[90rem] px-4 pt-4 sm:px-8 sm:pt-5"><QuickFind /></div>}
        <main className="mx-auto w-full max-w-[90rem] px-4 pt-5 pb-16 sm:px-8"><Outlet /></main>
      </div>
    </div>
  );
}
