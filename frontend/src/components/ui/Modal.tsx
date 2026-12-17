'use client';

import * as Dialog from '@radix-ui/react-dialog';
import { useId, type ReactNode } from 'react';

// Prototype `.modal` and `.box` on Radix Dialog (focus trap, escape, labels).
// The title is the dialog's accessible name; the body is its description.
// Each dialog has a description id of its own: a prompt can open over another
// dialog, and two elements with one id would give both the same description.

export function Modal({ open, onOpenChange, title, description, children }: { open: boolean; onOpenChange: (open: boolean) => void; title: string; description?: string; children: ReactNode }) {
  const descriptionId = useId();
  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-40 bg-scrim" />
        <Dialog.Content
          className="fixed top-1/2 left-1/2 z-50 max-h-[86vh] w-[calc(100%-32px)] max-w-[560px] -translate-x-1/2 -translate-y-1/2 overflow-auto rounded-overlay border border-line bg-surface p-6 text-fg shadow-lg"
          aria-describedby={description === undefined ? undefined : descriptionId}
        >
          <Dialog.Title className="mb-2 text-title">{title}</Dialog.Title>
          {description !== undefined ? (
            <Dialog.Description id={descriptionId} className="mb-3 text-muted">
              {description}
            </Dialog.Description>
          ) : null}
          {children}
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
