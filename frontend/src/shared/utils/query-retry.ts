import { problemStatus } from '@/shared/utils/problem';

/**
 * Whether a read that failed is asked once more. A refusal is an answer: the
 * API said no permission, not found or not valid, and asking again gets the
 * same words after a longer wait on a blank screen. Only a failure that may
 * pass is retried, once: no answer at all, or an error on the server's side.
 */
export function retryQuery(failureCount: number, error: unknown): boolean {
  const status = problemStatus(error);
  if (status !== null && status >= 400 && status < 500) return false;
  return failureCount < 1;
}
