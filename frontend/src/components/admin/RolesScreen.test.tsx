import { fireEvent, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it } from 'vitest';

import { RolesScreen } from '@/components/admin/RolesScreen';
import { installAdapter, resetApiForTests, type Sent } from '@/shared/testing/api-adapter';
import { renderWith } from '@/shared/testing/render';
import { setStepUpHandler } from '@/shared/utils/api-client';

// Roles (ID-09): what a role allows is changed by someone who does not hold it, and
// the screen says so in words when the API refuses with own_roles.

const ROLES = '/api/v1/tenant/roles';
const reviewer = { key: 'tax-reviewer', kind: null, label: 'Tax reviewer', labels: { en: 'Tax reviewer' }, usageNote: '', permissions: ['cases.read'], isSystem: false, active: true };
const permissions = [
  { key: 'cases.read', group: 'Cases', description: 'Read cases.' },
  { key: 'cases.work', group: 'Cases', description: 'Work cases.' },
];

function server(write: (sent: Sent) => { status: number; data?: unknown }): Sent[] {
  return installAdapter((sent) => {
    if (sent.path === ROLES && sent.method === 'get') return { status: 200, data: [reviewer] };
    if (sent.path === '/api/v1/reference/permissions') return { status: 200, data: permissions };
    if (sent.method !== 'get') return write(sent);
    return { status: 404, data: { code: 'not_found', detail: 'Not for this test.' } };
  });
}

async function editReviewer(): Promise<void> {
  renderWith(<RolesScreen />);
  fireEvent.click(await screen.findByRole('button', { name: 'Edit' }));
  fireEvent.click(await screen.findByLabelText(/^cases work/));
  fireEvent.click(screen.getByRole('button', { name: 'Save role' }));
}

beforeEach(() => {
  resetApiForTests();
  setStepUpHandler(() => Promise.resolve(true));
});

describe('changing what a role allows', () => {
  it('sends the permissions picked, with the role\'s key', async () => {
    const sent = server((s) => ({ status: 200, data: { ...reviewer, ...(s.body as object) } }));
    await editReviewer();
    await waitFor(() => expect(sent.filter((s) => s.method === 'patch')).toHaveLength(1));
    expect(sent.find((s) => s.method === 'patch')).toMatchObject({ path: `${ROLES}/tax-reviewer`, body: { permissions: ['cases.read', 'cases.work'] } });
  });

  it('explains that a person does not change a role they hold themselves', async () => {
    server(() => ({ status: 422, data: { code: 'own_roles', detail: 'Another administrator changes the permissions of a role you hold.' } }));
    await editReviewer();
    expect(await screen.findByRole('alert')).toHaveTextContent('You hold this role, so you cannot change what it allows. Ask another administrator to change it.');
  });
});
