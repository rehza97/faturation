import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PageHeader } from "@/components/shared/PageHeader";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { customersApi } from "@/services/api/customers";

/** The paying clients (shops) who hold licences. Not the shop's own retail customers. */
export default function CustomersPage() {
  const qc = useQueryClient();
  const [name, setName] = useState("");
  const [contact, setContact] = useState("");
  const { data } = useQuery({ queryKey: ["customers"], queryFn: customersApi.list });
  const create = useMutation({ mutationFn: () => customersApi.create(name, contact), onSuccess: () => { setName(""); setContact(""); qc.invalidateQueries({ queryKey: ["customers"] }); } });
  return (
    <div className="space-y-4">
      <PageHeader title="Customers" description="Businesses that buy a licence." />
      <div className="flex gap-2 max-w-2xl">
        <Input placeholder="Business name" value={name} onChange={(e) => setName(e.target.value)} />
        <Input placeholder="Contact (phone / email)" value={contact} onChange={(e) => setContact(e.target.value)} />
        <Button onClick={() => create.mutate()} disabled={name.trim().length < 2}>Add</Button>
      </div>
      <Table>
        <TableHeader><TableRow><TableHead>Business</TableHead><TableHead>Contact</TableHead><TableHead>Status</TableHead></TableRow></TableHeader>
        <TableBody>{data?.map((c) => <TableRow key={c.customer_id}><TableCell>{c.business_name}</TableCell><TableCell>{c.contact || "-"}</TableCell><TableCell>{c.status}</TableCell></TableRow>)}</TableBody>
      </Table>
    </div>
  );
}
