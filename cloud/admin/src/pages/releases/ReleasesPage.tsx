import { useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PageHeader } from "@/components/shared/PageHeader";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table";
import { releasesApi } from "@/services/api/admin";

export default function ReleasesPage() {
  const qc = useQueryClient();
  const [version, setVersion] = useState("");
  const fileRef = useRef<HTMLInputElement>(null);
  const [uploadFor, setUploadFor] = useState<string | null>(null);
  const { data } = useQuery({ queryKey: ["releases"], queryFn: releasesApi.list });
  const refresh = () => qc.invalidateQueries({ queryKey: ["releases"] });
  const create = useMutation({ mutationFn: () => releasesApi.create(version), onSuccess: () => { setVersion(""); refresh(); } });
  const act = useMutation({ mutationFn: (f: () => Promise<unknown>) => f(), onSuccess: refresh });
  return (
    <div className="space-y-4">
      <PageHeader title="Releases" description="Signed installers, staged rollout, auto-halt on error spikes." />
      <div className="flex gap-2 max-w-sm"><Input placeholder="New version, e.g. 1.1.0" value={version} onChange={(e) => setVersion(e.target.value)} /><Button onClick={() => create.mutate()} disabled={!version}>Create draft</Button></div>
      <input ref={fileRef} type="file" hidden onChange={(e) => { const f = e.target.files?.[0]; if (f && uploadFor) act.mutate(() => releasesApi.upload(uploadFor, f)); e.target.value = ""; }} />
      <Table>
        <TableHeader><TableRow><TableHead>Version</TableHead><TableHead>Status</TableHead><TableHead>Rollout</TableHead><TableHead>Files</TableHead><TableHead /></TableRow></TableHeader>
        <TableBody>
          {data?.map((r) => (
            <TableRow key={r.version}>
              <TableCell>{r.version} {r.is_security && <Badge>security</Badge>} {r.is_mandatory && <Badge variant="secondary">mandatory</Badge>}</TableCell>
              <TableCell>{r.status} {r.halted_at && <Badge variant="destructive" title={r.halt_reason}>auto-halted</Badge>}</TableCell>
              <TableCell>{r.rollout_percent}%</TableCell>
              <TableCell>{r.files.map((f) => f.name).join(", ") || "-"}</TableCell>
              <TableCell className="space-x-1">
                {r.status === "draft" && <><Button size="sm" variant="outline" onClick={() => { setUploadFor(r.version); fileRef.current?.click(); }}>Upload</Button><Button size="sm" onClick={() => act.mutate(() => releasesApi.publish(r.version))}>Publish</Button></>}
                {r.status === "published" && <><Button size="sm" variant="outline" onClick={() => act.mutate(() => releasesApi.setRollout(r.version, r.rollout_percent === 0 ? 100 : 0))}>{r.rollout_percent === 0 ? "Resume" : "Pause"}</Button><Button size="sm" variant="destructive" onClick={() => act.mutate(() => releasesApi.block(r.version))}>Block</Button></>}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  );
}
