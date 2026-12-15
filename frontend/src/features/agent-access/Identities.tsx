'use client';

import { useState } from 'react';

import { Button, ButtonBar } from '@/components/ui/Button';
import { Panel } from '@/components/ui/Panel';
import { StatusLine } from '@/components/ui/States';
import { useRegisterPrincipal, useRevokePrincipal } from '@/features/agent-access/hooks';
import type { AccessEntry } from '@/features/agent-access/types';
import { PrincipalList, RegisterPrincipalDialog } from '@/features/machine-principals/PrincipalList';
import type { MessageKey } from '@/shared/i18n';
import { useT } from '@/shared/i18n/LocaleProvider';

// An entry's identities (design/screens/admin-agent-access.html as the SEB edition amends
// it, SPEC 4.2; ACC-01, ACC-03 as amended): the Google service accounts or Entra ID
// applications the agent reads with. Each holds read scopes only, and a check constraint
// holds the same rule. Registering and revoking ask for a fresh sign-in; nothing secret is
// made, so nothing is shown once.

// The scopes an entry's identity may hold (the server refuses any other with
// scope_not_for_kind), in the design card's order.
export const ENTRY_SCOPES = ['library:read', 'search:read', 'upcoming:read', 'tenant:read'] as const;

const SCOPE_HINT: Record<(typeof ENTRY_SCOPES)[number], MessageKey> = {
  'library:read': 'agentAccess.scope.library:read',
  'search:read': 'agentAccess.scope.search:read',
  'upcoming:read': 'agentAccess.scope.upcoming:read',
  'tenant:read': 'agentAccess.scope.tenant:read',
};

export function Identities({ entry }: { entry: AccessEntry }) {
  const t = useT();
  const register = useRegisterPrincipal(entry.id);
  const revoke = useRevokePrincipal(entry.id);
  const [registering, setRegistering] = useState(false);
  const [registered, setRegistered] = useState<string | null>(null);
  return (
    <Panel title={t('agentAccess.identities.title')} data-identities="">
      <p className="mb-3 text-muted">{t('agentAccess.identities.lede')}</p>
      {registered === null ? null : <StatusLine tone="positive">{t('principal.registeredDone', { name: registered })}</StatusLine>}
      {entry.principals.length === 0 ? <p className="text-muted">{t('agentAccess.identities.empty')}</p> : <PrincipalList principals={entry.principals} canRevoke={entry.active} revoke={revoke} stepUp />}
      {entry.active ? (
        <ButtonBar>
          <Button
            onClick={() => {
              register.reset();
              setRegistered(null);
              setRegistering(true);
            }}
          >
            {t('agentAccess.identities.register')}
          </Button>
        </ButtonBar>
      ) : null}
      {registering ? (
        <RegisterPrincipalDialog
          title={t('agentAccess.identities.registerTitle', { name: entry.name })}
          scopes={ENTRY_SCOPES}
          scopesHint={t('agentAccess.identities.scopesHint')}
          scopeHint={(scope) => t(SCOPE_HINT[scope])}
          pending={register.isPending}
          error={register.isError ? register.error : undefined}
          onClose={() => setRegistering(false)}
          onSubmit={(fields) =>
            register.mutate(fields, {
              onSuccess: (principal) => {
                setRegistering(false);
                setRegistered(principal.name);
              },
            })
          }
        />
      ) : null}
    </Panel>
  );
}
