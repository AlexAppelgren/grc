import { render, screen, within } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';

import { LocaleProvider } from '@/shared/i18n/LocaleProvider';

// The contact addresses are settings of the build, read when the brand module
// loads, so each test loads the frame afresh under its own settings.
async function renderFrame() {
  vi.resetModules();
  const { AuthFrame } = await import('./AuthFrame');
  render(
    <LocaleProvider locale="en">
      <AuthFrame>
        <p>panel</p>
      </AuthFrame>
    </LocaleProvider>,
  );
  return screen.getByRole('contentinfo', { name: 'About this service' });
}

afterEach(() => {
  vi.unstubAllEnvs();
});

describe('AuthFrame', () => {
  it('says what the service is and whom it is for under the panel, and names no vendor', async () => {
    const about = await renderFrame();
    expect(within(screen.getByRole('main')).getByText('panel')).toBeInTheDocument();
    expect(within(about).getByText(/keeps SEB's regulatory obligations in one inventory/)).toBeInTheDocument();
    expect(screen.getByRole('img', { name: 'Compliance Watch' })).toBeInTheDocument();
    expect(document.body).not.toHaveTextContent(/bleqq/i);
    // No address is set, so no contact row and no link shows.
    expect(within(about).queryByRole('link')).toBeNull();
    expect(within(about).queryByText('Privacy')).toBeNull();
    expect(within(about).queryByText('Security')).toBeNull();
  });

  it('shows the privacy and security addresses the build was given, each as a mail link', async () => {
    vi.stubEnv('NEXT_PUBLIC_PRIVACY_CONTACT', 'privacy@organisation.example');
    vi.stubEnv('NEXT_PUBLIC_SECURITY_CONTACT', ' security@organisation.example ');
    const about = await renderFrame();
    expect(within(about).getByRole('link', { name: 'privacy@organisation.example' })).toHaveAttribute('href', 'mailto:privacy@organisation.example');
    expect(within(about).getByRole('link', { name: 'security@organisation.example' })).toHaveAttribute('href', 'mailto:security@organisation.example');
  });

  it('shows a row only for the address that is set', async () => {
    vi.stubEnv('NEXT_PUBLIC_PRIVACY_CONTACT', '');
    vi.stubEnv('NEXT_PUBLIC_SECURITY_CONTACT', 'security@organisation.example');
    const about = await renderFrame();
    expect(within(about).getAllByRole('link')).toHaveLength(1);
    expect(within(about).queryByText('Privacy')).toBeNull();
    expect(within(about).getByText('Security')).toBeInTheDocument();
  });
});
