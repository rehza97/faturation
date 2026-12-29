import { useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate } from "react-router-dom";
import { toast } from "sonner";
import { Field } from "@/components/shared/Field";
import { FormDialog } from "@/components/shared/FormDialog";
import { Contact } from "@/components/shared/Contact";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { RowActions } from "@/components/shared/RowActions";
import { SearchBox } from "@/components/shared/SearchBox";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { useAuth } from "@/features/auth/hooks/useAuth";
import { usePages } from "@/hooks/usePages";
import { formatDate } from "@/lib/format";
import { customersApi, type Customer, type CustomerFields } from "@/services/api/customers";
import { canSell } from "@/types/user";

const EMPTY: CustomerFields = { business_name: "", contact: "", city: "", note: "" };

function CustomerDialog({ customer, onClose }: { customer: Customer | null; onClose: () => void }) {
  const qc = useQueryClient();
  const [fields, setFields] = useState<CustomerFields>(() => (customer ? { business_name: customer.business_name, contact: customer.contact, city: customer.city, note: customer.note } : EMPTY));
  const save = useMutation({
    mutationFn: () => (customer ? customersApi.update(customer.customer_id, fields) : customersApi.create(fields)),
    onSuccess: () => { toast.success("Client enregistré."); void qc.invalidateQueries(); onClose(); },
  });
  const set = (change: Partial<CustomerFields>) => setFields({ ...fields, ...change });
  return (
    <FormDialog title={customer ? "Modifier le client" : "Nouveau client"} submit="Enregistrer" busy={save.isPending} disabled={fields.business_name.trim().length < 2} onSubmit={() => save.mutate()} onClose={onClose}>
      <Field label="Nom du magasin"><Input autoFocus maxLength={120} value={fields.business_name} onChange={(e) => set({ business_name: e.target.value })} /></Field>
      <Field label="Téléphone et e-mail" help="Exemple : 0550 12 34 56, magasin@exemple.dz. Servent à envoyer la clé et les rappels."><Input maxLength={200} value={fields.contact} onChange={(e) => set({ contact: e.target.value })} /></Field>
      <Field label="Ville"><Input maxLength={80} value={fields.city} onChange={(e) => set({ city: e.target.value })} /></Field>
      <Field label="Note"><Textarea maxLength={1000} value={fields.note} onChange={(e) => set({ note: e.target.value })} /></Field>
    </FormDialog>
  );
}

/** The shops that buy a licence. Not the shop's own clients. */
export default function CustomersPage() {
  const { user } = useAuth();
  const nav = useNavigate();
  const qc = useQueryClient();
  const [typed, setTyped] = useState("");
  const [edited, setEdited] = useState<Customer | "new" | null>(null);
  const [removed, setRemoved] = useState<Customer | null>(null);
  const { query, rows, pager } = usePages("customers", customersApi.list, { q: typed });
  const remove = useMutation({ mutationFn: (id: string) => customersApi.remove(id), onSuccess: () => { toast.success("Client supprimé."); void qc.invalidateQueries(); }, onSettled: () => setRemoved(null) });
  const sells = canSell(user?.role);

  return (
    <div className="space-y-5">
      <PageHeader title="Clients" description="Les magasins qui achètent une licence." actions={sells && <Button onClick={() => setEdited("new")}>Nouveau client</Button>} />
      <SearchBox value={typed} onChange={setTyped} placeholder="Nom, ville ou téléphone" />
      <RecordTable query={query} rows={rows} rowKey={(c) => c.customer_id}
        empty={typed ? "Aucun client ne correspond." : "Aucun client. Commencez par en ajouter un."} columns={[
          { title: "Magasin", cell: (c) => <><Link className="font-semibold underline" to={`/shops/${c.customer_id}`}>{c.business_name}</Link>{c.note && <div className="max-w-72 truncate text-xs text-muted-foreground" title={c.note}>{c.note}</div>}</> },
          { title: "Contact", cell: (c) => <Contact value={c.contact} /> },
          { title: "Ville", cell: (c) => c.city || "-" },
          { title: "Depuis", cell: (c) => formatDate(c.created_at) },
          { title: "Licences", cell: (c) => c.licenses },
          { title: "", className: "text-right", cell: (c) => sells && (
            <RowActions of={c.business_name} main={{ label: "Vendre une licence", onClick: () => nav(`/licenses?sell=${c.customer_id}`) }}
              more={[{ label: "Modifier", onClick: () => setEdited(c) }, !c.licenses && { label: "Supprimer", danger: true, onClick: () => setRemoved(c) }]} />
          ) },
        ]} />
      {pager}
      {edited && <CustomerDialog customer={edited === "new" ? null : edited} onClose={() => setEdited(null)} />}
      {removed && <FormDialog danger title={`Supprimer ${removed.business_name} ?`} description="Sa fiche disparaît. Il n'a jamais eu de licence." submit="Supprimer" busy={remove.isPending} onSubmit={() => remove.mutate(removed.customer_id)} onClose={() => setRemoved(null)} />}
    </div>
  );
}
