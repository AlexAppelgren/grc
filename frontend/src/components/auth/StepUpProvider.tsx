'use client';

import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';

import { STEP_UP_MESSAGE, type StepUpMessage } from '@/components/auth/StepUpDone';
import { Button, ButtonBar } from '@/components/ui/Button';
import { Modal } from '@/components/ui/Modal';
import { StatusLine } from '@/components/ui/States';
import { useCheckStepUp } from '@/features/identity/hooks';
import { useT } from '@/shared/i18n/LocaleProvider';
import { STEP_UP_DONE } from '@/shared/navigation/sign-in';
import { setStepUpHandler } from '@/shared/utils/api-client';

// The step-up prompt (design/screens/auth-step-up.html, playbook 4.2; SEB
// edition). The api client calls `request(stepUpUrl)` on a 403
// step_up_required; the person confirms by signing in again with Entra ID in
// a popup, so the screen underneath keeps its state. The popup opens on their
// click (a browser blocks one opened without), at the API's step-up route with
// `returnTo=/step-up-done`; that page posts the outcome to this window and
// closes (StepUpDone.tsx). Only a message from this origin and from the popup
// this prompt opened counts. A popup closed without a message (the person
// closed it, or a page on the way cut it off from this window) is checked
// against GET /me's `stepUpValidUntil`, so a finished sign-in still counts.
// The promise resolves true once the API holds the fresh sign-in, false when
// the person cancels, and the client retries the call once or gives up.
// Concurrent requests share one prompt.

type Resolver = (confirmed: boolean) => void;
type Phase = 'ask' | 'waiting' | 'checking' | 'refused' | 'blocked';

const POPUP_NAME = 'cw-step-up';
const POPUP_FEATURES = 'popup,width=520,height=680';
/** How often the prompt looks whether the person closed the popup without finishing. */
const CLOSED_POLL_MS = 500;

/** The API's step-up route, sending the popup back to the page that reports to this window. */
export function stepUpPopupUrl(stepUpUrl: string): string {
  return `${stepUpUrl}${stepUpUrl.includes('?') ? '&' : '?'}returnTo=${encodeURIComponent(STEP_UP_DONE)}`;
}

function isStepUpMessage(data: unknown): data is StepUpMessage {
  return typeof data === 'object' && data !== null && (data as StepUpMessage).type === STEP_UP_MESSAGE && typeof (data as StepUpMessage).ok === 'boolean';
}

export function StepUpProvider({ children }: { children: ReactNode }) {
  const t = useT();
  const checkStepUp = useCheckStepUp();
  const resolvers = useRef<Resolver[]>([]);
  const url = useRef<string | null>(null);
  const popup = useRef<Window | null>(null);
  const [open, setOpen] = useState(false);
  const [phase, setPhase] = useState<Phase>('ask');

  const request = useCallback(
    (stepUpUrl: string) =>
      new Promise<boolean>((resolve) => {
        resolvers.current.push(resolve);
        url.current = stepUpUrl;
        setPhase('ask');
        setOpen(true);
      }),
    [],
  );

  useEffect(() => {
    setStepUpHandler(request);
    return () => setStepUpHandler(null);
  }, [request]);

  const finish = useCallback((confirmed: boolean) => {
    const waiting = resolvers.current;
    resolvers.current = [];
    popup.current = null;
    setOpen(false);
    setPhase('ask');
    for (const resolve of waiting) resolve(confirmed);
  }, []);

  // While the popup is open: its message, or its closing without one.
  useEffect(() => {
    if (phase !== 'waiting') return undefined;
    const onMessage = (event: MessageEvent) => {
      if (event.origin !== window.location.origin || event.source !== popup.current || !isStepUpMessage(event.data)) return;
      if (event.data.ok) {
        setPhase('checking');
        void checkStepUp().finally(() => finish(true));
      } else {
        popup.current = null;
        setPhase('refused');
      }
    };
    const timer = window.setInterval(() => {
      if (popup.current?.closed !== true) return;
      popup.current = null;
      setPhase('checking');
      void checkStepUp()
        .catch(() => false)
        .then((fresh) => (fresh ? finish(true) : setPhase('ask')));
    }, CLOSED_POLL_MS);
    window.addEventListener('message', onMessage);
    return () => {
      window.removeEventListener('message', onMessage);
      window.clearInterval(timer);
    };
  }, [phase, finish, checkStepUp]);

  const confirm = () => {
    const opened = window.open(stepUpPopupUrl(url.current ?? ''), POPUP_NAME, POPUP_FEATURES);
    if (opened === null) {
      setPhase('blocked');
      return;
    }
    popup.current = opened;
    setPhase('waiting');
  };

  const cancel = () => {
    popup.current?.close();
    finish(false);
  };

  return (
    <>
      {children}
      <Modal
        open={open}
        onOpenChange={(next) => {
          if (!next) cancel();
        }}
        title={t('stepUp.title')}
        description={t('stepUp.body')}
      >
        {phase === 'waiting' || phase === 'checking' ? <StatusLine>{t('stepUp.waiting')}</StatusLine> : null}
        {phase === 'refused' ? (
          <p role="alert" className="mt-2.5 text-meta text-negative">
            {t('stepUp.refused')}
          </p>
        ) : null}
        {phase === 'blocked' ? (
          <p role="alert" className="mt-2.5 text-meta text-negative">
            {t('stepUp.blocked')}
          </p>
        ) : null}
        <ButtonBar>
          <Button variant="outline" onClick={cancel}>
            {t('common.cancel')}
          </Button>
          <Button onClick={confirm} disabled={phase === 'waiting' || phase === 'checking'}>
            {t('stepUp.use')}
          </Button>
        </ButtonBar>
      </Modal>
    </>
  );
}
