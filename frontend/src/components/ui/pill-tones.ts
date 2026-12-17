// The ONLY place the pill tones are listed (playbook 6.7,
// design/system/pills-and-labels.md). Six tones: `information` is the neutral
// one, `notice` blue, `positive` green, `warning` amber, `negative` red and
// `brand` violet, the shared library's own. There is no seventh, and no
// component accepts a colour. Each tone is a fill and its text, two variables
// of theme.css that switch with the theme class, so a .dark swatch inside a
// light page takes the dark pair. Every pair passes WCAG AA in both themes
// (contrast.test.ts).
//
// ESLint forbids importing this file outside components/ui, features/shared
// and features/**/*-presentation.ts, so a screen can never pick a tone.

export const pillTones = {
  information: { background: '--pill-information', text: '--pill-information-foreground' },
  notice: { background: '--pill-notice', text: '--pill-notice-foreground' },
  positive: { background: '--pill-positive', text: '--pill-positive-foreground' },
  warning: { background: '--pill-warning', text: '--pill-warning-foreground' },
  negative: { background: '--pill-negative', text: '--pill-negative-foreground' },
  brand: { background: '--pill-brand', text: '--pill-brand-foreground' },
} as const;

export type PillTone = keyof typeof pillTones;

export const pillToneNames = Object.keys(pillTones) as readonly PillTone[];
