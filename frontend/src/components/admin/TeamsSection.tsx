'use client';

import { useState } from 'react';

import { Button, ButtonBar } from '@/components/ui/Button';
import { Field, Select, TextInput } from '@/components/ui/Field';
import { Meta, Panel, Row, Rows } from '@/components/ui/Panel';
import { QueryState } from '@/components/ui/States';
import { FormDialog } from '@/components/ui/Dialogs';
import { orgFormCodes } from '@/features/tenant-admin/organisation/fields';
import { useCanEditOrganisation, useOrgUnits } from '@/features/tenant-admin/organisation/hooks';
import { fieldErrorsOf, teamDepartments } from '@/features/tenant-admin/organisation/organisation-presentation';
import { teamLabels, type Team } from '@/features/tenant-admin/teams/api';
import { useCreateTeam, useUpdateTeam } from '@/features/tenant-admin/teams/hooks';
import { useVocabularyValues } from '@/features/vocabularies/hooks';
import { useT } from '@/shared/i18n/LocaleProvider';
import { useTeams } from '@/features/shared/reference';

// Teams (design/screens/admin-organisation.html, TEN-02, TEN-03, TEN-S8): each
// team with its department and how many active members it has. A team is a row
// of the bank's own `team` list, so Add and Edit write that list under
// vocab.manage, which the server checks again: the names, and the department
// the team sits in, picked from the bank's departments. Retiring and merging
// one is the list's own screen. Who is in a team is set on the member, under
// members.manage.

export function TeamsSection() {
  const t = useT();
  const teams = useTeams();
  const units = useOrgUnits();
  const canEdit = useCanEditOrganisation();
  const [editing, setEditing] = useState<Team | 'new' | null>(null);
  const departmentOf = (id: string | null) => (units.data ?? []).find((unit) => unit.id === id)?.name;

  return (
    <Panel title={t('admin.org.teams.title')} data-org-section="teams">
      <p className="mb-3 text-muted">{t('admin.org.teams.lede')}</p>
      <QueryState query={teams} errorTitle={t('admin.org.teams.errorTitle')}>
        {(data) => (
          <Rows>
            {data.map((team) => {
              const department = departmentOf(team.orgUnitId);
              return (
                <Row key={team.key} className={team.active ? undefined : 'opacity-60'} data-team={team.key}>
                  <div className="flex flex-wrap items-start justify-between gap-2">
                    <div className="min-w-0">
                      <h3>{team.label}</h3>
                      <Meta>
                        {department !== undefined ? <span>{department}</span> : null}
                        <span>{t('admin.org.teams.memberCount', { count: team.memberCount })}</span>
                        {team.active ? null : <span>{t('admin.org.teams.retired')}</span>}
                      </Meta>
                    </div>
                    {canEdit ? (
                      <Button variant="ghost" size="small" onClick={() => setEditing(team)} aria-label={t('admin.org.editNamed', { name: team.label })}>
                        {t('admin.org.edit')}
                      </Button>
                    ) : null}
                  </div>
                </Row>
              );
            })}
          </Rows>
        )}
      </QueryState>
      {canEdit ? (
        <ButtonBar>
          <Button size="small" onClick={() => setEditing('new')}>
            {t('admin.org.teams.add')}
          </Button>
        </ButtonBar>
      ) : null}
      {editing !== null ? <TeamForm team={editing === 'new' ? null : editing} onClose={() => setEditing(null)} /> : null}
    </Panel>
  );
}

function TeamForm({ team, onClose }: { team: Team | null; onClose: () => void }) {
  const t = useT();
  const create = useCreateTeam();
  const update = useUpdateTeam();
  const write = team === null ? create : update;
  const units = useOrgUnits();
  // The list's own row carries every label and the version a rename sends as If-Match.
  const row = useVocabularyValues('team', true, team !== null).data?.find((value) => value.key === team?.key);
  // A field nobody has typed in shows the row's own label once it has loaded.
  const [nameEn, setNameEn] = useState<string | null>(null);
  const [nameSv, setNameSv] = useState<string | null>(null);
  const [department, setDepartment] = useState(team?.orgUnitId ?? '');
  const [blank, setBlank] = useState(false);
  const name = nameEn ?? row?.labels.en ?? team?.label ?? '';
  const sv = nameSv ?? row?.labels.sv ?? '';
  const errors = fieldErrorsOf(write.error, [], t);

  const submit = () => {
    if (name.trim() === '') {
      setBlank(true);
      return;
    }
    setBlank(false);
    const draft = { labels: teamLabels(name, sv), orgUnitId: department === '' ? null : department };
    if (team === null) create.mutate(draft, { onSuccess: onClose });
    else update.mutate({ key: team.key, draft, version: row?.version }, { onSuccess: onClose });
  };

  return (
    <FormDialog title={team === null ? t('admin.org.teams.addTitle') : t('admin.org.editNamed', { name: team.label })} submitLabel={t('common.save')} pending={write.isPending} error={errors.formLevel ? write.error : undefined} codes={orgFormCodes(t)} onSubmit={submit} onClose={onClose}>
      <Field required id="team-name" label={t('admin.org.teams.name')} error={blank ? t('admin.org.teams.nameRequired') : undefined}>
        <TextInput id="team-name" value={name} onChange={(e) => setNameEn(e.target.value)} aria-invalid={blank} />
      </Field>
      <Field id="team-name-sv" label={t('admin.org.teams.nameSv')} hint={t('admin.org.teams.nameSvHint')}>
        <TextInput id="team-name-sv" value={sv} onChange={(e) => setNameSv(e.target.value)} />
      </Field>
      <Field id="team-department" label={t('admin.org.teams.department')} hint={t('admin.org.teams.departmentHint')}>
        <Select id="team-department" value={department} onChange={(e) => setDepartment(e.target.value)} aria-busy={units.isPending}>
          <option value="">{t('admin.org.teams.noDepartment')}</option>
          {teamDepartments(units.data ?? [], team?.orgUnitId ?? null).map((unit) => (
            <option key={unit.id} value={unit.id}>
              {unit.name}
            </option>
          ))}
        </Select>
      </Field>
    </FormDialog>
  );
}
