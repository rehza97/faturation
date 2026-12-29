import { useState } from "react";
import { PageHeader } from "@/components/shared/PageHeader";
import { SearchBox } from "@/components/shared/SearchBox";
import { BackupList } from "./BackupList";

/** What the shops' programs sent, newest first. */
export default function BackupsPage() {
  const [typed, setTyped] = useState("");
  return (
    <div className="space-y-4">
      <PageHeader title="Sauvegardes" description="Chaque magasin activé envoie une sauvegarde par jour. Elles sont verrouillées avec le code du magasin." />
      <SearchBox value={typed} onChange={setTyped} placeholder="Client ou nom du PC" />
      <BackupList typed={typed} />
    </div>
  );
}
