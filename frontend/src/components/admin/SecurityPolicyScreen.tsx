'use client';

import { BackLink } from '@/components/admin/AdminGate';
import { SessionPolicyPanel } from '@/components/admin/SessionPolicyPanel';
import { TenantReachPanel } from '@/components/admin/TenantReachPanel';
import { PageHead } from '@/components/ui/PageHead';
import { QueryState } from '@/components/ui/States';
import { useSecurityPolicy } from '@/features/tenant-admin/security-policy/hooks';
import { useT } from '@/shared/i18n/LocaleProvider';

// Security (design/screens/admin-security.html, ID-08, ADM-01), for a holder of
// security.manage. People sign in with Entra ID, so there is no passkey policy and
// the page holds the session limits and the mount point for tenant reach; the
// IP allow-list arrives with its own card.
export function SecurityPolicyScreen() {
  const t = useT();
  const policy = useSecurityPolicy();
  return (
    <>
      <BackLink href="/admin" label={t('admin.back')} />
      <PageHead title={t('admin.security.title')} lede={t('admin.security.lede')} />
      <QueryState query={policy} errorTitle={t('admin.security.errorTitle')}>
        {(data) => (
          <SessionPolicyPanel policy={data} />
        )}
      </QueryState>
      {/* Tenant reach reads its own route, so it mounts beside the policy read, never after it. */}
      <TenantReachPanel />
    </>
  );
}
