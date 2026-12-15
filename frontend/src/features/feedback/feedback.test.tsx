import { renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import * as feedback from '@/features/feedback/api';
import { activeRows, draftProblem, feedbackStatusTone, presentFeedbackStatus, triageProblem, vocabularyLabel } from '@/features/feedback/feedback-presentation';
import { feedbackKeys, useFeedbackList, useFeedbackVocabulary, useMyFeedback, useSendFeedback, useTriageFeedback } from '@/features/feedback/hooks';
import type { FeedbackOut } from '@/features/feedback/types';
import type { VocabularyRow } from '@/features/vocabularies/types';
import { installAdapter, queryWrapper, resetApiForTests } from '@/shared/testing/api-adapter';

// Feedback's data layer (SEB edition): the routes it calls, what it sends with
// a piece of feedback (the page's path only, and the build), and how its pills
// and form checks read.

const item: FeedbackOut = {
  id: 'f1',
  number: 7,
  categoryKey: 'idea',
  statusKey: 'received',
  statusKind: 'open',
  title: 'Export the roadmap',
  description: 'A PDF of the roadmap would help the board.',
  pagePath: '/roadmap',
  appVersion: '1.2.3',
  createdBy: { id: 'u1', name: 'Sara Lindqvist' },
  createdAt: '2026-12-15T09:00:00Z',
  response: '',
  respondedBy: null,
  respondedAt: null,
  version: 1,
};

function row(key: string, overrides: Partial<VocabularyRow> = {}): VocabularyRow {
  return {
    key,
    kind: null,
    label: key.toUpperCase(),
    labels: {},
    usageNote: '',
    sortOrder: 1,
    active: true,
    isSystem: false,
    isDefault: false,
    usageCount: 0,
    extra: {},
    ...overrides,
  };
}

beforeEach(() => {
  resetApiForTests();
  vi.stubGlobal('location', { pathname: '/roadmap', search: '?q=secret', assign: vi.fn() });
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('the feedback routes', () => {
  it('sends, lists mine, lists all under filters, and triages with the version', async () => {
    const sent = installAdapter((s) => ({ status: s.method === 'post' ? 201 : 200, data: s.method === 'get' ? { items: [item], total: 1 } : item }));
    await feedback.createFeedback({ categoryKey: 'idea', title: 't', description: 'd', pagePath: '/x', appVersion: '1' });
    expect((await feedback.listMyFeedback({ limit: 20, offset: 0 })).total).toBe(1);
    await feedback.listFeedback({ statusKind: 'open', category: 'idea' }, { limit: 20, offset: 20 });
    expect((await feedback.triageFeedback('f/1', 3, { statusKey: 'done', response: 'Shipped.' })).id).toBe('f1');
    expect(sent.map((s) => [s.method, s.path])).toEqual([
      ['post', '/api/v1/feedback'],
      ['get', '/api/v1/feedback/mine'],
      ['get', '/api/v1/feedback'],
      ['patch', '/api/v1/feedback/f%2F1'],
    ]);
    expect(sent[1]?.params).toEqual({ limit: 20, offset: 0 });
    expect(sent[2]?.params).toEqual({ statusKind: 'open', category: 'idea', limit: 20, offset: 20 });
    expect(sent[3]?.body).toEqual({ statusKey: 'done', response: 'Shipped.' });
  });

  it('reads the page path only, never its query', () => {
    expect(feedback.currentPagePath()).toBe('/roadmap');
  });
});

describe('the feedback hooks', () => {
  it('sends a piece of feedback with the page path and the build, and reads the lists again', async () => {
    const sent = installAdapter((s) => (s.method === 'post' ? { status: 201, data: item } : { status: 200, data: { items: [], total: 0 } }));
    const { wrapper, queryClient } = queryWrapper();
    const mine = renderHook(() => useMyFeedback(0), { wrapper });
    await waitFor(() => expect(mine.result.current.isSuccess).toBe(true));
    const send = renderHook(() => useSendFeedback(), { wrapper });
    await send.result.current.mutateAsync({ categoryKey: 'idea', title: 'Export', description: 'Please.' });
    expect(sent.find((s) => s.method === 'post')?.body).toEqual({
      categoryKey: 'idea',
      title: 'Export',
      description: 'Please.',
      pagePath: '/roadmap',
      appVersion: feedback.APP_VERSION,
    });
    await waitFor(() => expect(sent.filter((s) => s.path === '/api/v1/feedback/mine')).toHaveLength(2));
    expect(queryClient.getQueryState(feedbackKeys.mine(0))?.status).toBe('success');
  });

  it('lists everyone’s feedback under filters, and reads it again after a refused triage too', async () => {
    const sent = installAdapter((s) =>
      s.method === 'patch' ? { status: 409, data: { code: 'stale_write', detail: 'Changed.' } } : { status: 200, data: { items: [item], total: 1 } },
    );
    const { wrapper } = queryWrapper();
    const list = renderHook(() => useFeedbackList({ statusKind: 'open' }, 0), { wrapper });
    await waitFor(() => expect(list.result.current.data?.items).toHaveLength(1));
    const triage = renderHook(() => useTriageFeedback(), { wrapper });
    await expect(triage.result.current.mutateAsync({ item, body: { statusKey: 'done', response: 'x' } })).rejects.toBeDefined();
    await waitFor(() => expect(sent.filter((s) => s.method === 'get')).toHaveLength(2));
    expect(sent[0]?.params).toEqual({ statusKind: 'open', limit: 20, offset: 0 });
  });

  it('reads a vocabulary with its retired rows', async () => {
    const sent = installAdapter(() => ({ status: 200, data: [row('idea')] }));
    const { wrapper } = queryWrapper();
    const rows = renderHook(() => useFeedbackVocabulary('feedback_category'), { wrapper });
    await waitFor(() => expect(rows.result.current.data).toHaveLength(1));
    expect(sent[0]?.path).toBe('/api/v1/vocab/feedback_category');
    expect(sent[0]?.params).toEqual({ includeRetired: true });
  });
});

describe('the feedback presentation', () => {
  it('tones the status pill by its kind and labels it from the vocabulary', () => {
    expect(feedbackStatusTone).toEqual({ open: 'notice', closed: 'information' });
    expect(presentFeedbackStatus(item, [row('received', { label: 'Received' })])).toEqual([
      { key: 'status:received', label: 'Received', tone: 'notice', order: 10 },
    ]);
    expect(presentFeedbackStatus({ statusKey: 'done', statusKind: 'closed' }, undefined)).toEqual([
      { key: 'status:done', label: 'done', tone: 'information', order: 10 },
    ]);
    expect(presentFeedbackStatus({ statusKey: 'x', statusKind: 'later' as 'open' }, [])).toEqual([]);
  });

  it('labels a key from its row, or shows the key while the list loads', () => {
    expect(vocabularyLabel([row('idea', { label: 'Idea' })], 'idea')).toBe('Idea');
    expect(vocabularyLabel(undefined, 'idea')).toBe('idea');
  });

  it('offers active rows in the list’s order', () => {
    const rows = [row('b', { sortOrder: 2 }), row('a', { sortOrder: 1 }), row('old', { active: false })];
    expect(activeRows(rows).map((r) => r.key)).toEqual(['a', 'b']);
    expect(activeRows(undefined)).toEqual([]);
  });

  it('checks a draft field by field', () => {
    const ok = { categoryKey: 'idea', title: 'A title', description: 'What I saw.' };
    expect(draftProblem(ok)).toBeNull();
    expect(draftProblem({ ...ok, categoryKey: '' })).toBe('category');
    expect(draftProblem({ ...ok, title: '   ' })).toBe('title');
    expect(draftProblem({ ...ok, title: 'x'.repeat(201) })).toBe('title');
    expect(draftProblem({ ...ok, description: '' })).toBe('description');
    expect(draftProblem({ ...ok, description: 'x'.repeat(5001) })).toBe('description');
  });

  it('asks for an answer before closing, and keeps it within the limit', () => {
    expect(triageProblem('closed', ' ')).toBe('response');
    expect(triageProblem('closed', 'Done.')).toBeNull();
    expect(triageProblem('open', '')).toBeNull();
    expect(triageProblem(undefined, 'x'.repeat(5001))).toBe('responseLength');
  });
});
