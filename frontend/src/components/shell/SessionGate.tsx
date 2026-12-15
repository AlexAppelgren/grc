'use client';

import { useIsMutating } from '@tanstack/react-query';
import { useEffect, type ReactNode } from 'react';

import { ErrorState } from '@/components/ui/States';
import { signOutKey, userLocaleOf, useSession } from '@/features/identity/hooks';
import type { Locale } from '@/shared/i18n';
import { LocaleProvider, useAdoptLocale, useT } from '@/shared/i18n/LocaleProvider';
import { PermissionsProvider } from '@/shared/navigation/require-permission';
import { goToSignIn } from '@/shared/navigation/sign-in';

// Every signed-in screen sits behind this gate. A visitor with no session goes
// to the sign-in screen with the page they asked for, whether they never signed
// in, signed out, or their session ended by itself (idle, revoked, past its
// limit; the next request finds out): the api client sends them on the first
// 401 (shared/navigation/sign-in.ts), and the gate does the same for the
// session read itself. A signed-in person gets the permission list for the
// client gate and the catalog in their own language. While a sign-out is
// pending the screens are taken down first, so none of them asks the server
// for anything once the session has ended.

export function SessionGate({ children }: { children: ReactNode }) {
  const t = useT();
  const session = useSession();
  const signingOut = useIsMutating({ mutationKey: signOutKey }) > 0;

  useEffect(() => {
    if (session.status === 'anonymous') goToSignIn();
  }, [session.status]);

  if (session.status === 'error') {
    return (
      <div className="mx-auto max-w-[60ch] px-4 py-16">
        <ErrorState title={t('common.errorTitle')} onRetry={session.refetch} />
      </div>
    );
  }
  if (signingOut || session.status !== 'signed-in' || session.me === null) {
    return (
      <div role="status" aria-busy="true" className="grid min-h-screen place-items-center text-muted" data-session-loading="">
        {t('shell.loading')}
      </div>
    );
  }
  return (
    <LocaleProvider locale={userLocaleOf(session.me)}>
      <AdoptLocale locale={userLocaleOf(session.me)} />
      <PermissionsProvider permissions={session.me.permissions}>{children}</PermissionsProvider>
    </LocaleProvider>
  );
}

/** The person's own language reaches what sits above the session too, such as the step-up prompt. */
function AdoptLocale({ locale }: { locale: Locale }) {
  useAdoptLocale(locale);
  return null;
}
