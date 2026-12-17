'use client';

import { createContext, useContext, useId, type InputHTMLAttributes, type ReactNode, type SelectHTMLAttributes, type TextareaHTMLAttributes } from 'react';

import { useT } from '@/shared/i18n/LocaleProvider';
import { cn } from '@/shared/utils/cn';

// Prototype `.field`: label, control, hint, error. Placeholders render as
// dim hints (playbook 6.5) through the base styles below; the copy comes in
// from the catalog through props. shadcn/ui's Input: 36px, 12px sides, the md
// radius, `body`, shadow-xs, and a boundary at 3:1 against the card (WCAG
// 1.4.11, --line-strong in theme.css).

export const controlClass =
  'h-9 w-full min-w-0 rounded-control border border-line-strong bg-surface px-3 text-body shadow-xs placeholder:text-muted disabled:cursor-not-allowed disabled:opacity-50 aria-invalid:border-negative';

/**
 * What a field tells the control inside it: which texts describe it, whether
 * its value was refused and whether it must be filled in. A screen reader
 * reads the hint and the error when the control takes focus only if the
 * control points at them (WCAG 1.3.1, 3.3.1, 3.3.2).
 */
interface FieldControl {
  describedBy: string | undefined;
  invalid: boolean;
  required: boolean;
}

const FieldControlContext = createContext<FieldControl | null>(null);

interface ControlAria {
  'aria-describedby'?: string;
  'aria-invalid'?: InputHTMLAttributes<HTMLInputElement>['aria-invalid'];
  'aria-required'?: InputHTMLAttributes<HTMLInputElement>['aria-required'];
}

/**
 * The attributes a control takes from the field around it. A control built
 * from a plain element spreads these; what the caller set itself wins.
 */
export function useFieldControl(own: ControlAria = {}): ControlAria {
  const field = useContext(FieldControlContext);
  if (field === null) return own;
  return {
    'aria-describedby': own['aria-describedby'] ?? field.describedBy,
    'aria-invalid': own['aria-invalid'] ?? (field.invalid ? true : undefined),
    'aria-required': own['aria-required'] ?? (field.required ? true : undefined),
  };
}

export function Field({ id, label, hint, error, required = false, children }: { id: string; label: string; hint?: string; error?: string; required?: boolean; children: ReactNode }) {
  const t = useT();
  const hintId = `${id}-hint`;
  const errorId = `${id}-error`;
  const describedBy = [hint !== undefined ? hintId : null, error !== undefined ? errorId : null].filter((part) => part !== null).join(' ');
  return (
    <div className="mb-3 grid gap-1.5">
      <div className="flex items-baseline gap-1.5">
        <label htmlFor={id} className="font-medium">
          {label}
        </label>
        {/* Sighted readers get the word; the control says the same through aria-required, so the word is not read twice. */}
        {required ? (
          <span aria-hidden className="text-meta text-muted">
            {t('common.required')}
          </span>
        ) : null}
      </div>
      <FieldControlContext.Provider value={{ describedBy: describedBy === '' ? undefined : describedBy, invalid: error !== undefined, required }}>{children}</FieldControlContext.Provider>
      {hint !== undefined ? (
        <span id={hintId} className="text-meta text-muted">
          {hint}
        </span>
      ) : null}
      {error !== undefined ? (
        <span id={errorId} role="alert" className="text-meta text-negative">
          {error}
        </span>
      ) : null}
    </div>
  );
}

export function TextInput({ className, ...rest }: InputHTMLAttributes<HTMLInputElement>) {
  return <input className={cn(controlClass, className)} {...rest} {...useFieldControl(rest)} />;
}

export function TextArea({ className, ...rest }: TextareaHTMLAttributes<HTMLTextAreaElement>) {
  return <textarea className={cn(controlClass, 'h-auto min-h-[76px] resize-y py-2', className)} {...rest} {...useFieldControl(rest)} />;
}

export function Select({ className, children, ...rest }: SelectHTMLAttributes<HTMLSelectElement>) {
  return (
    <select className={cn(controlClass, className)} {...rest} {...useFieldControl(rest)}>
      {children}
    </select>
  );
}

// Prototype `.check`: a checkbox row with an optional second line.
export function CheckRow({ id, label, hint, checked, disabled, onChange }: { id: string; label: string; hint?: ReactNode; checked: boolean; disabled?: boolean; onChange?: (checked: boolean) => void }) {
  return (
    <label htmlFor={id} className="flex items-start gap-2.5 border-b border-line py-2 last:border-b-0">
      <input id={id} type="checkbox" className="mt-0.5 size-4 flex-none accent-button" checked={checked} disabled={disabled} onChange={(e) => onChange?.(e.target.checked)} />
      <span>
        {label}
        {hint !== undefined ? <small className="block text-meta text-muted">{hint}</small> : null}
      </span>
    </label>
  );
}

/**
 * A group of check rows under one legend. The hint sits directly under the
 * legend, so it is read before the options rather than after the last one,
 * and the fieldset points at it with aria-describedby (foundations.md
 * "Restricted setting"). The error keeps role="alert".
 */
export function CheckGroup({ legend, hint, error, children }: { legend: string; hint?: string; error?: string; children: ReactNode }) {
  const hintId = `${useId()}-hint`;
  return (
    <fieldset className="mb-3 grid gap-0 border-0 p-0" aria-describedby={hint !== undefined ? hintId : undefined}>
      <legend className="mb-1 font-medium">{legend}</legend>
      {hint !== undefined ? (
        <span id={hintId} className="mb-1.5 text-meta text-muted">
          {hint}
        </span>
      ) : null}
      {children}
      {error !== undefined ? (
        <span role="alert" className="mt-1 text-meta text-negative">
          {error}
        </span>
      ) : null}
    </fieldset>
  );
}
