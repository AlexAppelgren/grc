import type { CSSProperties, ReactNode } from 'react';

import { pillTones, type PillTone } from './pill-tones';

export type { PillTone } from './pill-tones';
export { pillToneNames } from './pill-tones';

export interface PillProps {
  /** One of the six tones. Chosen by slot or kind in a presentation function, never by a person. */
  tone: PillTone;
  /** Tenant tags render outlined, so `brand` keeps meaning "from the shared library". */
  outlined?: boolean;
  children: ReactNode;
}

// The one pill component (playbook 6.7), drawn as shadcn/ui's Badge: 6px
// corners, 8px sides, the `meta` role at 500 and a 1px border, transparent on a
// filled pill and the tone's text colour on an outlined one, so both keep one
// box. The colours are the tone's pair of theme.css variables. No className, no
// colour prop.
//
// A label wider than its container wraps inside the pill rather than running
// past the card (an instrument's short name may be 120 characters): the pill
// is never wider than its container and grows a line at a time. It does not
// shrink beside other content, so a short pill keeps its one line.
export function Pill({ tone, outlined = false, children }: PillProps) {
  const { background, text } = pillTones[tone];
  const style: CSSProperties = outlined
    ? { color: `var(${text})`, background: 'transparent', borderColor: `var(${text})` }
    : { color: `var(${text})`, background: `var(${background})`, borderColor: 'transparent' };
  return (
    <span
      data-pill={tone}
      data-outlined={outlined ? '' : undefined}
      className="inline-flex max-w-full shrink-0 items-center rounded-md border px-2 py-px text-meta font-medium wrap-anywhere"
      style={style}
    >
      {children}
    </span>
  );
}
