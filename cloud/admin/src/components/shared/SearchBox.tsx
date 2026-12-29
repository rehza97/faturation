import { Input } from "@/components/ui/input";

export function SearchBox({ value, onChange, placeholder = "Rechercher" }: { value: string; onChange: (text: string) => void; placeholder?: string }) {
  return <Input type="search" aria-label={placeholder} placeholder={placeholder} className="max-w-xs bg-card" value={value} onChange={(e) => onChange(e.target.value)} />;
}
