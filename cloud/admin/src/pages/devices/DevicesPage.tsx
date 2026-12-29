import { useState } from "react";
import { PageHeader } from "@/components/shared/PageHeader";
import { SearchBox } from "@/components/shared/SearchBox";
import { DeviceList } from "./DeviceList";

/** Activated PCs. Freeing one gives its place back; the data on that PC is untouched. */
export default function DevicesPage() {
  const [typed, setTyped] = useState("");
  return (
    <div className="space-y-4">
      <PageHeader title="PC activés" description="Les ordinateurs qui utilisent une licence." />
      <SearchBox value={typed} onChange={setTyped} placeholder="Client, nom du PC ou numéro" />
      <DeviceList typed={typed} />
    </div>
  );
}
