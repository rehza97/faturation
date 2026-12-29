import { useQuery } from "@tanstack/react-query";
import { Check } from "lucide-react";
import { Link } from "react-router-dom";
import { Section } from "@/components/shared/Section";
import { Button } from "@/components/ui/button";
import { plansApi } from "@/services/api/plans";

/** On a new server nothing waits yet: the way to the first sale instead of empty lists. */
export function FirstSteps({ customers }: { customers: number }) {
  const plans = useQuery({ queryKey: ["plans"], queryFn: plansApi.list });
  const steps = [
    { name: "Créez une formule", text: "Combien de PC, pour combien de temps, à quel prix.", to: "/plans", isDone: !!plans.data?.length },
    { name: "Ajoutez un client", text: "Le nom du magasin et son téléphone.", to: "/customers", isDone: customers > 0 },
    { name: "Vendez-lui une licence", text: "La clé s'affiche une fois : vous l'envoyez, il active son PC.", to: "/licenses?sell=new", isDone: false },
  ];
  const next = steps.findIndex((s) => !s.isDone);
  return (
    <Section title="Pour votre première vente">
      <ol className="divide-y rounded-lg border bg-card">
        {steps.map((s, i) => (
          <li key={s.name} className="flex items-center gap-4 px-5 py-4">
            <span className="flex size-7 shrink-0 items-center justify-center rounded-md bg-secondary text-sm font-semibold">{s.isDone ? <Check aria-label="Fait" className="size-4 text-good" /> : i + 1}</span>
            <div className="min-w-0 flex-1"><div className="font-semibold">{s.name}</div><div className="text-sm text-muted-foreground">{s.text}</div></div>
            {i === next && <Button asChild><Link to={s.to}>Commencer</Link></Button>}
          </li>
        ))}
      </ol>
    </Section>
  );
}
