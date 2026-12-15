// The seed anchors every date to the organisation's local today (Europe/Stockholm) plus a fixed
// number of days, never a literal date (backend-dotnet, Seed/E2ESeed.cs: `seed.Day(n)`). A
// journey derives the same day the same way and renders it as the screen does
// (src/shared/utils/format.ts), so it passes whatever real day it runs on.

type Language = 'en' | 'sv';

const TAGS: Record<Language, string> = { en: 'en-GB', sv: 'sv-SE' };

/** The organisation's local today plus `offsetDays`, as a UTC midnight. */
export function seededDay(offsetDays: number): Date {
  const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Stockholm', year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
  const [year, month, day] = today.split('-').map(Number);
  return new Date(Date.UTC(year ?? 1970, (month ?? 1) - 1, (day ?? 1) + offsetDays));
}

/** YYYY-MM-DD, as a date field takes it. */
export function seededIsoDay(offsetDays: number): string {
  return seededDay(offsetDays).toISOString().slice(0, 10);
}

/** A plain date as `formatDate` renders it: "4 Jan 2027". */
export function seededDateText(offsetDays: number, language: Language = 'en'): string {
  return new Intl.DateTimeFormat(TAGS[language], { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' }).format(seededDay(offsetDays));
}

/** A date the source stated to the month: "March 2026". */
export function seededMonthText(offsetDays: number, language: Language = 'en'): string {
  return new Intl.DateTimeFormat(TAGS[language], { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(seededDay(offsetDays));
}

/** A date the source stated to the quarter, and a roadmap quarter's heading: "Q1 2027". */
export function seededQuarterText(offsetDays: number, language: Language = 'en'): string {
  const day = seededDay(offsetDays);
  const quarter = Math.floor(day.getUTCMonth() / 3) + 1;
  return language === 'sv' ? `kv. ${quarter} ${day.getUTCFullYear()}` : `Q${quarter} ${day.getUTCFullYear()}`;
}
