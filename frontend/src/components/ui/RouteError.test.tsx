import { fireEvent, render, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { LocaleProvider } from '@/shared/i18n/LocaleProvider';

import { RouteError } from './RouteError';

afterEach(() => {
  vi.restoreAllMocks();
});

describe('the screen a route shows when it fails to render', () => {
  it('says what happened in the person’s language, offers to try again and a way out, and shows no error text', () => {
    const log = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    const reset = vi.fn();
    const error = Object.assign(new TypeError('Cannot read the title of "Capital plan 2027, draft"'), { digest: '3891027745' });
    render(
      <LocaleProvider locale="sv">
        <RouteError error={error} reset={reset} />
      </LocaleProvider>,
    );
    const alert = screen.getByRole('alert');
    expect(alert).toHaveTextContent('Sidan kunde inte visas');
    expect(alert).toHaveTextContent('Referens 3891027745');
    expect(alert).not.toHaveTextContent('Capital plan');
    expect(screen.getByRole('link', { name: 'Tillbaka till Idag' })).toHaveAttribute('href', '/');
    fireEvent.click(screen.getByRole('button', { name: 'Försök igen' }));
    expect(reset).toHaveBeenCalledOnce();
    // The log line names the kind of error and the reference, never its message.
    expect(log).toHaveBeenCalledExactlyOnceWith('[cw] A screen failed to render', { name: 'TypeError', digest: '3891027745' });
  });

  it('reads in the default language with no provider above it, and leaves the reference out when there is none', () => {
    vi.spyOn(console, 'error').mockImplementation(() => undefined);
    render(<RouteError error={new Error('boom')} reset={() => undefined} />);
    expect(screen.getByRole('heading', { level: 1, name: 'This page could not be shown' })).toBeInTheDocument();
    expect(screen.getByText('Something failed while the page was being put together. Try again. If it keeps happening, send feedback and say what you were doing.')).toBeInTheDocument();
    expect(screen.queryByText(/^Reference/)).toBeNull();
  });
});
