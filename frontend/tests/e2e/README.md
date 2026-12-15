# Browser journeys (SEB edition)

`npm run test:e2e` boots one real stack: the .NET API and worker on a database it recreates,
migrates and seeds, a stand-in for Entra ID in Docker, and a production Next build
(`playwright.config.ts`, `support/start-backend-seb.sh`). It needs the .NET SDK, PostgreSQL with
pgvector and a running Docker daemon. CLAUDE.md section 11 holds the rules.

## Run one file on your own stack

Each worktree takes its own ports and database, so runs never share state:

```bash
export E2E_FRONTEND_PORT=3400 E2E_BACKEND_PORT=8400 E2E_DATABASE_NAME=cw_e2e_mine
npx playwright test tests/e2e/watch.journey.spec.ts --trace off
npm run test:e2e -- --grep @seb --trace off     # every ported journey
npm run test:e2e -- --grep @smoke --trace off   # the golden paths
```

The backend also takes the next two ports (identity provider, worker). `E2E_PREBUILT=1` skips
the Next build. Playwright recreates the database when it boots the stack, and reuses a stack
left running: stop it after a seed change, and before a second run of a journey that spends
seeded state and never retries (WAT-S4, WAT-S6, WAT-S7).

## Sign in, sign out, step up

Everything comes from `support/sign-in.ts`; `support/entra.ts` is only the provider's page.

```ts
import { expect, test } from './support/api-guard';
import { allowStepUp, LOGINS, signInAs, signOut, stepUp, stepUpIfAsked } from './support/sign-in';

await signInAs(page, LOGINS.complianceOfficer);            // or signInAs(page, person, '/watch')
allowStepUp(apiGuard, /\/api\/v1\/calendar-feeds$/);       // the first answer is 403 step_up_required
await page.getByRole('button', { name: 'New feed' }).click();
await stepUp(page, LOGINS.complianceOfficer);              // the window to Entra ID, same person
await stepUpIfAsked(page, LOGINS.editor, doneLocator);     // when an earlier step-up may still be fresh
await signOut(page);
```

A second person gets a browser context of their own (`signInElsewhere`, `support/obligation-page.ts`).
Dates come from `support/dates.ts`, never a literal. `followStandard` (`support/tenant-scope.ts`)
follows a standard through the scope screens.

## Add a person

Add one entry to `backend-dotnet/src/ComplianceWatch.Api/Seed/e2e-logins.json`, the one
roster the seed and the journeys both read: a camelCase key, fixed `id` and `oid`, `email`,
`name`, `title`, `locale`, `roles` (system role keys) and `platformRoles`. The key is at once
`LOGINS.<key>` and `seed.Person("<key>")`. A person signs in only with a system role: the
journeys send it as the Entra app role `ComplianceWatch.<role key>`. `"seeded": false` keeps a
person out of the database (the stranger Entra ID knows and the organisation does not).

## Where seed data goes

Each area adds a partial file `Seed/E2ESeed.<Area>.cs` with one method, and one call to it in
`E2ESeed.Run` (`Seed/E2ESeed.cs`). `E2ESeed.Watch.cs` is the pattern: fixed ids from
`SeedSql.Id(kind, key)`, inserts that change nothing when the row is there, `seed.Seeded(...)`
for a record that wants its audit row, dates only as `seed.Day(n)`, `seed.At(n)` and
`seed.ThisWeek()`, library rows inside the door their table admits. The old data is in
`backend/apps/shared/e2e_seed.py`: read it, do not run it. The search index is built by the
start script after the seed, so new library rows and changes are searchable.

## Porting a journey file

1. Find each test's scenario in `backend/apps/<app>/app.md`. If its requirement is not in the
   edition, delete the test and move its title into the untagged block
   `test.describe('<app>: not in the SEB edition')` as an empty `test.fixme('<ID>: <title>', () => {})`.
   The other edition's coverage gate still looks for every scenario ID in a title; the SEB
   gate refuses such an ID under `@seb`.
2. Otherwise make it pass here, following the "SEB edition reads:" line where there is one.
   Steps about another bank, a passkey, a code, an invitation or a token go.
3. `test.fixme` only when the feature is not built on the .NET stack, or a backend defect
   blocks it; the title keeps the scenario ID and a comment names the cause.
4. Tag every `test.describe` of the file `@seb`, then run both coverage gates
   (`backend-dotnet/scripts/requirements_coverage_seb.py`, `backend/scripts/requirements_coverage.py`).

Files not yet ported only compile: `notInThisEdition('<login>')` marks a login that is gone, and
`agent-*.ts`, `cases-*.ts`, `own-records.ts` and `screen-*.ts` still speak of passkeys or `start-backend.sh`.

## Old logins and new people

| Old login | Now |
|---|---|
| `admin`, `complianceOfficer`, `owner`, `approver`, `contributor`, `reader`, `auditor` | the same keys, one person per system role |
| `editor`, `editor2`, `platform` | the library team: `library_editor` twice, `platform_admin` |
| `agentKeys` | `platform` (agent identities are registered by the platform admin) |
| `readerSv`, `svMember`, `language`, `departmentHead`, `participant`, `leaver`, `teamMember`, `awayApprover`, `ownerApprover`, `securityAdmin`, `deactivated` | the same keys |
| `anna`, `joiner`, `devices`, `reissue`, `tokens`, `dual`, `secondBank*`, `libraryOnly` | gone: no enrolment, invitations, passkeys, tokens or second bank, and a custom role alone cannot sign in |
