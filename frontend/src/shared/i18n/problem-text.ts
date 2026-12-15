import { catalogs, type MessageKey } from './messages';

import type { Translate } from './index';

/**
 * The sentence for a refusal the API named by its `code`, in the reader's
 * language, or undefined when the catalog has none for that code.
 *
 * The API writes `detail` in English only. A code whose meaning is the same
 * wherever it is raised has a sentence in every catalog under
 * `problem.code.<code>`; a code whose detail names the one thing that was
 * wrong (`validation_error`, `unknown_key`, `invalid_transition`) has none,
 * and its detail is shown as the server wrote it.
 */
export function problemCodeText(code: string, t: Translate): string | undefined {
  const key = `problem.code.${code}`;
  return Object.hasOwn(catalogs.en, key) ? t(key as MessageKey) : undefined;
}
