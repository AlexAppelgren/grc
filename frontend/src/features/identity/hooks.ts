'use client';

import { useMutation, useMutationState, useQuery, useQueryClient, type QueryClient, type UseMutationResult, type UseQueryResult } from '@tanstack/react-query';

import * as identity from '@/features/identity/api';
import type { Me, UserSession } from '@/features/identity/types';
import { defaultLocale, isLocale, type Locale } from '@/shared/i18n';
import { isSigningInAgain } from '@/shared/navigation/sign-in';
import { signOut } from '@/shared/utils/api-client';
import { defaultFormatContext, type FormatContext } from '@/shared/utils/format';
import { problemStatus } from '@/shared/utils/problem';

// Query keys, invalidation and the session (playbook 6.1). Screens call these
// and render; nothing here knows a role name.

export const identityKeys = {
  me: ['me'] as const,
  sessions: ['me', 'sessions'] as const,
};

/** The sign-out mutation's key: the session gate takes the screens down while it is pending. */
export const signOutKey = ['sign-out'] as const;

export type SessionStatus = 'loading' | 'anonymous' | 'signed-in' | 'error';

export interface SessionState {
  status: SessionStatus;
  me: Me | null;
  error: unknown;
  refetch: () => void;
}

// The session is the API's HttpOnly cookie (SEB edition, backend-dotnet/PORTING.md), so the first screen
// asks GET /me and nothing else. A 401 is "anonymous", not an error: the api
// client has already sent the person to sign in. A server that did not answer
// is an error the gate offers to retry, never a sign-out. While the person is
// asked to sign in again on the page they are on (a write found the session
// ended), the screens keep the person they hold until that is answered.
async function fetchSession({ client }: { client: QueryClient }): Promise<Me | null> {
  try {
    return await identity.getMe();
  } catch (error) {
    if (problemStatus(error) !== 401) throw error;
    return isSigningInAgain() ? (client.getQueryData<Me | null>(identityKeys.me) ?? null) : null;
  }
}

export function sessionStatusOf(query: Pick<UseQueryResult<Me | null>, 'isPending' | 'isError' | 'data'>): SessionStatus {
  if (query.isPending) return 'loading';
  if (query.isError) return 'error';
  return query.data === null || query.data === undefined ? 'anonymous' : 'signed-in';
}

export function useSession(): SessionState {
  const query = useQuery({ queryKey: identityKeys.me, queryFn: fetchSession, staleTime: 60_000, retry: false });
  return { status: sessionStatusOf(query), me: query.data ?? null, error: query.error, refetch: () => void query.refetch() };
}

export function userLocaleOf(me: Me | null): Locale {
  const locale = me?.user.locale;
  return isLocale(locale) ? locale : defaultLocale;
}

export function useFormatContext(): FormatContext {
  const { me } = useSession();
  return { locale: userLocaleOf(me), timeZone: me?.organisation?.timezone ?? defaultFormatContext.timeZone };
}

// The person's own interface language (I18N-02), saved on them by PATCH /me.
// Every label the API sends is read in that language, so every cached answer
// is now in the old one: all are refetched, the session with them, and the
// session gate re-renders in the new catalog. It settles once they are back,
// so the switch never lands half in one language and half in the other.
export function useSetLanguage(): UseMutationResult<void, unknown, Locale> {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (locale: Locale) => {
      await identity.updateMe({ locale });
    },
    onSuccess: () => queryClient.invalidateQueries(),
  });
}

/** Whether the session holds a step-up that is still fresh at `now`. */
export function stepUpFresh(me: Pick<Me, 'stepUpValidUntil'> | null | undefined, now: number): boolean {
  const until = me?.stepUpValidUntil;
  return typeof until === 'string' && Date.parse(until) > now;
}

/**
 * After the step-up popup: reads GET /me again, whose `stepUpValidUntil` has
 * moved, and answers whether the session now holds a fresh step-up.
 */
export function useCheckStepUp(): () => Promise<boolean> {
  const queryClient = useQueryClient();
  return async () => {
    // Fetched even with no screen holding the session, and every screen holding it sees the new answer.
    // Never the cached answer: the page read it before the step-up, often within the client's stale time.
    const me = await queryClient.fetchQuery({ queryKey: identityKeys.me, queryFn: fetchSession, staleTime: 0 });
    return stepUpFresh(me, Date.now());
  };
}

/** Who holds the session after the person was asked to sign in again: the same person, another, or nobody. */
export type SignedInAgain = 'same' | 'other' | 'none';

/**
 * After the sign-in popup of a session that ended under an open page: reads
 * GET /me and compares the person with the one this page was showing. For the
 * same person the fresh answer takes the old one's place and every screen
 * reads again, since roles are set anew at each sign-in. Another person must
 * not go on in a page that shows the first one's work: the caller reloads.
 */
export function useCheckSignedInAgain(): () => Promise<SignedInAgain> {
  const queryClient = useQueryClient();
  return async () => {
    const before = queryClient.getQueryData<Me | null>(identityKeys.me);
    let now: Me;
    try {
      now = await identity.getMe();
    } catch {
      // No answer, or a 401: nothing says anyone signed in, so the person is asked again.
      return 'none';
    }
    if (now.user.id !== before?.user.id) return 'other';
    queryClient.setQueryData(identityKeys.me, now);
    void queryClient.invalidateQueries();
    return 'same';
  };
}

// `then` sits in the mutation's own options, not in a per-call mutate()
// callback: the gate unmounts the menu that started the sign-out, and the
// query client drops per-call callbacks of an unmounted component. It runs
// once the server ended the session, or says it knows none (401). Any other
// failure leaves the session alive on the server, so the person stays where
// they are and the gate tells them (useFailedSignOut): leaving would look like
// a sign-out that did not happen.
//
// Leaving drops every query and keeps the sign-out itself: the gate reads it
// (useSigningOut) to stay down until the page has left. Dropping it too let
// the gate come back, ask who is signed in, and be told nobody: a 401 that
// sent the person to sign in again with the page they had just left.
export function useSignOut(then: () => void): UseMutationResult<void, unknown, void> {
  const queryClient = useQueryClient();
  const leave = () => {
    queryClient.getQueryCache().clear();
    then();
  };
  return useMutation({
    mutationKey: signOutKey,
    mutationFn: () => signOut(),
    onSuccess: leave,
    onError: (error) => {
      if (problemStatus(error) === 401) leave();
    },
  });
}

/** True while the last sign-out is pending and once it has gone through: the page is leaving. */
export function useSigningOut(): boolean {
  const last = useMutationState({ filters: { mutationKey: signOutKey }, select: (mutation) => mutation.state.status }).at(-1);
  return last === 'pending' || last === 'success';
}

/** The id of the last sign-out when it failed, else null: the session is still alive. */
export function useFailedSignOut(): number | null {
  const last = useMutationState({ filters: { mutationKey: signOutKey }, select: (mutation) => ({ id: mutation.mutationId, status: mutation.state.status }) }).at(-1);
  return last?.status === 'error' ? last.id : null;
}

export function useSessions(enabled = true): UseQueryResult<UserSession[]> {
  return useQuery({ queryKey: identityKeys.sessions, queryFn: identity.listSessions, enabled });
}

export function useRevokeSession(): UseMutationResult<void, unknown, string> {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => identity.revokeSession(id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: identityKeys.sessions }),
  });
}
