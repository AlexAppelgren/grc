'use client';

import Link from 'next/link';
import { useState } from 'react';

import { BackLink } from '@/components/admin/AdminGate';
import { EmptyState } from '@/components/ui/EmptyState';
import { PageHead } from '@/components/ui/PageHead';
import { Pager } from '@/components/ui/Pager';
import { Meta, Rows } from '@/components/ui/Panel';
import { PillRow } from '@/components/ui/PillRow';
import { ErrorState, LoadingState } from '@/components/ui/States';
import { useFormatContext } from '@/features/identity/hooks';
import { MEMBERS_PAGE, useMembers } from '@/features/tenant-admin/hooks';
import { presentMember } from '@/features/tenant-admin/members-presentation';
import type { Member } from '@/features/tenant-admin/types';
import { useT } from '@/shared/i18n/LocaleProvider';
import { formatDateTime } from '@/shared/utils/format';

// Members (design/screens/admin-members.html; ID-01, ADM-01; SEB edition).
// A person becomes a member the first time they sign in with Entra ID, with
// the roles their Entra ID app roles give them, so there is nothing to invite
// here. Role pills are labelled from the organisation's role rows.

function MemberRow({ member }: { member: Member }) {
  const t = useT();
  const ctx = useFormatContext();
  return (
    <Link
      href={`/admin/members/${member.userId}`}
      className="block rounded-card border border-line bg-surface px-4 py-3 no-underline hover:hover-fill"
      data-member-id={member.userId}
    >
      <h3 className="mb-1 font-semibold">{member.name}</h3>
      <div className="mb-1.5">
        <PillRow pills={presentMember(member, t)} />
      </div>
      <Meta>
        <span>{member.email}</span>
        {member.title.length > 0 ? <span>{member.title}</span> : null}
        <span>
          {member.lastSeenAt === null ? t('admin.members.neverSignedIn') : t('admin.members.lastSeen', { date: formatDateTime(member.lastSeenAt, ctx) })}
        </span>
        <span>{t('admin.members.sessions', { count: member.activeSessions })}</span>
      </Meta>
    </Link>
  );
}

export function MembersScreen() {
  const t = useT();
  const [offset, setOffset] = useState(0);
  const members = useMembers(offset);

  return (
    <>
      <BackLink href="/admin" label={t('admin.back')} />
      <PageHead title={t('admin.members.title')} lede={t('admin.members.lede')} />
      {members.isPending ? (
        <LoadingState rows={3} />
      ) : members.isError ? (
        <ErrorState title={t('admin.members.errorTitle')} onRetry={() => void members.refetch()} />
      ) : members.data.total === 0 ? (
        <EmptyState title={t('admin.members.emptyTitle')} body={t('admin.members.emptyBody')} />
      ) : (
        <>
          <Rows data-members-list="">
            {members.data.items.map((member) => (
              <MemberRow key={member.userId} member={member} />
            ))}
          </Rows>
          {members.data.total > MEMBERS_PAGE ? (
            <Pager offset={offset} limit={MEMBERS_PAGE} shown={members.data.items.length} total={members.data.total} onOffset={setOffset} />
          ) : null}
        </>
      )}
    </>
  );
}
