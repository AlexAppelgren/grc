// WCAG AA contrast (playbook 6.3, NFR-03): the ratio formula and the named
// pairs the design uses, shared by the unit test (contrast.test.ts, which
// resolves the pairs from the stylesheets) and the NFR-S9 journey
// (tests/e2e/shared.journey.spec.ts, which resolves them from the colours
// the browser computes). The pairs are the table in
// design/system/foundations.md "Contrast". The pill tones are not listed
// here: ESLint keeps pill-tones out of src/ outside the places that map
// tones, so the unit test adds them and the journey measures every rendered
// pill instead.

export const AA_NORMAL_TEXT = 4.5;
// WCAG 1.4.11: a field boundary and the focus ring against their surface.
export const AA_NON_TEXT = 3;

interface Rgba {
  r: number;
  g: number;
  b: number;
  a: number;
}

/** sRGB 0..255 from linear light, clamped into the gamut as a browser paints it. */
function encode(linear: number): number {
  const c = Math.min(1, Math.max(0, linear));
  return 255 * (c <= 0.0031308 ? 12.92 * c : 1.055 * c ** (1 / 2.4) - 0.055);
}

/** OKLab to sRGB (Björn Ottosson's matrices, which CSS Color 4 uses). */
function fromOklab(l: number, a: number, b: number, alpha: number): Rgba {
  const l_ = (l + 0.3963377774 * a + 0.2158037573 * b) ** 3;
  const m_ = (l - 0.1055613458 * a - 0.0638541728 * b) ** 3;
  const s_ = (l - 0.0894841775 * a - 1.291485548 * b) ** 3;
  return {
    r: encode(4.0767416621 * l_ - 3.3077115913 * m_ + 0.2309699292 * s_),
    g: encode(-1.2684380046 * l_ + 2.6097574011 * m_ - 0.3413193965 * s_),
    b: encode(-0.0041960863 * l_ - 0.7034186147 * m_ + 1.707614701 * s_),
    a: alpha,
  };
}

/** CIE Lab (D50, as CSS Color 4 defines it) to sRGB, through XYZ and the Bradford-adapted D50 matrix. */
function fromLab(l: number, a: number, b: number, alpha: number): Rgba {
  const epsilon = 216 / 24389;
  const kappa = 24389 / 27;
  const fy = (l + 16) / 116;
  const fx = fy + a / 500;
  const fz = fy - b / 200;
  const x = 0.96422 * (fx ** 3 > epsilon ? fx ** 3 : (116 * fx - 16) / kappa);
  const y = l > kappa * epsilon ? fy ** 3 : l / kappa;
  const z = 0.82521 * (fz ** 3 > epsilon ? fz ** 3 : (116 * fz - 16) / kappa);
  return {
    r: encode(3.1338561 * x - 1.6168667 * y - 0.4906146 * z),
    g: encode(-0.9787684 * x + 1.9161415 * y + 0.033454 * z),
    b: encode(0.0719453 * x - 0.2289914 * y + 1.4052427 * z),
    a: alpha,
  };
}

/** A number of a CSS colour function: a percentage of `whole`, or the number as it stands; `none` is 0. */
function amount(part: string, whole: number): number {
  if (part === 'none') return 0;
  return part.endsWith('%') ? (Number(part.slice(0, -1)) / 100) * whole : Number(part);
}

function parseColour(value: string): Rgba {
  const v = value.trim().toLowerCase();
  const hex = /^#([0-9a-f]{3}|[0-9a-f]{6})$/.exec(v);
  if (hex) {
    let h = hex[1] ?? '';
    if (h.length === 3) h = h.split('').map((c) => c + c).join('');
    return { r: parseInt(h.slice(0, 2), 16), g: parseInt(h.slice(2, 4), 16), b: parseInt(h.slice(4, 6), 16), a: 1 };
  }
  const rgb = /^rgba?\(([^)]+)\)$/.exec(v);
  if (rgb) {
    const parts = (rgb[1] ?? '').split(',').map((p) => Number(p.trim()));
    return { r: parts[0] ?? 0, g: parts[1] ?? 0, b: parts[2] ?? 0, a: parts[3] ?? 1 };
  }
  // The theme is written in oklch. Chromium computes a colour as oklch, oklab or CIE lab
  // depending on how it was mixed: `oklch(L C H / A)`, `oklab(L a b / A)`, `lab(L a b / A)`.
  const lab = /^(oklch|oklab|lch|lab)\(\s*([^\s/]+)\s+([^\s/]+)\s+([^\s/]+)\s*(?:\/\s*([^\s)]+)\s*)?\)$/.exec(v);
  if (lab) {
    const [, kind, l, x, y, alpha] = lab;
    const opacity = alpha === undefined ? 1 : amount(alpha, 1);
    const ok = kind === 'oklch' || kind === 'oklab';
    const lightness = amount(l ?? '0', ok ? 1 : 100);
    // Percentages of a and b, or of chroma, are of 0.4 in OKLab, 125 in Lab and 150 in LCH.
    const scale = ok ? 0.4 : kind === 'lab' ? 125 : 150;
    let [p, q] = [amount(x ?? '0', scale), amount(y ?? '0', scale)];
    if (kind === 'oklch' || kind === 'lch') {
      const hue = (amount(y ?? '0', 360) * Math.PI) / 180;
      [p, q] = [p * Math.cos(hue), p * Math.sin(hue)];
    }
    return ok ? fromOklab(lightness, p, q, opacity) : fromLab(lightness, p, q, opacity);
  }
  throw new Error(`contrast: cannot parse colour "${value}"`);
}

function composite(fg: Rgba, bg: Rgba): Rgba {
  const a = fg.a;
  return { r: fg.r * a + bg.r * (1 - a), g: fg.g * a + bg.g * (1 - a), b: fg.b * a + bg.b * (1 - a), a: 1 };
}

function channel(c: number): number {
  const s = c / 255;
  return s <= 0.03928 ? s / 12.92 : ((s + 0.055) / 1.055) ** 2.4;
}

function luminance(c: Rgba): number {
  return 0.2126 * channel(c.r) + 0.7152 * channel(c.g) + 0.0722 * channel(c.b);
}

export function contrastRatio(fg: string, bg: string): number {
  const back = parseColour(bg);
  const front = composite(parseColour(fg), back);
  const l1 = luminance(front);
  const l2 = luminance(back);
  return (Math.max(l1, l2) + 0.05) / (Math.min(l1, l2) + 0.05);
}

/**
 * The colour behind an element as the eye sees it: `layers` are the
 * background colours of the element and its ancestors, innermost first. The
 * first opaque one is the base, and every translucent layer inside it is
 * painted over it in turn.
 */
export function flatten(layers: readonly string[]): string {
  const parsed = layers.map(parseColour);
  const base = parsed.findIndex((c) => c.a === 1);
  if (base === -1) throw new Error('contrast: no opaque background behind the element');
  const colour = parsed.slice(0, base).reduceRight((under, over) => composite(over, under), parsed[base] as Rgba);
  return `rgb(${colour.r}, ${colour.g}, ${colour.b})`;
}

/** A foreground and a background, each a custom property name. */
export interface Pair {
  name: string;
  fg: string;
  bg: string;
}

// Every text-on-surface pair the shell and the primitives use, by the
// variables of theme.css: shadcn/ui's names, and the product's for what shadcn
// has none for.
export const PAIRS: readonly Pair[] = [
  { name: 'text on page', fg: '--foreground', bg: '--background' },
  { name: 'text on subtle (banner, code block)', fg: '--foreground', bg: '--muted' },
  { name: 'text on a warning banner', fg: '--foreground', bg: '--warning-soft' },
  { name: 'text on a refusal banner', fg: '--foreground', bg: '--negative-soft' },
  { name: 'text on an added sentence (DiffText ins)', fg: '--foreground', bg: '--positive-soft' },
  { name: 'text on a removed sentence (DiffText del)', fg: '--foreground', bg: '--negative-soft' },
  { name: 'warning pill on a warning banner (waiting for approval)', fg: '--pill-warning-foreground', bg: '--warning-soft' },
  { name: 'text on accent (current row, pressed toggle)', fg: '--accent-foreground', bg: '--accent' },
  { name: 'text on search highlight', fg: '--foreground', bg: '--secondary' },
  { name: 'text on surface', fg: '--foreground', bg: '--card' },
  { name: 'text on surface-2', fg: '--foreground', bg: '--secondary' },
  { name: 'muted on page', fg: '--muted-foreground', bg: '--background' },
  { name: 'muted on subtle (banner, legal margin)', fg: '--muted-foreground', bg: '--muted' },
  { name: 'muted on accent (count or role on the current row)', fg: '--muted-foreground', bg: '--accent' },
  { name: 'muted on surface', fg: '--muted-foreground', bg: '--card' },
  { name: 'button text on button', fg: '--primary-foreground', bg: '--primary' },
  { name: 'secondary button text', fg: '--secondary-foreground', bg: '--secondary' },
  { name: 'negative on surface (danger button)', fg: '--negative', bg: '--card' },
  { name: 'negative on danger hover', fg: '--negative', bg: '--negative-hover' },
  { name: 'negative on a refusal banner', fg: '--negative', bg: '--negative-soft' },
  { name: 'warning on surface (date emphasis)', fg: '--warning', bg: '--card' },
  { name: 'positive on surface (date emphasis)', fg: '--positive', bg: '--card' },
  { name: 'notice on surface (date emphasis)', fg: '--notice', bg: '--card' },
  { name: 'popover text', fg: '--popover-foreground', bg: '--popover' },
  // The rail: shadcn's Sidebar on its own variables.
  { name: 'rail: destination label on the rail', fg: '--sidebar-foreground', bg: '--sidebar' },
  { name: 'rail: role line, count and minimise on the rail', fg: '--sidebar-muted-foreground', bg: '--sidebar' },
  { name: 'rail: current and hovered row', fg: '--sidebar-accent-foreground', bg: '--sidebar-accent' },
  { name: 'rail: role line and count on a current or hovered row', fg: '--sidebar-muted-foreground', bg: '--sidebar-accent' },
  { name: 'rail: language error line in the account menu', fg: '--negative', bg: '--sidebar' },
  // The tab bar and the More sheet below 1024 px. Named for the bar or the
  // sheet even where a generic pair covers the same variables, so a later
  // change fails by name.
  { name: 'tab bar: tab label on the bar', fg: '--muted-foreground', bg: '--popover' },
  { name: 'tab bar: current tab label', fg: '--primary-foreground', bg: '--primary' },
  { name: 'more sheet: row label', fg: '--foreground', bg: '--card' },
  { name: 'more sheet: organisation and role line', fg: '--muted-foreground', bg: '--card' },
  { name: 'more sheet: language error line', fg: '--negative', bg: '--card' },
];

export const NON_TEXT: readonly Pair[] = [
  { name: 'input boundary on surface', fg: '--line-strong', bg: '--card' },
  { name: 'focus ring on surface', fg: '--ring', bg: '--card' },
  { name: 'focus ring on page', fg: '--ring', bg: '--background' },
  { name: 'focus ring on the rail', fg: '--sidebar-ring', bg: '--sidebar' },
  { name: 'tab bar: tab icon on the bar', fg: '--muted-foreground', bg: '--popover' },
  // The current tab's fill is its indicator (the button's neutral primary).
  { name: 'tab bar: current-tab fill on the bar', fg: '--primary', bg: '--popover' },
  { name: 'more sheet: current-row outline on the sheet', fg: '--line-strong', bg: '--card' },
  { name: 'tab bar: focus ring on the bar', fg: '--ring', bg: '--popover' },
];
