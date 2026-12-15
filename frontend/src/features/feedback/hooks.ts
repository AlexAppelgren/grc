'use client';

import { keepPreviousData, useMutation, useQuery, useQueryClient, type UseMutationResult, type UseQueryResult } from '@tanstack/react-query';

import * as feedback from '@/features/feedback/api';
import type { FeedbackCreate, FeedbackFilters, FeedbackOut, FeedbackTriage, Page } from '@/features/feedback/types';
import { useVocabularyValues } from '@/features/vocabularies/hooks';
import type { VocabularyRow } from '@/features/vocabularies/types';

// Query keys and invalidation for feedback (playbook 6.1). Sending and triage
// both change the lists, so both invalidate everything under `feedback`.

export const feedbackKeys = {
  all: ['feedback'] as const,
  mine: (offset: number) => ['feedback', 'mine', offset] as const,
  list: (filters: FeedbackFilters, offset: number) => ['feedback', 'list', filters, offset] as const,
};

export const FEEDBACK_PAGE = 20;

/** The vocabularies whose rows name a piece of feedback's category and status. */
export const FEEDBACK_CATEGORY_LIST = 'feedback_category';
export const FEEDBACK_STATUS_LIST = 'feedback_status';

/** A list's rows, retired ones too: an old piece of feedback still names its retired category. */
export function useFeedbackVocabulary(list: string, enabled = true): UseQueryResult<VocabularyRow[]> {
  return useVocabularyValues(list, true, enabled);
}

export function useMyFeedback(offset: number): UseQueryResult<Page<FeedbackOut>> {
  return useQuery({
    queryKey: feedbackKeys.mine(offset),
    queryFn: () => feedback.listMyFeedback({ limit: FEEDBACK_PAGE, offset }),
    placeholderData: keepPreviousData,
  });
}

export function useFeedbackList(filters: FeedbackFilters, offset: number): UseQueryResult<Page<FeedbackOut>> {
  return useQuery({
    queryKey: feedbackKeys.list(filters, offset),
    queryFn: () => feedback.listFeedback(filters, { limit: FEEDBACK_PAGE, offset }),
    placeholderData: keepPreviousData,
  });
}

export function useSendFeedback(): UseMutationResult<FeedbackOut, unknown, Omit<FeedbackCreate, 'pagePath' | 'appVersion'>> {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (body) => feedback.createFeedback({ ...body, pagePath: feedback.currentPagePath(), appVersion: feedback.APP_VERSION }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: feedbackKeys.all }),
  });
}

/**
 * The team's decision. A 409 `stale_write` means someone decided first, so the
 * lists are read again on failure too: the row then shows where it stands.
 */
export function useTriageFeedback(): UseMutationResult<FeedbackOut, unknown, { item: Pick<FeedbackOut, 'id' | 'version'>; body: FeedbackTriage }> {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ item, body }) => feedback.triageFeedback(item.id, item.version, body),
    onSettled: () => queryClient.invalidateQueries({ queryKey: feedbackKeys.all }),
  });
}
