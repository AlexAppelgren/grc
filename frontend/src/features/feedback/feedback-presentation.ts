import type { PillTone } from '@/components/ui/pill-tones';
import type { FeedbackOut, FeedbackStatusKind } from '@/features/feedback/types';
import type { PresentedPill } from '@/features/shared/presentation-types';
import type { VocabularyRow } from '@/features/vocabularies/types';

// Pills and labels for feedback (design/system/pills-and-labels.md, "Kind
// (feedback status)"). The status's fixed kind decides the tone, never a
// person and never the row's key: open is being worked on, as a running agent
// is (notice); closed is a decision made on purpose, a neutral fact
// (information), whether it was done or declined. The label is the
// feedback_status row's, in the person's language.

export const feedbackStatusTone: Record<FeedbackStatusKind, PillTone> = {
  open: 'notice',
  closed: 'information',
};

/** A vocabulary row's label by key, or the key itself while the list loads or for a key it does not hold. */
export function vocabularyLabel(rows: readonly Pick<VocabularyRow, 'key' | 'label'>[] | undefined, key: string): string {
  return rows?.find((row) => row.key === key)?.label ?? key;
}

export function presentFeedbackStatus(
  item: Pick<FeedbackOut, 'statusKey' | 'statusKind'>,
  statuses: readonly Pick<VocabularyRow, 'key' | 'label'>[] | undefined,
): PresentedPill[] {
  const tone = feedbackStatusTone[item.statusKind];
  if (tone === undefined) return [];
  return [{ key: `status:${item.statusKey}`, label: vocabularyLabel(statuses, item.statusKey), tone, order: 10 }];
}

/** The rows a picker offers: active ones, in the list's order. */
export function activeRows(rows: readonly VocabularyRow[] | undefined): VocabularyRow[] {
  return (rows ?? []).filter((row) => row.active).sort((a, b) => a.sortOrder - b.sortOrder);
}

export const TITLE_MAX = 200;
export const DESCRIPTION_MAX = 5000;
export const RESPONSE_MAX = 5000;

export type FeedbackDraftProblem = 'category' | 'title' | 'description' | null;

/** What the form must fix before it is sent, the first field first; the server checks the same and stays the judge. */
export function draftProblem(draft: { categoryKey: string; title: string; description: string }): FeedbackDraftProblem {
  if (draft.categoryKey === '') return 'category';
  const title = draft.title.trim();
  if (title.length === 0 || title.length > TITLE_MAX) return 'title';
  const description = draft.description.trim();
  if (description.length === 0 || description.length > DESCRIPTION_MAX) return 'description';
  return null;
}

/** A closed status needs an answer for the sender (the server refuses one without). */
export function triageProblem(kind: FeedbackStatusKind | undefined, response: string): 'response' | 'responseLength' | null {
  const trimmed = response.trim();
  if (trimmed.length > RESPONSE_MAX) return 'responseLength';
  return kind === 'closed' && trimmed.length === 0 ? 'response' : null;
}
