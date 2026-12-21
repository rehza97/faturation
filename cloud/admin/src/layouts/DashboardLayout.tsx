import { NavLink, Outlet } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { useAuth } from "@/features/auth/hooks/useAuth";

const NAV = [
  ["/", "Health"], ["/customers", "Customers"], ["/licenses", "Licenses"], ["/devices", "Devices"],
  ["/shops", "Shops"], ["/backups", "Backups"], ["/restores", "Restores"], ["/plans", "Plans"], ["/releases", "Releases"], ["/errors", "Errors"], ["/security", "Security"], ["/audit", "Audit"],
];

export default function DashboardLayout() {
  const { user, logout } = useAuth();
  return (
    <div className="flex min-h-screen">
      <aside className="w-56 border-r p-4 space-y-1">
        <div className="mb-4 font-semibold">Facturation Admin</div>
        {NAV.map(([to, label]) => (
          <NavLink key={to} to={to} end={to === "/"} className={({ isActive }) => `block rounded px-3 py-2 text-sm ${isActive ? "bg-primary text-primary-foreground" : "hover:bg-muted"}`}>{label}</NavLink>
        ))}
      </aside>
      <div className="flex-1">
        <header className="flex items-center justify-between border-b p-4">
          <span className="text-sm text-muted-foreground">{user?.email}</span>
          <Button variant="outline" size="sm" onClick={logout}>Sign out</Button>
        </header>
        <main className="p-6"><Outlet /></main>
      </div>
    </div>
  );
}

