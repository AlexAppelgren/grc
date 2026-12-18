'use client';

import type { UseQueryResult } from '@tanstack/react-query';
import Link from 'next/link';
import type { ReactNode } from 'react';

import { Button } from '@/components/ui/Button';
import { useT } from '@/shared/i18n/LocaleProvider';
import { problemText } from '@/shared/i18n/problem-text';
import { NETWORK_PROBLEM_CODE, problemFrom } from '@/shared/utils/problem';
import { useDocumentTitle } from '@/shared/utils/document-title';
import { humaniseKey } from '@/shared/utils/format';

// The states every screen has (playbook 4.4, design/README.md): loading,
// error with retry, not found. The Restricted screen lives in
// require-permission.tsx and the empty state in EmptyState.tsx.

export function LoadingState({ rows = 2 }: { rows?: number }) {
  const t = useT();
  return (
    <div role="status" aria-busy="true" className="grid gap-2" data-loading-state="">
      <span className="sr-only">{t('common.loading')}</span>
      {Array.from({ length: rows }, (_, i) => (
        <div key={i} className="h-[72px] rounded-card border border-line bg-subtle" aria-hidden="true" />
      ))}
    </div>
  );
}

export function ErrorState({ title, body, onRetry }: { title: string; body?: string; onRetry?: () => void }) {
  const t = useT();
  return (
    <div role="alert" className="rounded-card border border-dashed border-line-control p-6 text-center text-muted" data-error-state="">
      <h2 className="text-fg">{title}</h2>
      <p className="mx-auto mt-2 max-w-[60ch]">{body ?? t('common.errorBody')}</p>
      {onRetry !== undefined ? (
        <Button variant="outline" size="small" className="mt-4" onClick={onRetry}>
          {t('common.tryAgain')}
        </Button>
      ) : null}
    </div>
  );
}

/**
 * One read's three states: loading while it is pending, the error with a
 * retry when it failed, and its data to `children` once it is there (an
 * empty answer included, which the caller words).
 */
export function QueryState<T>({ query, rows, errorTitle, children }: { query: UseQueryResult<T>; rows?: number; errorTitle: string; children: (data: T) => ReactNode }) {
  if (query.isPending) return <LoadingState rows={rows} />;
  if (query.isError) return <ErrorState title={errorTitle} onRetry={() => void query.refetch()} />;
  return <>{children(query.data)}</>;
}

// 404 for an addressed record that is not there, which includes another
// tenant's record (playbook 4.4): never the Restricted screen.
export function NotFoundScreen({ body, backHref = '/', backLabel }: { body?: string; backHref?: string; backLabel?: string }) {
  const t = useT();
  useDocumentTitle(t('notFound.title'));
  return (
    <section className="mx-auto max-w-[60ch] py-16 text-center" data-not-found="">
      <h1>{t('notFound.title')}</h1>
      <p className="mt-3 text-muted">{body ?? t('notFound.body')}</p>
      <Link href={backHref} className="mt-4 inline-block font-medium underline">
        {backLabel ?? t('notFound.back')}
      </Link>
    </section>
  );
}

/**
 * Renders an API error where it happened, in the reader's language. In
 * order: the screen's own sentence for a code it knows, the catalog's
 * sentence for the code (with the server's line where only that names what
 * was wrong), then the server's `detail` as written (English only) and last
 * a generic line. A 403 adds the missing grant in plain words.
 */
export function ProblemAlert({ error, codes = {}, className }: { error: unknown; codes?: Readonly<Record<string, string>>; className?: string }) {
  const t = useT();
  if (error === null || error === undefined) return null;
  const problem = problemFrom(error);
  const known = problem === null ? undefined : codes[problem.code];
  let text: string;
  if (problem === null) {
    text = error instanceof Error && error.message.length > 0 ? error.message : t('problem.generic');
  } else if (known !== undefined) {
    text = known;
  } else if (problem.code === NETWORK_PROBLEM_CODE) {
    text = t('problem.network');
  } else {
    const fallback = problem.status === 403 ? t('restricted.body') : t('problem.generic');
    const said = problemText(problem, t) ?? (problem.detail.length > 0 ? problem.detail : fallback);
    text = problem.status === 403 && problem.requiredPermission !== undefined ? `${said} ${t('restricted.needs', { permission: humaniseKey(problem.requiredPermission) })}` : said;
  }
  return (
    <p role="alert" className={className ?? 'mt-2.5 text-meta text-negative'} data-problem-code={problem?.code}>
      {text}
    </p>
  );
}

export function StatusLine({ children, tone = 'muted' }: { children: ReactNode; tone?: 'muted' | 'positive' }) {
  return (
    <p role="status" className={tone === 'positive' ? 'mt-2.5 text-meta text-positive' : 'mt-2.5 text-meta text-muted'}>
      {children}
    </p>
  );
}
