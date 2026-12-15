import { render } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { PageHead } from '@/components/ui/PageHead';
import { NotFoundScreen } from '@/components/ui/States';
import { LocaleProvider } from '@/shared/i18n/LocaleProvider';
import { RestrictedScreen } from '@/shared/navigation/require-permission';

import { useDocumentTitle } from './document-title';

function Named({ title }: { title: string | undefined }) {
  useDocumentTitle(title);
  return null;
}

beforeEach(() => {
  document.title = 'Compliance Watch';
});

describe('the browser tab’s title', () => {
  it('names the screen, follows it when it changes, and goes back to the product name when the screen goes', () => {
    const screen = render(<Named title="Members" />);
    expect(document.title).toBe('Members · Compliance Watch');
    screen.rerender(<Named title="Roles" />);
    expect(document.title).toBe('Roles · Compliance Watch');
    screen.unmount();
    expect(document.title).toBe('Compliance Watch');
  });

  it('leaves the title alone for a screen that does not know its name yet', () => {
    render(<Named title={undefined} />);
    expect(document.title).toBe('Compliance Watch');
  });

  it('is set by every page head from its title', () => {
    render(<PageHead title="Säkerhetslogg" lede="Inloggningar" />);
    expect(document.title).toBe('Säkerhetslogg · Compliance Watch');
  });

  it('is set by the not-found and restricted screens, in the person’s language', () => {
    const missing = render(
      <LocaleProvider locale="sv">
        <NotFoundScreen />
      </LocaleProvider>,
    );
    expect(document.title).toBe('Hittades inte · Compliance Watch');
    missing.unmount();
    render(<RestrictedScreen requiredPermission="members.manage" />);
    expect(document.title).toBe('This page is not available to you · Compliance Watch');
  });
});
