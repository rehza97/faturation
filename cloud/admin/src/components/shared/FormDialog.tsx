import type { FormEvent, ReactNode } from "react";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";

interface Props {
  title: string;
  description?: string;
  submit: string;
  /** The word that leaves without doing anything; another one where the action itself cancels something. */
  leave?: string;
  /** True for an action that takes something away. */
  danger?: boolean;
  busy?: boolean;
  disabled?: boolean;
  onSubmit: () => void;
  onClose: () => void;
  children?: ReactNode;
}

/** One question or one small form in a window. Without children it asks for a confirmation. */
export function FormDialog({ title, description, submit, leave = "Annuler", danger, busy, disabled, onSubmit, onClose, children }: Props) {
  const send = (e: FormEvent) => { e.preventDefault(); onSubmit(); };
  return (
    <Dialog open onOpenChange={(open) => { if (!open && !busy) onClose(); }}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-lg" {...(description ? {} : { "aria-describedby": undefined })}>
        <DialogHeader><DialogTitle>{title}</DialogTitle>{description && <DialogDescription>{description}</DialogDescription>}</DialogHeader>
        <form onSubmit={send} className="space-y-4">
          {children}
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={busy}>{leave}</Button>
            <Button type="submit" variant={danger ? "destructive" : "default"} disabled={busy || disabled}>{busy ? "Un instant..." : submit}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
