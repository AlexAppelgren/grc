import type { PillTone } from '@/components/ui/pill-tones';
import type { LoginEvent, Member, MemberStatus, TenantRole } from '@/features/tenant-admin/types';
import { byOrder, type PresentedPill } from '@/features/shared/presentation-types';
import type { MessageKey, Translate } from '@/shared/i18n';
import { humaniseKey } from '@/shared/utils/format';

// Pills for the tenant admin screens (design/screens/admin-*.html). Role
// labels come from the rows, never from code; tone comes from the slot
// (roles, scopes and permissions are neutral facts) or from the kind.

const ORDER = { kind: 5, roles: 10, scopes: 10, status: 50 } as const;

export type MemberFacts = Pick<Member, 'status' | 'roles' | 'platformStaff'>;
// The roles list returns active roles only, so a role row has no retired state.
export type RoleFacts = Pick<TenantRole, 'isSystem'>;
export type LoginEventFacts = Pick<LoginEvent, 'event' | 'success'>;

function rolePills(roles: readonly { key: string; label: string }[]): PresentedPill[] {
  return roles.map((role, i) => ({ key: `role:${role.key}`, label: role.label, tone: 'information' as const, order: ORDER.roles + i }));
}

// Member status is a kind: invited needs attention, deactivated is a fact,
// active shows nothing.
export const memberStatusTone: Record<MemberStatus, PillTone | null> = {
  invited: 'warning',
  active: null,
  deactivated: 'information',
};

export function presentMember(member: MemberFacts, t: Translate): PresentedPill[] {
  const pills = rolePills(member.roles);
  // The same account holds a platform role (D-122): a fact worth seeing, as the
  // console is one switch away for them; `notice`, like "Reads our register".
  if (member.platformStaff) {
    pills.push({ key: 'kind:platform-staff', label: t('admin.members.platformStaff'), tone: 'notice', order: ORDER.kind });
  }
  const tone = memberStatusTone[member.status];
  if (tone !== null && tone !== undefined) {
    const label = member.status === 'invited' ? t('admin.members.awaitingEnrolment') : t('admin.members.deactivated');
    pills.push({ key: `status:${member.status}`, label, tone, order: ORDER.status });
  }
  return pills.sort(byOrder);
}

export function presentRole(role: RoleFacts, t: Translate): PresentedPill[] {
  return role.isSystem ? [{ key: 'role:system', label: t('admin.roles.systemRole'), tone: 'information', order: ORDER.kind }] : [];
}

export function presentPermissions(permissions: readonly string[]): PresentedPill[] {
  return permissions.map((permission, i) => ({ key: `permission:${permission}`, label: humaniseKey(permission), tone: 'information' as const, order: ORDER.roles + i }));
}

// The security log (ID-11), as the API writes it: an event key and whether it
// succeeded. A refused sign-in is `sign_in` with success false, so the look
// of a row comes from both. Success is positive, a refusal negative, a
// credential over its rate a warning, anything else a neutral fact. A key
// this list does not know still shows, humanised, so a new event is never
// hidden.
interface EventLook {
  label: MessageKey;
  tone: PillTone;
}

const loginEventLook: Record<string, EventLook> = {
  sign_in: { label: 'admin.securityLog.event.sign_in', tone: 'positive' },
  sign_in_failed: { label: 'admin.securityLog.event.sign_in_failed', tone: 'negative' },
  step_up: { label: 'admin.securityLog.event.step_up', tone: 'information' },
  step_up_failed: { label: 'admin.securityLog.event.step_up_failed', tone: 'negative' },
  session_revoked: { label: 'admin.securityLog.event.session_revoked', tone: 'information' },
  principal_registered: { label: 'admin.securityLog.event.principal_registered', tone: 'information' },
  principal_revoked: { label: 'admin.securityLog.event.principal_revoked', tone: 'information' },
  credential_rate_limited: { label: 'admin.securityLog.event.credential_rate_limited', tone: 'warning' },
  feed_used: { label: 'admin.securityLog.event.feed_used', tone: 'information' },
};

// How the caller proved who it was. `entra` is a person's sign-in or an Entra
// workload identity, `google` a Google workload identity, `workload` a call
// by a registered machine identity. The API files a read of a private
// calendar feed address under `api_key`; the edition has no API keys, so the
// label says what was used.
const loginMethodLabel: Record<string, MessageKey> = {
  entra: 'admin.securityLog.method.entra',
  google: 'admin.securityLog.method.google',
  workload: 'admin.securityLog.method.workload',
  api_key: 'admin.securityLog.method.feed_address',
};

// Why a sign-in was refused or a session ended. Anything else is shown as the
// API wrote it.
const loginReasonLabel: Record<string, MessageKey> = {
  no_access: 'admin.securityLog.reason.no_access',
  step_up_failed: 'admin.securityLog.reason.step_up_failed',
  revoked: 'admin.securityLog.reason.revoked',
  revoked_by_admin: 'admin.securityLog.reason.revoked_by_admin',
  member_deactivated: 'admin.securityLog.reason.member_deactivated',
};

export function presentLoginEvent(event: LoginEventFacts, t: Translate): PresentedPill[] {
  const look = (event.success ? undefined : loginEventLook[`${event.event}_failed`]) ?? loginEventLook[event.event];
  const tone = look?.tone ?? (event.success ? 'information' : 'negative');
  const label = look === undefined ? humaniseKey(event.event) : t(look.label);
  return [{ key: `event:${event.event}`, label, tone, order: ORDER.kind }];
}

export function loginMethodText(method: string, t: Translate): string {
  const key = loginMethodLabel[method];
  return key === undefined ? humaniseKey(method) : t(key);
}

export function loginReasonText(reason: string, t: Translate): string {
  const key = loginReasonLabel[reason];
  return key === undefined ? reason : t(key);
}
