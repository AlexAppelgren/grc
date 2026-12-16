import { catalogs, type MessageKey } from './messages';

import type { Translate } from './index';

/**
 * The sentence for a refusal the API named by its `code`, in the reader's
 * language, or undefined when the catalog has none for that code. A code has
 * a sentence in every catalog under `problem.code.<code>`.
 */
export function problemCodeText(code: string, t: Translate): string | undefined {
  const key = `problem.code.${code}`;
  return Object.hasOwn(catalogs.en, key) ? t(key as MessageKey) : undefined;
}

const VALIDATION_ERROR = 'validation_error';

/**
 * The codes raised in many places for many reasons. The catalog says what
 * kind of refusal it is; which limit, value or state it was about is only in
 * the server's `detail` (English), so that line stays visible beside it.
 */
const SERVER_LINE_CODES: ReadonlySet<string> = new Set([VALIDATION_ERROR, 'unknown_key', 'invalid_transition']);

/** The rule an entry of a 422's `errors` broke, by the sentence that says it. A rule not listed reads as the code's own sentence. */
const RULE_KEYS: ReadonlyMap<unknown, MessageKey> = new Map<unknown, MessageKey>([
  ['required', 'problem.rule.required'],
  ['blank', 'problem.rule.required'],
  ['length', 'problem.rule.length'],
  ['too_long', 'problem.rule.length'],
  ['too_short', 'problem.rule.length'],
  ['out_of_range', 'problem.rule.range'],
  ['range', 'problem.rule.range'],
  ['below_minimum', 'problem.rule.range'],
  ['minimum', 'problem.rule.range'],
  ['negative', 'problem.rule.range'],
  ['duplicate', 'problem.rule.duplicate'],
  ['too_many', 'problem.rule.tooMany'],
  ['max_items', 'problem.rule.tooMany'],
  ['enum', 'problem.rule.choice'],
  ['one_of', 'problem.rule.choice'],
  ['unknown_key', 'problem.rule.choice'],
  ['unknown_kind', 'problem.rule.choice'],
]);

function withServerLine(said: string, detail: unknown, t: Translate): string {
  return typeof detail === 'string' && detail !== '' ? t('problem.serverLine', { said, detail }) : said;
}

function ruleSentence(entry: unknown, t: Translate): string {
  const rule = typeof entry === 'object' && entry !== null ? (entry as { code?: unknown }).code : undefined;
  return t(RULE_KEYS.get(rule) ?? 'problem.code.validation_error');
}

/**
 * One entry of a 422's `errors` (`field`, `code`, `detail`) in the reader's
 * language: the sentence for the rule it broke, then the server's line.
 */
export function fieldErrorText(entry: { code?: unknown; detail?: unknown }, t: Translate): string {
  return withServerLine(ruleSentence(entry, t), entry.detail, t);
}

/**
 * A refusal of one of the codes raised for many reasons, in the reader's
 * language: the catalog's sentence for the code, or for the rule a 422 names,
 * followed by the server's own line. Undefined for every other code. A list
 * of refusals a run kept reads its rows through this, and keeps the server's
 * sentence for the rest.
 */
export function serverLineText(problem: { code: string; detail: string; errors?: readonly unknown[] }, t: Translate): string | undefined {
  if (!SERVER_LINE_CODES.has(problem.code)) return undefined;
  const said = problem.code === VALIDATION_ERROR ? ruleSentence(problem.errors?.[0], t) : t(`problem.code.${problem.code}` as MessageKey);
  return withServerLine(said, problem.detail, t);
}

/**
 * A refusal in the reader's language, from its `code`: the catalog's
 * sentence, with the server's own line for the codes whose detail alone names
 * what was wrong. Undefined when the catalog has no sentence for the code;
 * the caller then shows the detail as the server wrote it.
 */
export function problemText(problem: { code: string; detail: string; errors?: readonly unknown[] }, t: Translate): string | undefined {
  return serverLineText(problem, t) ?? problemCodeText(problem.code, t);
}
