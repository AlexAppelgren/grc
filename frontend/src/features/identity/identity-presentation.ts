import type { UserSession } from '@/features/identity/types';
import type { PresentedPill } from '@/features/shared/presentation-types';
import type { Translate } from '@/shared/i18n';

// Pills and derived text for the identity screens (design/screens/me-*.html,
// design/system/pills-and-labels.md). Tone comes from the kind or the slot,
// labels from the catalog; the screen renders what comes back.

export type SessionFacts = Pick<UserSession, 'current'>;

export function presentSession(session: SessionFacts, t: Translate): PresentedPill[] {
  if (!session.current) return [];
  return [{ key: 'session:current', label: t('me.sessions.thisDevice'), tone: 'positive', order: 10 }];
}

const BROWSERS: readonly [RegExp, string][] = [
  [/Edg(e|A|iOS)?\//, 'Edge'],
  [/OPR\/|Opera/, 'Opera'],
  [/SamsungBrowser\//, 'Samsung Internet'],
  [/Firefox\/|FxiOS\//, 'Firefox'],
  [/CriOS\//, 'Chrome'],
  [/Chrome\//, 'Chrome'],
  [/Safari\//, 'Safari'],
];

const SYSTEMS: readonly [RegExp, string][] = [
  [/iPhone/, 'iPhone'],
  [/iPad/, 'iPad'],
  [/Android/, 'Android'],
  [/Windows/, 'Windows'],
  [/Mac OS X|Macintosh/, 'macOS'],
  [/CrOS/, 'ChromeOS'],
  [/Linux/, 'Linux'],
];

function firstMatch(table: readonly [RegExp, string][], userAgent: string): string | null {
  for (const [pattern, name] of table) if (pattern.test(userAgent)) return name;
  return null;
}

// "Chrome on Windows" from a user agent string; the raw string when nothing
// is recognised, and the catalog's unknown-device text when it is empty.
export function describeDevice(userAgent: string | null | undefined, t: Translate): string {
  const ua = (userAgent ?? '').trim();
  if (ua === '') return t('common.unknownDevice');
  const browser = firstMatch(BROWSERS, ua);
  const os = firstMatch(SYSTEMS, ua);
  if (browser !== null && os !== null) return t('common.on', { browser, os });
  return browser ?? os ?? (ua.length > 60 ? `${ua.slice(0, 57)}…` : ua);
}
