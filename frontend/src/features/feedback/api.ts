import type { FeedbackCreate, FeedbackFilters, FeedbackOut, FeedbackTriage, Page } from '@/features/feedback/types';
import { api, segment } from '@/shared/utils/api-client';

// Thin typed wrappers returning `.data` (playbook 6.1) over the feedback
// routes (backend-dotnet Modules/Feedback/Feedback.cs).

const FEEDBACK = '/api/v1/feedback';

/** The build the browser runs, for the team to reproduce what was reported: APP_VERSION at build time, else the package version (next.config.ts). */
export const APP_VERSION = process.env.NEXT_PUBLIC_APP_VERSION ?? '';

/** Where the person is: the path only. A query or fragment can carry a search or a record's content. */
export function currentPagePath(): string {
  return window.location.pathname;
}

export async function createFeedback(body: FeedbackCreate): Promise<FeedbackOut> {
  return (await api.post<FeedbackOut>(FEEDBACK, body)).data;
}

export async function listMyFeedback(page: { limit: number; offset: number }): Promise<Page<FeedbackOut>> {
  return (await api.get<Page<FeedbackOut>>(`${FEEDBACK}/mine`, { params: page })).data;
}

export async function listFeedback(filters: FeedbackFilters, page: { limit: number; offset: number }): Promise<Page<FeedbackOut>> {
  return (await api.get<Page<FeedbackOut>>(FEEDBACK, { params: { ...filters, ...page } })).data;
}

/** Changes the status and the answer; `version` goes in If-Match, so a stale write is refused with 409 `stale_write`. */
export async function triageFeedback(id: string, version: number, body: FeedbackTriage): Promise<FeedbackOut> {
  return (await api.patch<FeedbackOut>(`${FEEDBACK}/${segment(id)}`, body, { version })).data;
}
