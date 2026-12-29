import type { ReactNode } from "react";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";

interface Props { title: string; description?: string; close?: string; onClose: () => void; children: ReactNode }

/** Something shown once. Closing takes a deliberate click, not a click beside the window. */
export function InfoDialog({ title, description, close = "Fermer", onClose, children }: Props) {
  return (
    <Dialog open>
      <DialogContent showCloseButton={false} className="max-h-[90vh] grid-cols-[minmax(0,1fr)] overflow-y-auto sm:max-w-lg" {...(description ? {} : { "aria-describedby": undefined })}>
        <DialogHeader><DialogTitle>{title}</DialogTitle>{description && <DialogDescription>{description}</DialogDescription>}</DialogHeader>
        {children}
        <DialogFooter><Button onClick={onClose}>{close}</Button></DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
