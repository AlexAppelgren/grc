'use client';

import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';

import { STEP_UP_MESSAGE, type StepUpMessage } from '@/components/auth/StepUpDone';
import { Button, ButtonBar } from '@/components/ui/Button';
import { Modal } from '@/components/ui/Modal';
import { StatusLine } from '@/components/ui/States';
import { useCheckSignedInAgain, useCheckStepUp } from '@/features/identity/hooks';
import { useT } from '@/shared/i18n/LocaleProvider';
import { entraSignInHref, isSigningInAgain, setSigningInAgain, STEP_UP_DONE } from '@/shared/navigation/sign-in';
import { setSessionEndedHandler, setStepUpHandler } from '@/shared/utils/api-client';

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
//
// The same prompt asks for a plain sign-in when a write found the session
// ended (SPEC 4.1): the popup opens at the API's sign-in route and lands on the
// same page. The write is never sent again from here; the person sends it
// again from the page, which kept what they typed. Before the page goes on,
// GET /me must name the person the page was showing: when someone else signed
// in, the page is loaded afresh, so nobody works in another person's screens.
// While this prompt is open nothing sends the page to the sign-in screen.

type Resolver = (confirmed: boolean) => void;
type Phase = 'ask' | 'waiting' | 'checking' | 'refused' | 'blocked';
type Kind = 'step-up' | 'sign-in';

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
  const checkSignedInAgain = useCheckSignedInAgain();
  const resolvers = useRef<Resolver[]>([]);
  const url = useRef<string | null>(null);
  const popup = useRef<Window | null>(null);
  const [open, setOpen] = useState(false);
  const [phase, setPhase] = useState<Phase>('ask');
  const [kind, setKind] = useState<Kind>('step-up');

  const finish = useCallback((confirmed: boolean) => {
    const waiting = resolvers.current;
    resolvers.current = [];
    popup.current = null;
    setSigningInAgain(false);
    setOpen(false);
    setPhase('ask');
    for (const resolve of waiting) resolve(confirmed);
  }, []);

  const request = useCallback(
    (stepUpUrl: string) =>
      new Promise<boolean>((resolve) => {
        // No step-up goes through on a session that has ended: the call fails as it is.
        if (isSigningInAgain()) return resolve(false);
        resolvers.current.push(resolve);
        url.current = stepUpUrl;
        setKind('step-up');
        setPhase('ask');
        setOpen(true);
      }),
    [],
  );

  const askToSignInAgain = useCallback(() => {
    if (isSigningInAgain()) return;
    // A step-up that was waiting gives way: its session is gone.
    popup.current?.close();
    finish(false);
    setSigningInAgain(true);
    setKind('sign-in');
    setOpen(true);
  }, [finish]);

  useEffect(() => {
    setStepUpHandler(request);
    setSessionEndedHandler(askToSignInAgain);
    return () => {
      setStepUpHandler(null);
      setSessionEndedHandler(null);
    };
  }, [request, askToSignInAgain]);

  // While the popup is open: its message, or its closing without one.
  useEffect(() => {
    if (phase !== 'waiting') return undefined;
    // A sign-in after the session ended: go on for the same person, start afresh for another, ask again for nobody.
    const signedInAgain = () => {
      popup.current = null;
      setPhase('checking');
      void checkSignedInAgain().then((who) => {
        if (who === 'same') finish(true);
        else if (who === 'other') window.location.reload();
        else setPhase('ask');
      });
    };
    const onMessage = (event: MessageEvent) => {
      if (event.origin !== window.location.origin || event.source !== popup.current || !isStepUpMessage(event.data)) return;
      if (!event.data.ok) {
        popup.current = null;
        setPhase('refused');
      } else if (kind === 'sign-in') {
        signedInAgain();
      } else {
        setPhase('checking');
        void checkStepUp().finally(() => finish(true));
      }
    };
    const timer = window.setInterval(() => {
      if (popup.current?.closed !== true) return;
      if (kind === 'sign-in') return signedInAgain();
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
  }, [phase, kind, finish, checkStepUp, checkSignedInAgain]);

  const confirm = () => {
    const address = kind === 'sign-in' ? entraSignInHref(STEP_UP_DONE) : stepUpPopupUrl(url.current ?? '');
    const opened = window.open(address, POPUP_NAME, POPUP_FEATURES);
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
        title={t(kind === 'sign-in' ? 'signInAgain.title' : 'stepUp.title')}
        description={t(kind === 'sign-in' ? 'signInAgain.body' : 'stepUp.body')}
      >
        {phase === 'waiting' || phase === 'checking' ? <StatusLine>{t('stepUp.waiting')}</StatusLine> : null}
        {phase === 'refused' ? (
          <p role="alert" className="mt-2.5 text-meta text-negative">
            {t(kind === 'sign-in' ? 'signInAgain.refused' : 'stepUp.refused')}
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
