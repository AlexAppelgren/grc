'use client';

import { useState } from 'react';

import { Button } from '@/components/ui/Button';
import { EmptyState } from '@/components/ui/EmptyState';
import { Field, Select } from '@/components/ui/Field';
import { PageHead } from '@/components/ui/PageHead';
import { ProblemAlert, QueryState, StatusLine } from '@/components/ui/States';
import { useAgentDefinitions } from '@/features/agents/hooks';
import type { AgentDefinition } from '@/features/agents/types';
import { AGENT_SCOPES, useAgentPrincipals, useRegisterAgentPrincipal, useRevokeAgentPrincipal } from '@/features/console-watch/agent-identities';
import { PrincipalList, RegisterPrincipalDialog } from '@/features/machine-principals/PrincipalList';
import { useT } from '@/shared/i18n/LocaleProvider';

// Agent identities (design/screens/console-agent-keys.html as the SEB edition amends it,
// SPEC 4.2, ID-10, AGT-01): the Google service accounts and Entra ID applications the agents
// call with, each bound to the agent everything it writes is recorded as. Registering and
// revoking ask for a fresh sign-in through the api client's step-up prompt. No secret
// exists, so none is shown.

function RegisterDialog({ onClose, onRegistered }: { onClose: () => void; onRegistered: (name: string) => void }) {
  const t = useT();
  const register = useRegisterAgentPrincipal();
  const definitions = useAgentDefinitions();
  const [agentId, setAgentId] = useState('');
  const [agentMissing, setAgentMissing] = useState(false);

  return (
    <RegisterPrincipalDialog
      title={t('console.agentIdentities.registerTitle')}
      scopes={AGENT_SCOPES}
      scopesHint={t('console.agentIdentities.scopesHint')}
      pending={register.isPending}
      error={register.isError ? register.error : undefined}
      onClose={onClose}
      onSubmit={(fields) => {
        setAgentMissing(agentId === '');
        if (agentId === '') return;
        register.mutate({ ...fields, agentId }, { onSuccess: (principal) => onRegistered(principal.name) });
      }}
    >
      <Field required id="principal-agent" label={t('console.agentIdentities.agent')} hint={t('console.agentIdentities.agentHint')} error={agentMissing ? t('console.agentIdentities.agentRequired') : undefined}>
        <Select id="principal-agent" value={agentId} disabled={!definitions.isSuccess} onChange={(e) => setAgentId(e.target.value)}>
          <option value="">{t('console.agentIdentities.agentChoose')}</option>
          {definitions.data?.items.map((definition: AgentDefinition) => (
            <option key={definition.id} value={definition.id}>
              {t('console.agentIdentities.agentOption', { key: definition.key, version: definition.currentVersion })}
            </option>
          ))}
        </Select>
      </Field>
      {definitions.isError ? <ProblemAlert error={definitions.error} /> : null}
    </RegisterPrincipalDialog>
  );
}

export function AgentIdentitiesScreen() {
  const t = useT();
  const principals = useAgentPrincipals();
  const revoke = useRevokeAgentPrincipal();
  const [registering, setRegistering] = useState(false);
  const [registered, setRegistered] = useState<string | null>(null);

  return (
    <>
      <PageHead
        title={t('console.agentIdentities.title')}
        lede={t('console.agentIdentities.lede')}
        actions={
          <Button
            onClick={() => {
              setRegistered(null);
              setRegistering(true);
            }}
          >
            {t('console.agentIdentities.register')}
          </Button>
        }
      />
      {registered === null ? null : <StatusLine tone="positive">{t('principal.registeredDone', { name: registered })}</StatusLine>}
      <QueryState query={principals} rows={3} errorTitle={t('console.agentIdentities.errorTitle')}>
        {(data) =>
          data.items.length === 0 ? (
            <EmptyState title={t('console.agentIdentities.emptyTitle')} body={t('console.agentIdentities.emptyBody')} />
          ) : (
            <PrincipalList principals={data.items} canRevoke revoke={revoke} stepUp={false} />
          )
        }
      </QueryState>
      {registering ? (
        <RegisterDialog
          onClose={() => setRegistering(false)}
          onRegistered={(name) => {
            setRegistering(false);
            setRegistered(name);
          }}
        />
      ) : null}
    </>
  );
}
