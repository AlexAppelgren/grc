import { screen } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { useT } from '@/shared/i18n/LocaleProvider';
import { usePermissions } from '@/shared/navigation/require-permission';
import { api } from '@/shared/utils/api-client';

import { installAdapter, resetApiForTests } from './api-adapter';
import { session } from './fixtures';
import { renderWith } from './render';

// The test support itself: the adapter answers a signed-in session by
// default, and renderWith wraps a node the way the app does.

function Probe() {
  const t = useT();
  const permissions = usePermissions();
  return <p>{`${t('common.cancel')} ${permissions === null ? 'session' : permissions.join(',')}`}</p>;
}

describe('installAdapter', () => {
  beforeEach(() => resetApiForTests());

  it('answers GET /me with the given session before asking the script', async () => {
    const asked: string[] = [];
    installAdapter((s) => {
      asked.push(s.path);
      return { status: 404 };
    }, { me: session(['watch.read']) });
    expect((await api.get('/api/v1/me')).data).toEqual(session(['watch.read']));
    await expect(api.get('/api/v1/changes')).rejects.toThrow();
    expect(asked).toEqual(['/api/v1/changes']);
  });

  it('leaves GET /me to the script when the test scripts the session itself', async () => {
    installAdapter((s) => (s.path === '/api/v1/me' ? { status: 200, data: { user: null } } : { status: 404 }));
    expect((await api.get('/api/v1/me')).data).toEqual({ user: null });
  });
});

describe('renderWith', () => {
  it('renders in English with the session’s permissions unless the test names them', () => {
    renderWith(<Probe />);
    expect(screen.getByText('Cancel session')).toBeInTheDocument();
  });

  it('renders in the given locale and permissions', () => {
    renderWith(<Probe />, { locale: 'sv', permissions: ['cases.read'] });
    expect(screen.getByText('Avbryt cases.read')).toBeInTheDocument();
  });
});
