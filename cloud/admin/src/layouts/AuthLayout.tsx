import { Outlet } from "react-router-dom";
import { Brand } from "@/components/shared/Brand";

/** The door of the panel: the navy of the menu, and one white sheet. */
export default function AuthLayout() {
  return (
    <div className="flex min-h-screen flex-col items-center gap-6 bg-sidebar px-4 pt-[16vh] pb-10">
      <div className="text-lg"><Brand /></div>
      <Outlet />
    </div>
  );
}
