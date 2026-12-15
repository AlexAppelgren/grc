'use client';

import { useState } from 'react';

import { BackLink } from '@/components/admin/AdminGate';
import { useFeedbackButton } from '@/components/feedback/FeedbackDialog';
import { Button, ButtonBar } from '@/components/ui/Button';
import { FormDialog } from '@/components/ui/Dialogs';
import { EmptyState } from '@/components/ui/EmptyState';
import { Field, Select, TextArea } from '@/components/ui/Field';
import { PageHead } from '@/components/ui/PageHead';
import { Meta, Panel, Row, Rows } from '@/components/ui/Panel';
import { Pager } from '@/components/ui/Pager';
import { PillRow } from '@/components/ui/PillRow';
import { ErrorState, LoadingState } from '@/components/ui/States';
import { activeRows, presentFeedbackStatus, RESPONSE_MAX, triageProblem, vocabularyLabel } from '@/features/feedback/feedback-presentation';
import {
  FEEDBACK_CATEGORY_LIST,
  FEEDBACK_PAGE,
  FEEDBACK_STATUS_LIST,
  useFeedbackList,
  useFeedbackVocabulary,
  useMyFeedback,
  useTriageFeedback,
} from '@/features/feedback/hooks';
import type { FeedbackFilters, FeedbackOut, FeedbackStatusKind } from '@/features/feedback/types';
import { useFormatContext } from '@/features/identity/hooks';
import type { VocabularyRow } from '@/features/vocabularies/types';
import { useT } from '@/shared/i18n/LocaleProvider';
import { RestrictedScreen, forbiddenFrom } from '@/shared/navigation/require-permission';
import { formatDateTime } from '@/shared/utils/format';

// My feedback and the team's triage of everyone's (FBK-02 to FBK-04, SEB
// edition). Both list the same record: its number, title, status pill (the
// status kind decides the tone, feedback-presentation.ts), category, when and
// from which page it came, and the team's answer once there is one. Triage
// adds the sender, the description and the build, and a decision that changes
// the status and the answer under If-Match.

const KINDS: readonly FeedbackStatusKind[] = ['open', 'closed'];

export function MyFeedbackScreen() {
  const t = useT();
  const { openFeedback } = useFeedbackButton();
  const [offset, setOffset] = useState(0);
  const mine = useMyFeedback(offset);
  const vocabularies = useFeedbackVocabularies();
  const send =
    openFeedback === null ? undefined : (
      <Button onClick={openFeedback} data-send-feedback="">
        {t('feedback.send')}
      </Button>
    );

  return (
    <>
      <PageHead title={t('feedback.mine.title')} lede={t('feedback.mine.lede')} actions={send} />
      {mine.isPending ? (
        <LoadingState />
      ) : mine.isError ? (
        <ErrorState title={t('feedback.mine.errorTitle')} onRetry={() => void mine.refetch()} />
      ) : mine.data.items.length === 0 ? (
        <EmptyState title={t('feedback.mine.emptyTitle')} body={t('feedback.mine.emptyBody')} />
      ) : (
        <>
          <Rows data-my-feedback="">
            {mine.data.items.map((item) => (
              <FeedbackRow key={item.id} item={item} {...vocabularies} />
            ))}
          </Rows>
          <Pager inTime offset={offset} limit={FEEDBACK_PAGE} shown={mine.data.items.length} total={mine.data.total} onOffset={setOffset} />
        </>
      )}
    </>
  );
}

export function FeedbackTriageScreen() {
  const t = useT();
  const [statusKind, setStatusKind] = useState<FeedbackStatusKind | ''>('open');
  const [status, setStatus] = useState('');
  const [category, setCategory] = useState('');
  const [offset, setOffset] = useState(0);
  const [deciding, setDeciding] = useState<FeedbackOut | null>(null);
  const vocabularies = useFeedbackVocabularies();

  // A changed filter starts again at the first page.
  function on<T>(set: (value: T) => void): (value: T) => void {
    return (value) => {
      set(value);
      setOffset(0);
    };
  }

  const filters: FeedbackFilters = {
    statusKind: statusKind === '' ? undefined : statusKind,
    status: status === '' ? undefined : status,
    category: category === '' ? undefined : category,
  };
  const filtered = statusKind !== '' || status !== '' || category !== '';
  const list = useFeedbackList(filters, offset);
  const forbidden = forbiddenFrom(list.error);

  function clear(): void {
    setStatusKind('');
    setStatus('');
    setCategory('');
    setOffset(0);
  }

  return (
    <>
      <BackLink href="/admin" label={t('admin.back')} />
      <PageHead title={t('feedback.triage.title')} lede={t('feedback.triage.lede')} />

      <Panel className="grid gap-x-4 md:grid-cols-4" data-feedback-filters="">
        <Field id="feedback-kind" label={t('feedback.triage.filter.kind')}>
          <Select id="feedback-kind" value={statusKind} onChange={(e) => on(setStatusKind)(e.target.value as FeedbackStatusKind | '')}>
            <option value="">{t('feedback.triage.filter.anyKind')}</option>
            {KINDS.map((kind) => (
              <option key={kind} value={kind}>
                {t(`feedback.kind.${kind}`)}
              </option>
            ))}
          </Select>
        </Field>
        <Field id="feedback-status" label={t('feedback.triage.filter.status')}>
          <Select id="feedback-status" value={status} onChange={(e) => on(setStatus)(e.target.value)}>
            <option value="">{t('feedback.triage.filter.anyStatus')}</option>
            {activeRows(vocabularies.statuses).map((row) => (
              <option key={row.key} value={row.key}>
                {row.label}
              </option>
            ))}
          </Select>
        </Field>
        <Field id="feedback-category-filter" label={t('feedback.triage.filter.category')}>
          <Select id="feedback-category-filter" value={category} onChange={(e) => on(setCategory)(e.target.value)}>
            <option value="">{t('feedback.triage.filter.anyCategory')}</option>
            {activeRows(vocabularies.categories).map((row) => (
              <option key={row.key} value={row.key}>
                {row.label}
              </option>
            ))}
          </Select>
        </Field>
        <Meta className="md:self-end md:pb-4">
          {filtered ? (
            <Button variant="ghost" size="small" onClick={clear}>
              {t('feedback.triage.filter.clear')}
            </Button>
          ) : null}
        </Meta>
      </Panel>

      {list.isPending ? (
        <LoadingState />
      ) : forbidden !== null ? (
        <RestrictedScreen {...forbidden} />
      ) : list.isError ? (
        <ErrorState title={t('feedback.triage.errorTitle')} onRetry={() => void list.refetch()} />
      ) : list.data.items.length === 0 ? (
        <EmptyState title={t('feedback.triage.emptyTitle')} body={filtered ? t('feedback.triage.emptyFiltered') : t('feedback.triage.emptyBody')} />
      ) : (
        <>
          <Rows data-feedback-triage="">
            {list.data.items.map((item) => (
              <FeedbackRow key={item.id} item={item} {...vocabularies} triage onDecide={() => setDeciding(item)} />
            ))}
          </Rows>
          <Pager inTime offset={offset} limit={FEEDBACK_PAGE} shown={list.data.items.length} total={list.data.total} onOffset={setOffset} />
        </>
      )}

      {deciding === null ? null : <DecideDialog item={deciding} statuses={vocabularies.statuses} onClose={() => setDeciding(null)} />}
    </>
  );
}

interface Vocabularies {
  statuses: VocabularyRow[] | undefined;
  categories: VocabularyRow[] | undefined;
}

function useFeedbackVocabularies(): Vocabularies {
  return {
    statuses: useFeedbackVocabulary(FEEDBACK_STATUS_LIST).data,
    categories: useFeedbackVocabulary(FEEDBACK_CATEGORY_LIST).data,
  };
}

function FeedbackRow({
  item,
  statuses,
  categories,
  triage = false,
  onDecide,
}: {
  item: FeedbackOut;
  triage?: boolean;
  onDecide?: () => void;
} & Vocabularies) {
  const t = useT();
  const ctx = useFormatContext();
  return (
    <Row data-feedback-id={item.id} data-feedback-status={item.statusKey} data-feedback-kind={item.statusKind}>
      <div className="grid gap-2 md:grid-cols-[1fr_auto] md:items-start">
        <div className="min-w-0">
          <h3 className="mb-1 font-semibold break-words">
            {t('feedback.row.title', {
              number: item.number,
              title: item.title,
            })}
          </h3>
          <Meta>
            <PillRow pills={presentFeedbackStatus(item, statuses)} />
            <span>{vocabularyLabel(categories, item.categoryKey)}</span>
            <span>
              {triage
                ? t('feedback.row.sentBy', {
                    name: item.createdBy.name,
                    date: formatDateTime(item.createdAt, ctx),
                  })
                : t('feedback.row.sent', {
                    date: formatDateTime(item.createdAt, ctx),
                  })}
            </span>
            {item.pagePath === '' ? null : <code className="font-mono break-all">{item.pagePath}</code>}
            {triage && item.appVersion !== '' ? <span>{t('feedback.row.version', { version: item.appVersion })}</span> : null}
          </Meta>
          <p className="mt-2 max-w-[70ch] break-words whitespace-pre-line" data-feedback-description="">
            {item.description}
          </p>
          {item.response === '' ? null : (
            <section className="mt-2 rounded-card border border-sand-2 bg-sand p-4" data-feedback-response="">
              <p className="microlabel mb-1">
                {item.respondedBy === null || item.respondedAt === null
                  ? t('feedback.row.answer')
                  : t('feedback.row.answerBy', {
                      name: item.respondedBy.name,
                      date: formatDateTime(item.respondedAt, ctx),
                    })}
              </p>
              <p className="max-w-[70ch] break-words whitespace-pre-line">{item.response}</p>
            </section>
          )}
        </div>
        {triage ? (
          <ButtonBar className="mt-0">
            <Button variant="outline" size="small" onClick={onDecide} data-decide="">
              {t('feedback.triage.decide')}
            </Button>
          </ButtonBar>
        ) : null}
      </div>
    </Row>
  );
}

function DecideDialog({ item, statuses, onClose }: { item: FeedbackOut; statuses: VocabularyRow[] | undefined; onClose: () => void }) {
  const t = useT();
  const triage = useTriageFeedback();
  const [statusKey, setStatusKey] = useState(item.statusKey);
  const [response, setResponse] = useState(item.response);
  const [problem, setProblem] = useState<ReturnType<typeof triageProblem>>(null);
  const kind = statuses?.find((row) => row.key === statusKey)?.kind as FeedbackStatusKind | undefined;
  // The current status stays offered even when it was retired since.
  const options = activeRows(statuses).some((row) => row.key === item.statusKey)
    ? activeRows(statuses)
    : [
        {
          key: item.statusKey,
          label: vocabularyLabel(statuses, item.statusKey),
        },
        ...activeRows(statuses),
      ];

  const submit = () => {
    const found = triageProblem(kind, response);
    setProblem(found);
    if (found === null) triage.mutate({ item, body: { statusKey, response: response.trim() } }, { onSuccess: onClose });
  };

  return (
    <FormDialog
      title={t('feedback.decide.title', { number: item.number })}
      description={item.title}
      submitLabel={t('feedback.decide.save')}
      pending={triage.isPending}
      error={triage.error ?? undefined}
      codes={{ stale_write: t('feedback.decide.stale') }}
      onSubmit={submit}
      onClose={onClose}
      formProps={{ 'data-decide-form': '' }}
    >
      <Field id="decide-status" label={t('feedback.decide.status')}>
        <Select id="decide-status" value={statusKey} onChange={(e) => setStatusKey(e.target.value)}>
          {options.map((row) => (
            <option key={row.key} value={row.key}>
              {row.label}
            </option>
          ))}
        </Select>
      </Field>
      <Field
        required={kind === 'closed'}
        id="decide-response"
        label={t('feedback.decide.response')}
        hint={kind === 'closed' ? t('feedback.decide.responseRequiredHint') : t('feedback.decide.responseHint')}
        error={
          problem === 'response'
            ? t('feedback.decide.responseRequired')
            : problem === 'responseLength'
              ? t('feedback.decide.responseLength', { max: RESPONSE_MAX })
              : undefined
        }
      >
        <TextArea id="decide-response" rows={5} value={response} aria-invalid={problem !== null} onChange={(e) => setResponse(e.target.value)} />
      </Field>
    </FormDialog>
  );
}
