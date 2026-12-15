'use client';

import { useEffect, useState, type ReactNode } from 'react';

import { Button, ButtonBar } from '@/components/ui/Button';
import { Notice } from '@/components/ui/Notice';
import { ErrorState } from '@/components/ui/States';
import { useFailedSignOut, userLocaleOf, useSession, useSigningOut, useSignOut } from '@/features/identity/hooks';
import type { Locale } from '@/shared/i18n';
import { LocaleProvider, useAdoptLocale, useT } from '@/shared/i18n/LocaleProvider';
import { PermissionsProvider } from '@/shared/navigation/require-permission';
import { goToSignIn, SIGN_IN } from '@/shared/navigation/sign-in';

// Every signed-in screen sits behind this gate. A visitor with no session goes
// to the sign-in screen with the page they asked for, whether they never signed
// in, signed out, or their session ended by itself (idle, revoked, past its
// limit; the next request finds out): the api client sends them on the first
// 401 (shared/navigation/sign-in.ts), and the gate does the same for the
// session read itself. A signed-in person gets the permission list for the
// client gate and the catalog in their own language. While a sign-out is
// pending, and once it has gone through, the screens and the gate's own
// session read are taken down, so nothing asks the server for anything once
// the session has ended. A sign-out the server did not carry out brings the
// screens back with a notice over them: the person is still signed in and
// must know it.

export function SessionGate({ children }: { children: ReactNode }) {
  const signingOut = useSigningOut();
  if (signingOut) return <SessionLoading />;
  return <SignedIn>{children}</SignedIn>;
}

function SessionLoading() {
  const t = useT();
  return (
    <div role="status" aria-busy="true" className="grid min-h-screen place-items-center text-muted" data-session-loading="">
      {t('shell.loading')}
    </div>
  );
}

function SignedIn({ children }: { children: ReactNode }) {
  const t = useT();
  const session = useSession();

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
  if (session.status !== 'signed-in' || session.me === null) return <SessionLoading />;
  return (
    <LocaleProvider locale={userLocaleOf(session.me)}>
      <AdoptLocale locale={userLocaleOf(session.me)} />
      <SignOutFailed />
      <PermissionsProvider permissions={session.me.permissions}>{children}</PermissionsProvider>
    </LocaleProvider>
  );
}

/** Over every screen while the last sign-out failed, until the person tries again or closes it. */
function SignOutFailed() {
  const t = useT();
  const failed = useFailedSignOut();
  const signOut = useSignOut(() => window.location.replace(SIGN_IN));
  const [closed, setClosed] = useState<number | null>(null);
  if (failed === null || failed === closed) return null;
  return (
    <Notice tone="bad" className="fixed top-3 left-1/2 z-50 mb-0 w-[min(92vw,480px)] -translate-x-1/2 shadow-float" data-sign-out-failed="">
      <p>{t('shell.signOutFailed')}</p>
      <ButtonBar>
        <Button variant="outline" size="small" onClick={() => setClosed(failed)}>
          {t('common.close')}
        </Button>
        <Button size="small" onClick={() => signOut.mutate()}>
          {t('common.tryAgain')}
        </Button>
      </ButtonBar>
    </Notice>
  );
}

/** The person's own language reaches what sits above the session too, such as the step-up prompt. */
function AdoptLocale({ locale }: { locale: Locale }) {
  useAdoptLocale(locale);
  return null;
}
