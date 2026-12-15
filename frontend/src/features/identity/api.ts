import type { Me, MeUpdate, UserSession } from '@/features/identity/types';
import { api, segment } from '@/shared/utils/api-client';

// Thin typed wrappers returning `.data` (playbook 6.1). Signing in, out and
// stepping up are page navigations and a popup through Entra ID
// (shared/navigation/sign-in.ts, components/auth/StepUpProvider.tsx), not calls.

const ME = '/api/v1/me';
// A person's own browser sessions are the API's session routes (EntraAuth.MapAuthEndpoints).
const SESSIONS = '/api/v1/auth/sessions';

export async function getMe(): Promise<Me> {
  return (await api.get<Me>(ME)).data;
}

export async function updateMe(body: MeUpdate): Promise<Me> {
  return (await api.patch<Me>(ME, body)).data;
}

export async function listSessions(): Promise<UserSession[]> {
  return (await api.get<UserSession[]>(SESSIONS)).data;
}

export async function revokeSession(id: string): Promise<void> {
  await api.delete(`${SESSIONS}/${segment(id)}`);
}
