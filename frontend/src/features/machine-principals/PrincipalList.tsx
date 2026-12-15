'use client';

import type { UseMutationResult } from '@tanstack/react-query';
import { useState, type ReactNode } from 'react';

import { Button, ButtonBar } from '@/components/ui/Button';
import { ConfirmDialog, FormDialog } from '@/components/ui/Dialogs';
import { CheckGroup, CheckRow, Field, Select, TextInput } from '@/components/ui/Field';
import { Meta, Row, Rows } from '@/components/ui/Panel';
import { PillRow } from '@/components/ui/PillRow';
import { useFormatContext } from '@/features/identity/hooks';
import {
  ISSUER_KEY,
  PRINCIPAL_ISSUERS,
  presentPrincipal,
  principalRefusals,
  SUBJECT_KEY,
  type Principal,
  type PrincipalIssuer,
} from '@/features/machine-principals/presentation';
import { useT } from '@/shared/i18n/LocaleProvider';
import { formatDate, formatDateTime, humaniseKey } from '@/shared/utils/format';

// The rows and the register dialog every machine principal screen shares (SPEC 4.2): the
// console's agent identities and an agent access entry's. Registering binds an identity
// that already exists in Google Cloud or Entra ID; nothing secret is made, so nothing is
// shown once. Registering and revoking ask for a fresh sign-in through the api client's
// step-up prompt when the server answers step_up_required.

/** What the register dialog collects; the screen adds what it binds the principal to. */
export interface PrincipalFields {
  name: string;
  issuer: PrincipalIssuer;
  subject: string;
  scopes: string[];
}

function PrincipalRow({ principal, canRevoke, onRevoke }: { principal: Principal; canRevoke: boolean; onRevoke: () => void }) {
  const t = useT();
  const ctx = useFormatContext();
  const facts = [
    principal.createdBy === null
      ? t('principal.registered', { date: formatDate(principal.createdAt, ctx) })
      : t('principal.registeredBy', { date: formatDate(principal.createdAt, ctx), name: principal.createdBy.name }),
    principal.lastUsedAt === null ? t('principal.neverUsed') : t('principal.lastUsed', { date: formatDateTime(principal.lastUsedAt, ctx) }),
    ...(principal.revokedAt === null ? [] : [t('principal.revokedOn', { date: formatDate(principal.revokedAt, ctx) })]),
  ];
  return (
    <Row data-principal-id={principal.id}>
      <h3 className="mb-1 font-semibold">{principal.name}</h3>
      <Meta>
        <code className="font-mono break-all">{principal.subject}</code>
      </Meta>
      <div className="mt-2">
        <PillRow pills={presentPrincipal(principal, t)} />
      </div>
      <Meta className="mt-1">{facts.join(' · ')}</Meta>
      {canRevoke && principal.revokedAt === null ? (
        <ButtonBar>
          <Button variant="danger" size="small" onClick={onRevoke}>
            {t('common.revoke')}
          </Button>
        </ButtonBar>
      ) : null}
    </Row>
  );
}

/**
 * Principals newest first, revoked ones included; one revoke dialog at a time. `stepUp` says
 * the revoke route asks for a fresh sign-in, so the dialog warns of it.
 */
export function PrincipalList({
  principals,
  canRevoke,
  revoke,
  stepUp,
}: {
  principals: readonly Principal[];
  canRevoke: boolean;
  revoke: UseMutationResult<Principal, unknown, string>;
  stepUp: boolean;
}) {
  const t = useT();
  const [confirming, setConfirming] = useState<Principal | null>(null);
  return (
    <>
      <Rows data-principals-list="">
        {principals.map((principal) => (
          <PrincipalRow
            key={principal.id}
            principal={principal}
            canRevoke={canRevoke}
            onRevoke={() => {
              revoke.reset();
              setConfirming(principal);
            }}
          />
        ))}
      </Rows>
      {confirming === null ? null : (
        <ConfirmDialog
          title={t('principal.revokeTitle', { name: confirming.name })}
          body={t('principal.revokeBody')}
          action={t('principal.revokeConfirm')}
          cancelLabel={t('common.keep')}
          danger
          busy={revoke.isPending}
          error={revoke.isError ? revoke.error : undefined}
          codes={principalRefusals(t, revoke.error)}
          onConfirm={() => revoke.mutate(confirming.id, { onSuccess: () => setConfirming(null) })}
          onClose={() => setConfirming(null)}
        >
          {stepUp ? <p className="text-meta text-muted">{t('principal.stepUpHint')}</p> : null}
        </ConfirmDialog>
      )}
    </>
  );
}

type Problem = 'name' | 'subject' | 'scopes';

/**
 * Name, issuer, subject and scopes. `children` are the screen's own fields, drawn between
 * the subject and the scopes; the screen checks them in `onSubmit`, which only runs once
 * these four are filled in.
 */
export function RegisterPrincipalDialog<S extends string>({
  title,
  scopes,
  scopesHint,
  scopeHint,
  pending,
  error,
  onSubmit,
  onClose,
  children,
}: {
  title: string;
  scopes: readonly S[];
  scopesHint?: string;
  scopeHint?: (scope: S) => string;
  pending: boolean;
  error: unknown;
  onSubmit: (fields: PrincipalFields) => void;
  onClose: () => void;
  children?: ReactNode;
}) {
  const t = useT();
  const [name, setName] = useState('');
  const [issuer, setIssuer] = useState<PrincipalIssuer>('google');
  const [subject, setSubject] = useState('');
  const [chosen, setChosen] = useState<string[]>([]);
  const [problem, setProblem] = useState<Problem | null>(null);

  const submit = () => {
    const fields = { name: name.trim(), issuer, subject: subject.trim(), scopes: chosen };
    const missing: Problem | null = fields.name === '' ? 'name' : fields.subject === '' ? 'subject' : fields.scopes.length === 0 ? 'scopes' : null;
    setProblem(missing);
    if (missing === null) onSubmit(fields);
  };

  return (
    <FormDialog
      title={title}
      description={t('principal.register.lede')}
      submitLabel={t('principal.register.submit')}
      pending={pending}
      error={error ?? undefined}
      codes={principalRefusals(t, error)}
      onSubmit={submit}
      onClose={onClose}
      formProps={{ 'data-principal-form': '' }}
    >
      <Field required id="principal-name" label={t('principal.register.name')} hint={t('principal.register.nameHint')} error={problem === 'name' ? t('principal.register.nameRequired') : undefined}>
        <TextInput id="principal-name" maxLength={200} value={name} onChange={(e) => setName(e.target.value)} aria-invalid={problem === 'name' ? true : undefined} />
      </Field>
      <div className="grid gap-x-4 md:grid-cols-[minmax(0,180px)_minmax(0,1fr)]">
        <Field id="principal-issuer" label={t('principal.register.issuer')}>
          <Select id="principal-issuer" value={issuer} onChange={(e) => setIssuer(e.target.value === 'entra' ? 'entra' : 'google')}>
            {PRINCIPAL_ISSUERS.map((key) => (
              <option key={key} value={key}>
                {t(ISSUER_KEY[key])}
              </option>
            ))}
          </Select>
        </Field>
        <Field
          required
          id="principal-subject"
          label={t(SUBJECT_KEY[issuer])}
          hint={issuer === 'google' ? t('principal.register.subjectHint.google') : t('principal.register.subjectHint.entra')}
          error={problem === 'subject' ? t('principal.register.subjectRequired') : undefined}
        >
          <TextInput
            id="principal-subject"
            type={issuer === 'google' ? 'email' : 'text'}
            maxLength={320}
            spellCheck={false}
            autoComplete="off"
            className="font-mono"
            value={subject}
            onChange={(e) => setSubject(e.target.value)}
            aria-invalid={problem === 'subject' ? true : undefined}
          />
        </Field>
      </div>
      {children}
      <CheckGroup legend={t('principal.register.scopes')} hint={scopesHint} error={problem === 'scopes' ? t('principal.register.scopesRequired') : undefined}>
        {scopes.map((scope) => (
          <CheckRow
            key={scope}
            id={`principal-scope-${scope}`}
            label={humaniseKey(scope)}
            hint={scopeHint?.(scope)}
            checked={chosen.includes(scope)}
            onChange={(on) => setChosen((current) => (on ? [...current, scope] : current.filter((s) => s !== scope)))}
          />
        ))}
      </CheckGroup>
      <p className="mt-2 text-meta text-muted">{t('principal.register.stepUpHint')}</p>
    </FormDialog>
  );
}
