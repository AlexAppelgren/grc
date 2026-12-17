import { describe, expect, it } from 'vitest';

import { pillTones } from '@/components/ui/pill-tones';

import { AA_NON_TEXT, AA_NORMAL_TEXT, contrastRatio, flatten, NON_TEXT, PAIRS, type Pair } from './contrast';
import { computeVars, readStyle, resolveName, type Theme, type VarMap } from './css-vars.test-helper';

// Playbook 6.3: contrast is pinned by a unit test against WCAG AA for every
// text-on-surface pair the design uses, in both themes, including all six
// pill tones. Values are resolved from theme.css, shadcn/ui's variables and the
// product's own. The pairs live in contrast.ts, which the NFR-S9 journey
// measures in a browser too; the pill pairs are added here.

const themeCss = readStyle('theme.css');

// Each tone on its own fill, and outlined (a tenant tag) on the surfaces it sits on.
function pillPairs(theme: Theme): Pair[] {
  return [
    ...Object.entries(pillTones).map(([tone, { background, text }]) => ({ name: `pill ${tone} (${theme})`, fg: text, bg: background })),
    ...Object.entries(pillTones).map(([tone, { text }]) => ({ name: `outlined ${tone} pill on surface`, fg: text, bg: '--card' })),
    { name: 'outlined information pill on subtle', fg: pillTones.information.text, bg: '--muted' },
  ];
}

function varsFor(theme: Theme): VarMap {
  return computeVars([themeCss], theme);
}

describe('WCAG AA contrast for every text-on-surface pair (playbook 6.3)', () => {
  for (const theme of ['light', 'dark'] as const) {
    const vars = varsFor(theme);
    describe(theme, () => {
      it.each([...PAIRS, ...pillPairs(theme)])('$name is at least 4.5:1', ({ fg, bg }) => {
        const ratio = contrastRatio(resolveName(vars, fg), resolveName(vars, bg));
        expect(ratio).toBeGreaterThanOrEqual(AA_NORMAL_TEXT);
      });
      it.each(NON_TEXT)('$name is at least 3:1', ({ fg, bg }) => {
        const ratio = contrastRatio(resolveName(vars, fg), resolveName(vars, bg));
        expect(ratio).toBeGreaterThanOrEqual(AA_NON_TEXT);
      });
    });
  }

  it('the six pill tones and only those are checked', () => {
    expect(Object.keys(pillTones).sort()).toEqual(['brand', 'information', 'negative', 'notice', 'positive', 'warning']);
  });

  it('the ratio formula matches the WCAG reference values', () => {
    expect(contrastRatio('#000000', '#ffffff')).toBeCloseTo(21, 5);
    expect(contrastRatio('#ffffff', '#ffffff')).toBeCloseTo(1, 5);
    expect(contrastRatio('rgba(255, 255, 255, 0.5)', '#000000')).toBeGreaterThan(1);
  });

  it('reads the colours a browser computes', () => {
    expect(contrastRatio('rgb(0, 0, 0)', 'rgb(255, 255, 255)')).toBeCloseTo(21, 5);
    // The theme is written in oklch; Chromium computes it as oklch, oklab or lab depending on how it was mixed.
    expect(contrastRatio('oklch(0 0 0)', 'oklch(1 0 0)')).toBeCloseTo(21, 3);
    expect(contrastRatio('oklab(0 0 0)', 'oklch(1 0 0 / 100%)')).toBeCloseTo(21, 3);
    // shadcn's neutral-500 is #737373: 4.74:1 on white.
    expect(contrastRatio('oklch(0.556 0 0)', '#ffffff')).toBeCloseTo(4.74, 1);
    // red-700 is #c10007 in Tailwind 4's palette: about 6.3:1 on white.
    expect(contrastRatio('oklch(0.505 0.213 27.518)', '#ffffff')).toBeGreaterThan(5.5);
    // Chromium writes some computed colours in CIE lab (D50): white, black, and #737373 at L 48.5.
    expect(contrastRatio('lab(0 0 0)', 'lab(100 0 0)')).toBeCloseTo(21, 2);
    expect(contrastRatio('lab(48.4927 0 0)', '#ffffff')).toBeCloseTo(4.74, 1);
    expect(contrastRatio('lch(0% 0 0)', 'lab(100% 0 0 / 1)')).toBeCloseTo(21, 2);
    // Pure red is lab(54.29 80.8 69.89) under D50.
    expect(contrastRatio('lab(54.29 80.8 69.89)', '#ffffff')).toBeCloseTo(contrastRatio('#ff0000', '#ffffff'), 1);
  });

  it('flattens translucent backgrounds onto the first opaque one behind them', () => {
    // Innermost first: a clear pill, a half-white wash, then a black card.
    expect(flatten(['rgba(0, 0, 0, 0)', 'rgba(255, 255, 255, 0.5)', 'rgb(0, 0, 0)', 'rgb(255, 0, 0)'])).toBe('rgb(127.5, 127.5, 127.5)');
    expect(flatten(['#ffffff'])).toBe('rgb(255, 255, 255)');
  });

  it('refuses to measure against a background it cannot see', () => {
    expect(() => flatten(['rgba(0, 0, 0, 0)'])).toThrow('no opaque background');
    expect(() => contrastRatio('hsl(120 50% 50%)', '#ffffff')).toThrow('cannot parse colour');
  });
});
