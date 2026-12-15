'use client';

import Link from 'next/link';
import { createContext, useContext, useState, type ReactNode } from 'react';

import { Button, ButtonBar, buttonVariants } from '@/components/ui/Button';
import { FormDialog } from '@/components/ui/Dialogs';
import { Field, Select, TextArea, TextInput } from '@/components/ui/Field';
import { Modal } from '@/components/ui/Modal';
import { activeRows, DESCRIPTION_MAX, draftProblem, TITLE_MAX, type FeedbackDraftProblem } from '@/features/feedback/feedback-presentation';
import { FEEDBACK_CATEGORY_LIST, useFeedbackVocabulary, useSendFeedback } from '@/features/feedback/hooks';
import { useT } from '@/shared/i18n/LocaleProvider';
import { usePermissions } from '@/shared/navigation/require-permission';

// The feedback button's dialog (FBK-01, SEB edition): from any signed-in
// screen a person sends an idea, an improvement or something that looks wrong.
// The account menu and the More sheet both open it, so it lives in the shell,
// above both. The category list is a vocabulary: labels come from its rows and
// the key is what is sent. Only the page's path goes with it, never its query
// (features/feedback/api.ts). Feedback text is the organisation's content: it
// never reaches a log.

const FEEDBACK_CREATE = 'feedback.create';

interface FeedbackContextValue {
  /** Null for someone who may not send feedback: the shell then shows no button. */
  openFeedback: (() => void) | null;
}

const FeedbackContext = createContext<FeedbackContextValue>({
  openFeedback: null,
});

export function useFeedbackButton(): FeedbackContextValue {
  return useContext(FeedbackContext);
}

export function FeedbackProvider({ children }: { children: ReactNode }) {
  const permissions = usePermissions() ?? [];
  const [open, setOpen] = useState(false);
  const allowed = permissions.includes(FEEDBACK_CREATE);
  return (
    <FeedbackContext.Provider value={{ openFeedback: allowed ? () => setOpen(true) : null }}>
      {children}
      {allowed && open ? <FeedbackDialog onClose={() => setOpen(false)} /> : null}
    </FeedbackContext.Provider>
  );
}

export function FeedbackDialog({ onClose }: { onClose: () => void }) {
  const t = useT();
  const categories = useFeedbackVocabulary(FEEDBACK_CATEGORY_LIST);
  const send = useSendFeedback();
  const [categoryKey, setCategoryKey] = useState('');
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [problem, setProblem] = useState<FeedbackDraftProblem>(null);

  if (send.isSuccess) {
    return (
      <Modal
        open
        onOpenChange={(next) => (next ? undefined : onClose())}
        title={t('feedback.sent.title')}
        description={t('feedback.sent.body', { number: send.data.number })}
      >
        <ButtonBar>
          <Link href="/me/feedback" className={buttonVariants({ variant: 'outline' })} onClick={onClose}>
            {t('feedback.sent.mine')}
          </Link>
          <Button onClick={onClose}>{t('common.close')}</Button>
        </ButtonBar>
      </Modal>
    );
  }

  const submit = () => {
    const found = draftProblem({ categoryKey, title, description });
    setProblem(found);
    if (found === null)
      send.mutate({
        categoryKey,
        title: title.trim(),
        description: description.trim(),
      });
  };

  return (
    <FormDialog
      title={t('feedback.dialog.title')}
      submitLabel={send.isPending ? t('feedback.dialog.sending') : t('feedback.dialog.send')}
      pending={send.isPending}
      error={send.error ?? undefined}
      codes={{ rate_limited: t('feedback.dialog.rateLimited') }}
      onSubmit={submit}
      onClose={onClose}
      formProps={{ 'data-feedback-form': '' }}
    >
      <Field required id="feedback-category" label={t('feedback.dialog.category')} error={problem === 'category' ? t('feedback.dialog.categoryRequired') : undefined}>
        <Select id="feedback-category" value={categoryKey} aria-invalid={problem === 'category'} onChange={(event) => setCategoryKey(event.target.value)}>
          <option value="">{categories.isError ? t('feedback.dialog.categoriesFailed') : t('feedback.dialog.categoryChoose')}</option>
          {activeRows(categories.data).map((row) => (
            <option key={row.key} value={row.key}>
              {row.label}
            </option>
          ))}
        </Select>
      </Field>
      <Field
        required
        id="feedback-title"
        label={t('feedback.dialog.titleField')}
        hint={t('feedback.dialog.titleHint', { max: TITLE_MAX })}
        error={problem === 'title' ? t('feedback.dialog.titleRequired', { max: TITLE_MAX }) : undefined}
      >
        <TextInput id="feedback-title" value={title} aria-invalid={problem === 'title'} onChange={(event) => setTitle(event.target.value)} />
      </Field>
      <Field
        required
        id="feedback-description"
        label={t('feedback.dialog.description')}
        hint={t('feedback.dialog.descriptionHint', { max: DESCRIPTION_MAX })}
        error={problem === 'description' ? t('feedback.dialog.descriptionRequired', { max: DESCRIPTION_MAX }) : undefined}
      >
        <TextArea
          id="feedback-description"
          rows={6}
          value={description}
          aria-invalid={problem === 'description'}
          onChange={(event) => setDescription(event.target.value)}
        />
      </Field>
    </FormDialog>
  );
}
