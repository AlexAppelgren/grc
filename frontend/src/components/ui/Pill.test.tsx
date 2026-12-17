import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { Pill, pillToneNames } from './Pill';
import { pillTones } from './pill-tones';
import { PillRow } from './PillRow';

describe('Pill (playbook 6.7)', () => {
  it('lists exactly six tones', () => {
    expect([...pillToneNames]).toEqual(['information', 'notice', 'positive', 'warning', 'negative', 'brand']);
  });

  it.each(pillToneNames)('%s renders its pair of theme variables as background and text', (tone) => {
    render(<Pill tone={tone}>label</Pill>);
    const pill = screen.getByText('label');
    expect(pill).toHaveAttribute('data-pill', tone);
    expect(pill.style.background).toBe(`var(${pillTones[tone].background})`);
    expect(pill.style.color).toBe(`var(${pillTones[tone].text})`);
    expect(pill).not.toHaveAttribute('data-outlined');
  });

  it('names one fill and one text variable per tone, after the tone', () => {
    for (const tone of pillToneNames) expect(pillTones[tone]).toEqual({ background: `--pill-${tone}`, text: `--pill-${tone}-foreground` });
  });

  it('renders a tenant tag outlined: transparent with the text colour as its border', () => {
    render(
      <Pill tone="information" outlined>
        tag
      </Pill>,
    );
    const pill = screen.getByText('tag');
    expect(pill).toHaveAttribute('data-outlined', '');
    expect(pill.style.background).toBe('transparent');
    expect(pill.style.borderColor).toBe(`var(${pillTones.information.text})`);
  });

  it("has shadcn's Badge shape: 6px corners, a 1px border, 8px sides, meta at 500", () => {
    render(<Pill tone="brand">LVM</Pill>);
    const pill = screen.getByText('LVM');
    expect(pill.className).toContain('rounded-md');
    expect(pill.className).toContain('border');
    expect(pill.className).toContain('py-px');
    expect(pill.className).toContain('px-2');
    expect(pill.className).toContain('font-medium');
    expect(pill.className).toContain('text-meta');
  });

  it('wraps a label wider than its container instead of running past it', () => {
    render(<Pill tone="brand">Bekendtgørelse om afskæring af sanktionerede personer fra økonomiske ressourcer</Pill>);
    const pill = screen.getByText(/Bekendtgørelse/);
    expect(pill.className).toContain('max-w-full');
    expect(pill.className).toContain('wrap-anywhere');
    expect(pill.className).not.toMatch(/whitespace-nowrap|truncate|\bh-5\b/);
  });
});

describe('PillRow', () => {
  it('renders presented pills in order with their outline flag', () => {
    render(
      <PillRow
        pills={[
          { key: 'b', label: 'second', tone: 'notice', order: 2 },
          { key: 'a', label: 'first', tone: 'brand', order: 1, outlined: true },
        ]}
      >
        <span>meta</span>
      </PillRow>,
    );
    const pills = screen.getAllByText(/first|second/);
    expect(pills.map((p) => p.textContent)).toEqual(['second', 'first']);
    expect(screen.getByText('first')).toHaveAttribute('data-outlined', '');
    expect(screen.getByText('meta')).toBeInTheDocument();
  });
});
