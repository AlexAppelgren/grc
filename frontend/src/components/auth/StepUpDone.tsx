'use client';

import { useEffect } from 'react';

import { AuthPanel } from '@/components/auth/AuthFrame';
import { useT } from '@/shared/i18n/LocaleProvider';

// Where the step-up popup lands (SEB edition): the API ran the fresh Entra ID
// sign-in and sent the popup here, with `error` when it did not go through.
// The page tells the window that opened it, on this origin only, and closes.
// The opener listens for this message from its own popup only
// (StepUpProvider.tsx). Opened any other way, it says what happened instead.

export const STEP_UP_MESSAGE = 'cw.step-up';

export interface StepUpMessage {
  type: typeof STEP_UP_MESSAGE;
  ok: boolean;
}

export function StepUpDone() {
  const t = useT();
  useEffect(() => {
    const ok = new URLSearchParams(window.location.search).get('error') === null;
    const message: StepUpMessage = { type: STEP_UP_MESSAGE, ok };
    if (window.opener === null) return;
    (window.opener as Window).postMessage(message, window.location.origin);
    window.close();
  }, []);
  return (
    <AuthPanel aria-labelledby="step-up-done-title">
      <h1 id="step-up-done-title" className="mb-2">
        {t('stepUp.done.title')}
      </h1>
      <p className="text-muted">{t('stepUp.done.body')}</p>
    </AuthPanel>
  );
}
