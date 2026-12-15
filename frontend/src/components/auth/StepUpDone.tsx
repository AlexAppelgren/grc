'use client';

import { useEffect } from 'react';

import { AuthPanel } from '@/components/auth/AuthFrame';
import { useT } from '@/shared/i18n/LocaleProvider';
import { useDocumentTitle } from '@/shared/utils/document-title';

// Where the step-up popup lands (SEB edition): the API ran the fresh Entra ID
// sign-in and sent the popup here, with `error` when it did not go through.
// The page tells the window that opened it, on this origin only, and closes.
// The opener listens for this message from its own popup only
// (StepUpProvider.tsx) and says there when the sign-in failed. A window that
// stays open, because nothing opened it or a page on the way cut it off from
// its opener, says what happened itself: a failure reads as a failure.

export const STEP_UP_MESSAGE = 'cw.step-up';

export interface StepUpMessage {
  type: typeof STEP_UP_MESSAGE;
  ok: boolean;
}

export function StepUpDone({ failed }: { failed: boolean }) {
  const t = useT();
  useDocumentTitle(t(failed ? 'stepUp.failed.title' : 'stepUp.done.title'));
  useEffect(() => {
    const message: StepUpMessage = { type: STEP_UP_MESSAGE, ok: !failed };
    if (window.opener === null) return;
    (window.opener as Window).postMessage(message, window.location.origin);
    window.close();
  }, [failed]);
  return (
    <AuthPanel aria-labelledby="step-up-done-title" data-step-up-outcome={failed ? 'failed' : 'done'}>
      <h1 id="step-up-done-title" className="mb-2">
        {t(failed ? 'stepUp.failed.title' : 'stepUp.done.title')}
      </h1>
      <p role={failed ? 'alert' : undefined} className={failed ? 'text-negative' : 'text-muted'}>
        {t(failed ? 'stepUp.failed.body' : 'stepUp.done.body')}
      </p>
    </AuthPanel>
  );
}
