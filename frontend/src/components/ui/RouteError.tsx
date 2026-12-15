'use client';

import { useEffect } from 'react';

import { Button, buttonVariants } from '@/components/ui/Button';
import { useT } from '@/shared/i18n/LocaleProvider';
import { cn } from '@/shared/utils/cn';
import { useDocumentTitle } from '@/shared/utils/document-title';
import { logger } from '@/shared/utils/logger';

// What a route shows when a screen throws while it renders (Next's error.tsx and
// global-error.tsx): the same quiet centred panel as Not found and Restricted, with a
// way to try again and a way out. The error's message is neither shown nor logged: it
// can carry a record's content. Only its name and Next's digest are, and the digest is
// shown as a reference the person can quote in feedback.
//
// The way out is a plain link, so it loads the page afresh: after a crash the router's
// own state is not to be trusted, and under global-error there is no router at all.

export interface RouteErrorProps {
  error: Error & { digest?: string };
  reset: () => void;
}

export function RouteError({ error, reset }: RouteErrorProps) {
  const t = useT();
  useDocumentTitle(t('crash.title'));
  useEffect(() => {
    logger.error('A screen failed to render', { name: error.name, digest: error.digest });
  }, [error]);
  return (
    <section role="alert" className="mx-auto max-w-[60ch] px-4 py-16 text-center" data-route-error="">
      <h1>{t('crash.title')}</h1>
      <p className="mt-3 text-muted">{t('crash.body')}</p>
      {error.digest !== undefined ? <p className="mt-1 font-mono text-meta text-muted">{t('restricted.reference', { code: error.digest })}</p> : null}
      <div className="mt-4 flex flex-wrap items-center justify-center gap-2">
        {/* eslint-disable-next-line @next/next/no-html-link-for-pages -- a full page load on purpose, as said above */}
        <a href="/" className={cn(buttonVariants({ variant: 'outline' }), 'no-underline')}>
          {t('notFound.back')}
        </a>
        <Button onClick={reset}>{t('common.tryAgain')}</Button>
      </div>
    </section>
  );
}
