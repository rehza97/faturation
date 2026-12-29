import { useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { Field } from "@/components/shared/Field";
import { FormDialog } from "@/components/shared/FormDialog";
import { PageHeader } from "@/components/shared/PageHeader";
import { RecordTable } from "@/components/shared/RecordTable";
import { RowActions } from "@/components/shared/RowActions";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { formatDate, formatSize, plural } from "@/lib/format";
import { releasesApi, type Release, type ReleaseFields } from "@/services/api/admin";

const STATUS: Record<Release["status"], { name: string; variant: "secondary" | "success" | "destructive" }> = {
  draft: { name: "Brouillon", variant: "secondary" }, published: { name: "Publiée", variant: "success" }, blocked: { name: "Bloquée", variant: "destructive" },
};
const FAILURES = ["install_failed", "download_failed"];

function ReleaseDialog({ release, onClose }: { release: Release | null; onClose: () => void }) {
  const qc = useQueryClient();
  const [version, setVersion] = useState(release?.version ?? "");
  const [fields, setFields] = useState<ReleaseFields>(() => (release ? { notes: release.notes, is_security: release.is_security, is_mandatory: release.is_mandatory, rollout_percent: release.rollout_percent } : { notes: "", is_security: false, is_mandatory: false, rollout_percent: 100 }));
  const set = (change: Partial<ReleaseFields>) => setFields({ ...fields, ...change });
  const save = useMutation({ mutationFn: () => (release ? releasesApi.update(release.version, fields) : releasesApi.create(version.trim(), fields)), onSuccess: () => { toast.success("Version enregistrée."); void qc.invalidateQueries({ queryKey: ["releases"] }); onClose(); } });
  return (
    <FormDialog title={release ? `Version ${release.version}` : "Nouvelle version"} submit="Enregistrer" busy={save.isPending} onSubmit={() => save.mutate()} onClose={onClose}>
      {!release && <Field label="Numéro" help="Le même que dans le programme, en trois nombres."><Input autoFocus required pattern="\s*\d{1,4}\.\d{1,4}\.\d{1,4}\s*" title="Trois nombres, par exemple 0.1.4" placeholder="0.1.4" value={version} onChange={(e) => setVersion(e.target.value)} /></Field>}
      <Field label="Ce qui change" help="Le client lit ce texte avant d'installer."><Textarea maxLength={5000} value={fields.notes} onChange={(e) => set({ notes: e.target.value })} /></Field>
      <Field label="Part des PC qui la reçoivent (%)" help="Commencez par exemple par 10, puis passez à 100. À 0, plus personne ne la reçoit."><Input type="number" min={0} max={100} required value={fields.rollout_percent} onChange={(e) => set({ rollout_percent: e.target.valueAsNumber })} /></Field>
      <div className="space-y-2 text-sm">
        <label className="flex items-center gap-2"><input type="checkbox" checked={fields.is_security} onChange={(e) => set({ is_security: e.target.checked })} />Correction de sécurité (donnée même aux licences terminées)</label>
        <label className="flex items-center gap-2"><input type="checkbox" checked={fields.is_mandatory} onChange={(e) => set({ is_mandatory: e.target.checked })} />Obligatoire</label>
      </div>
    </FormDialog>
  );
}

type Question = { step: "publish" | "block" | "delete"; release: Release };
const QUESTIONS: Record<Question["step"], { title: (v: string) => string; text: string; submit: string; danger?: boolean; act: (v: string) => Promise<unknown>; done: string }> = {
  publish: { title: (v) => `Publier la version ${v} ?`, text: "Les PC activés la verront à leur prochaine recherche. Installez-la d'abord vous-même sur un PC.", submit: "Publier", act: releasesApi.publish, done: "Version publiée." },
  block: { title: (v) => `Bloquer la version ${v} ?`, text: "Plus aucun PC ne la recevra, et elle ne pourra pas être publiée à nouveau ici. Ceux qui l'ont déjà la gardent.", submit: "Bloquer", danger: true, act: releasesApi.block, done: "Version bloquée." },
  delete: { title: (v) => `Supprimer le brouillon ${v} ?`, text: "Son fichier est supprimé aussi.", submit: "Supprimer", danger: true, act: releasesApi.remove, done: "Brouillon supprimé." },
};

/** New versions of the program: file, text, who receives it, and how the installations went. */
export default function ReleasesPage() {
  const qc = useQueryClient();
  const picker = useRef<HTMLInputElement>(null);
  const [target, setTarget] = useState("");
  const [percent, setPercent] = useState(0);
  const [edited, setEdited] = useState<Release | "new" | null>(null);
  const [question, setQuestion] = useState<Question | null>(null);
  const query = useQuery({ queryKey: ["releases"], queryFn: releasesApi.list });
  const refresh = () => void qc.invalidateQueries({ queryKey: ["releases"] });
  const upload = useMutation({ mutationFn: (file: File) => releasesApi.upload(target, file, setPercent), onSuccess: () => { toast.success("Fichier reçu."); refresh(); } });
  const answer = useMutation({ mutationFn: ({ step, release }: Question) => QUESTIONS[step].act(release.version), onSuccess: (_, q) => { toast.success(QUESTIONS[q.step].done); refresh(); }, onSettled: () => setQuestion(null) });
  const pickFile = (r: Release) => { setTarget(r.version); picker.current?.click(); };
  const asked = question && QUESTIONS[question.step];

  return (
    <div className="space-y-5">
      <PageHeader title="Versions" description="Les mises à jour du programme pour les PC activés." actions={<Button onClick={() => setEdited("new")}>Nouvelle version</Button>} />
      <input ref={picker} type="file" accept=".exe" hidden onChange={(e) => { const file = e.target.files?.[0]; if (file) { setPercent(0); upload.mutate(file); } e.target.value = ""; }} />
      <RecordTable query={query} rows={query.data} rowKey={(r) => r.version} empty="Aucune version. Créez-en une, envoyez son fichier, puis publiez-la." columns={[
        { title: "Version", cell: (r) => <><div className="font-semibold">{r.version}</div><div className="space-x-1">{r.is_security && <Badge variant="outline">Sécurité</Badge>}{r.is_mandatory && <Badge variant="outline">Obligatoire</Badge>}</div></> },
        { title: "État", cell: (r) => <><Badge variant={STATUS[r.status].variant}>{STATUS[r.status].name}</Badge> {r.halted_at && <Badge variant="destructive" title={r.halt_reason}>Arrêtée : trop d'erreurs</Badge>}<div className="text-xs text-muted-foreground">{formatDate(r.released_at, "")}</div></> },
        { title: "Reçue par", cell: (r) => `${r.rollout_percent} % des PC` },
        { title: "Installations", cell: (r) => { const failed = FAILURES.reduce((n, step) => n + (r.steps[step] ?? 0), 0); return <>{plural(r.steps.installed ?? 0, "réussie")}{failed > 0 && <span className="text-destructive">, {plural(failed, "échec")}</span>}</>; } },
        { title: "Fichier", cell: (r) => (upload.isPending && target === r.version ? `Envoi ${percent} %` : r.files.map((f) => <div key={f.name} title={`SHA-256 ${f.sha256}`}>{f.name} <span className="text-muted-foreground">({formatSize(f.size)})</span></div>)) },
        { title: "", className: "text-right", cell: (r) => (
          <RowActions of={`la version ${r.version}`}
            main={r.status === "draft" && (r.files.length ? { label: "Publier", disabled: upload.isPending, onClick: () => setQuestion({ step: "publish", release: r }) } : { label: "Envoyer le fichier", disabled: upload.isPending, onClick: () => pickFile(r) })}
            more={[
              r.status !== "blocked" && { label: "Modifier", onClick: () => setEdited(r) },
              r.status === "draft" && r.files.length > 0 && { label: "Remplacer le fichier", disabled: upload.isPending, onClick: () => pickFile(r) },
              r.status === "draft" && { label: "Supprimer", danger: true, disabled: upload.isPending, onClick: () => setQuestion({ step: "delete", release: r }) },
              r.status === "published" && { label: "Bloquer", danger: true, onClick: () => setQuestion({ step: "block", release: r }) },
            ]} />
        ) },
      ]} />
      {edited && <ReleaseDialog release={edited === "new" ? null : edited} onClose={() => setEdited(null)} />}
      {question && asked && <FormDialog title={asked.title(question.release.version)} description={asked.text} submit={asked.submit} danger={asked.danger} busy={answer.isPending} onSubmit={() => answer.mutate(question)} onClose={() => setQuestion(null)} />}
    </div>
  );
}
