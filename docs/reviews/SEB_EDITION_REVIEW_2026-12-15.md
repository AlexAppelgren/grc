# Review of the SEB edition, 2026-12-15

This record lists every numbered finding of the review of the SEB edition (D-150 to D-157,
ADRs 0071 to 0077, `docs/seb/SPEC.md`) and says what became of each one. It is written
from the code at commit `06444da9` on the branch `claude/magical-goodall-g2kekl`, and each
status rests on a commit, a test or a file that the row names.

## What was reviewed, and how

The review covered the whole edition as it stood on 2026-12-15 before the fixes: the .NET
API and worker in `backend-dotnet/`, the screens in `frontend/`, the Terraform in
`infra/gcp/`, the workflows in `.github/workflows/`, the agents in `agents-adk/` with
their definitions in `backend/agents/`, and the edition's spec, ADRs and `app.md` files.

The work went in three steps.

1. Six reviewers read the code and changed nothing. Each one took one view (backend
   security, code quality, product, frontend, infrastructure with the pipeline and the
   agents, and the specs) and wrote numbered findings with file and line.
2. Fix branches then took the findings, each in a worktree of its own and each with tests
   for what it changed. Two came first, for the worker's reliability and for the specs and
   the coverage gate. Five followed: access and identity, frontend, product,
   infrastructure and CI, and the agents. A fix branch reported each finding as fixed,
   fixed in part, not a defect or left open, with the commit and the test.
3. Each branch was merged into the edition's branch, and the whole .NET suite ran on the
   merge. Four direct commits followed for what the merges left: `0c59c66e` (no caching
   of API answers, one member read by id), `12ad41ff` (the address check of a research
   request goes through the source gateway), `7c2f1731` (a character the database cannot
   store is the caller's mistake; three tests made independent of other classes' data) and
   `06444da9` (a developer command for the source gateway and the reason `bot_challenge`).

For this record, each row was checked against the code at HEAD, and the fix reports were
not taken on trust: a named xUnit or agent test was searched for in the tree, and a named
file and line was opened. The checks that ran for this record, at commit `06444da9`, are
these: `dotnet build` with 0 warnings and `dotnet test` with 410 passed, 0 failed and 0
skipped; `backend-dotnet/scripts/requirements_coverage_seb.py` and
`backend/scripts/requirements_coverage.py` with 0 problems; and the 23 unit tests of the
edition's scripts. The frontend's 2,350 unit tests and the agents' 121 tests ran earlier
in the same review. The two code commits after those runs changed the backend and two
descriptions in the frontend's generated types. The `@seb` journeys, the Terraform plan
tests, lint, typecheck and the production build were not run for this record; the fix
branches reported them green.

## How to read the tables

Each table has one row for each numbered finding of one reviewer, in the reviewer's
order, with the reviewer's severity where one was given. The status is one of five.

- `fixed` means that a commit changed the code or the document and the row names the
  proof.
- `fixed in part` means that a commit closed a part, and the row says which part is open.
- `not a defect` means that the code or a decision shows that the finding does not hold,
  and the row gives the reason.
- `open` means that nothing closed it, and the row says why and where it is tracked.
- `not verified` means that the evidence does not settle it, and the row says what was
  looked for.

"SPEC section 15" is the list "Not yet done or not yet proven" in `docs/seb/SPEC.md`,
and an O-number is a question in its section 13. A commit is given by its short hash.

## Totals

| Pass | Findings | `fixed` | `fixed in part` | `not a defect` | `open` | `not verified` |
|---|---|---|---|---|---|---|
| Backend security | 22 | 16 | 3 | 0 | 2 | 1 |
| Code quality | 36 | 26 | 5 | 0 | 4 | 1 |
| Product | 29 | 11 | 7 | 0 | 11 | 0 |
| Frontend | 30 | 18 | 4 | 1 | 6 | 1 |
| Infrastructure, pipeline and agents | 29 | 13 | 12 | 0 | 4 | 0 |
| Specs | 25 | 17 | 3 | 0 | 5 | 0 |
| All six | 171 | 101 | 34 | 1 | 32 | 3 |

The count for code quality includes the reviewer's one note without a number.

## What is still open, by risk

The list below orders what is open, open in part or not verified, the highest risk
first. Each item names its rows as pass and number.

1. **Nothing has run in a real environment.** No part has run in a GCP project, against
   SEB's Entra ID tenant, on Agent Runtime or against a real model, so the agents' path
   to the model and their identity token are unproven (infrastructure 23), and the
   opener policy of the step-up window is untried on a real tenant (frontend 23). The
   API still believes one forwarded hop from any peer until the peer address is measured
   on the first deploy (security 13, infrastructure 28, O-22).
2. **Two invariants of `CLAUDE.md` section 5 are not met, and one rule of section 12.**
   The retention purge is not built in .NET (quality 21, specs 3). Content can reach a
   log in two ways: the load balancer's request logs keep the query string
   (infrastructure 27), and the lines that the database library writes carry the
   database's error text (quality 15). The agent writes take an idempotency key and do
   not read it (specs 25), which section 12 asks for.
3. **No agent is released, and one guard lives only in the agent.** All three newest
   definitions are drafts, and no evaluation has run against the approved model (product
   1, infrastructure 9). The app does not refuse an agent's approval that cites a flagged
   page; only the agent's runner does (infrastructure 19). The start message of a run is
   not signed (infrastructure 11). The source check of 2026-12-15 also showed that the
   agents cannot read EUR-Lex and seven other registered sources today
   (`docs/runbooks/SEB_SOURCE_CHECK.md`, O-23).
4. **Access has four known limits.** A browser session keeps a person's stored roles until
   the next sign-in, the next step-up or the session's limit (security 5, product 16,
   O-05). The calendar feed is a long-lived secret in an address (security 7, specs 7,
   O-06). One session holds both kinds of role, and the owner has not confirmed that in
   words (specs 22). The content security policy allows inline scripts (frontend 6).
5. **Most behaviour has no proof on this stack.** 144 of the 154 applying `@e2e` scenarios
   have no journey on the SEB stack (product 2, frontend 3), 90 applying `@integration`
   scenarios have no .NET test that carries their ID (specs 19), the workflow holds no
   coverage floor for the .NET tests (quality 20), and search and Ask were never measured
   with the real model (product 5).
6. **Parts of the product are not built.** Every export but the case file answers 501
   (security 22, quality 8, product 3), the app's own audit trail has no stream to the
   SIEM and no export (product 6), there is no reporting (product 7), a problem
   report reaches nobody (product 19), a re-tag from the console files nothing (product
   29), a session that ends loses typed work (product 15, frontend 8), and Lithuania has
   no inventory (product 13).
7. **The infrastructure has no second region and no signed images.** The open parts are
   the second region (infrastructure 6, O-19), signing and Binary Authorization
   (infrastructure 12, O-20), VPC Service Controls (infrastructure 10, O-21), the agents'
   own key (infrastructure 14, O-18), service level objectives, a budget alert and
   runbooks (infrastructure 5), and dependencies that are not locked end to end
   (infrastructure 18).
8. **The smaller open findings are in SPEC section 15.** They are the rows with the
   status `open` or `fixed in part` that this list does not name, for example the lists
   that read one page, the refusals in English and the stale text beside the code.

The decisions that the open rows wait for are in `docs/TODO_FOR_alex.md`, section "SEB
edition".

## Where a note and the code disagreed

The code won in each case below, and the table rows follow the code.

- The product fix report lists the missing key in My work (quality 34) as not built.
  Commit `6018667b` fixed it, and `Modules/Home/MyWork.cs:285` reads with `TryGetValue`.
- The infrastructure fix report says that the app has no setting for the pool size.
  Commit `cd0cafe3` added `DB_POOL_MAX_SIZE`.
- The frontend fix report says that the deploy does not pass the app version to the web
  image. `frontend/Dockerfile:32,38` takes `APP_VERSION`, and the deploy workflow passes
  it.
- The agents' fix report and `agents-adk/README.md` say that Terraform sets
  `AGENT_RUNTIME_RESOURCES` nowhere. `infra/gcp/run.tf` sets it from the variable
  `agent_runtime_resources`.
- The specs notes give the calendar feed's routes as `/me/calendar-feeds`. That is the
  screen's address; the API's routes are under `/calendar-feeds`.
- The follow-up notes say that a NUL character in a text answers 500 and that three tests
  fail under load. Commit `7c2f1731` answers 400 `bad_request` and made the three tests
  independent. Its message says four tests and lists three. One failure of the roadmap
  test `WatchTests.HOM_S4_...` was not repeated, and its cause is not known.

## 1. Backend security (22 findings)

The reviewer read the .NET API in `backend-dotnet/src/ComplianceWatch.Api` and reported no
critical finding, two high, five medium and the rest low. The test classes named below are
in `backend-dotnet/tests/ComplianceWatch.Tests/`.

| No. | Finding | Severity | Status | Evidence |
|---|---|---|---|---|
| 1 | A holder of `agents.manage` could register a principal for any agent, a reviewing agent of the library team included | High | fixed | `0cfe392b`. The principal of an agent whose scope is not `tenant` also needs `agent_definitions.manage`. `AgentsTests.The_identity_of_a_library_team_agent_needs_the_library_teams_permission_and_revoking_needs_a_step_up` |
| 2 | An agent could not file under a run that the scheduler opened, because the run named no principal | High | fixed | `afa1f745`. `An_agent_files_under_the_run_the_schedule_opened_for_it_and_under_no_other_agents_run` |
| 3 | Four eyes did not stop a person from deciding a proposal that a principal they registered had filed | Medium | fixed | `838ffbd2`, for approve, reject and the batch decision. `ProposalsTests.A_person_never_decides_what_a_principal_they_registered_proposed` |
| 4 | A person's read-only bearer token could write through the routes that ask only for a person | Medium | fixed | `77b66da9`: every method but GET and HEAD answers 403 `read_only_credential`. `IdentityTests.ID_S51_a_persons_bearer_token_reads_only_and_never_steps_up` |
| 5 | A role removed in Entra ID stayed in the app until the next sign-in | Medium | fixed in part | `77b66da9`: a sign-in or a step-up that names no role deletes the roles Entra ID gave and ends every session, and a person's token counts a role only while its claim names it. `ID_S43_a_person_whose_roles_Entra_ID_took_away_loses_them_and_every_open_session`, `ID_S46_a_step_up_sets_the_roles_again_and_ends_everything_when_Entra_ID_holds_none`, `ID_S51_a_persons_token_counts_a_role_only_while_Entra_ID_still_names_it`. Open: a browser session keeps the stored roles until the next sign-in, the next step-up or the session's limit (`docs/seb/SPEC.md` section 13, O-05) |
| 6 | A removed member who still held a library team role could call the API with a bearer token | Medium to low | fixed | `77b66da9`: no active membership means no caller on every path. `ID_S45_a_removed_member_is_nobody_whatever_library_role_they_still_hold` |
| 7 | The calendar feed is a long-lived secret inside an address | Medium to low | open | The code keeps the token address (`Modules/Watch/WatchModule.cs`, `CalendarLogic.cs`). Whether to keep it, cap its life or offer a download is the owner's decision: SPEC section 13, O-06, and `docs/TODO_FOR_alex.md` |
| 8 | The first sign-in linked a person by e-mail address, and an empty address matched empty rows | Low to medium | fixed | `77b66da9`: a person is named by the Entra object id only, and a sign-in without an address is refused. `IdentityTests.A_sign_in_names_a_person_by_the_Entra_object_id_only_and_is_refused_without_an_address`. A person whose Entra ID account was made again with the same address cannot sign in, and no screen repairs it (SPEC section 15) |
| 9 | A member could give themselves any permission through a custom role | Low to medium | fixed | `225975f4`: 422 `own_roles`. `OrganisationTests.Nobody_changes_their_own_roles_or_the_permissions_of_a_role_they_hold` |
| 10 | Revoking an agent's principal needed no step-up | Low | fixed | `0cfe392b`, proven by the test of finding 1 |
| 11 | A scanner error was read as a virus and the file's bytes were deleted | Low | fixed | `4b782501`: only `FOUND` is infected, and an error is retried. `Only_OK_is_clean_and_only_FOUND_is_infected_with_the_signatures_name`, `CAS_S7_a_scan_that_fails_is_not_a_verdict_and_only_the_last_delivery_ends_the_file_as_error` |
| 12 | Audit rows carried a step-up id that was no longer fresh | Low | fixed | `907e22f4`. `PlatformTests.An_audit_row_names_a_step_up_only_when_a_gate_proved_it_fresh_for_that_request` |
| 13 | The API believed forwarded headers from any peer | Low | fixed in part | `c2ea6836` added the setting `FORWARDED_TRUSTED_NETWORKS`. `PlatformTests.Forwarded_headers_count_only_from_a_proxy_in_the_trusted_ranges_once_they_are_set`. Open: the setting is unset and Terraform does not set it, so one hop is still believed from any peer until the peer address is measured on the first deploy (SPEC section 13, O-22) |
| 14 | A bearer token whose issuer is not set up answered 500 | Low | fixed | `40237d0f`: 401 `unauthenticated`. `PlatformTests.A_bearer_token_whose_issuer_is_not_set_up_here_names_nobody` |
| 15 | An Entra ID bearer token for the sign-in client was accepted by the API | Low | fixed | `40237d0f`: the audience is `ENTRA_API_AUDIENCE` and, for the `api://<id>` form, the id inside it. `PlatformTests.An_Entra_ID_token_is_for_the_API_and_one_issued_to_the_sign_in_client_alone_is_refused` |
| 16 | Mail used STARTTLS only when the relay offered it | Low | fixed | `05ac83ca`: production refuses a relay without STARTTLS. `PlatformTests.Mail_goes_to_a_relay_without_STARTTLS_only_outside_production` |
| 17 | The rate limits are loose, and a caller without a session could force the limiter to forget its counts | Low | open | The second half is not a defect: the limiter that clears at 100,000 keys serves search and Ask only, keyed by the signed-in principal (`Modules/Search/Hybrid.cs:72`, `Ask.cs:101`), and the calendar feed has a counter of its own. No code changed. Open: the limits count in each API process, the agent access and feedback limits count before they insert, and the calendar feed's counter is per token prefix (SPEC section 15) |
| 18 | A request body was read before the caller was known, with no size limit of the app's own | Low | fixed | `01eb03b8`: `REQUEST_BODY_MAX_BYTES`, 2 MiB by default, 413 `payload_too_large`. `PlatformTests.A_JSON_body_over_the_limit_is_refused_before_anybody_is_asked_who_they_are`, `A_body_sent_without_a_length_is_cut_off_at_the_limit_by_the_server` |
| 19 | The seed door into the library stayed open for the rest of the transaction | Low | fixed | `304d7fb3`. `PlatformTests.The_seed_door_shuts_again_after_an_agent_definition_is_saved` |
| 20 | Two answers to the same feedback with the same version could both be stored | Low | fixed | `304d7fb3`. `FeedbackTests.Of_two_answers_sent_with_the_same_version_only_one_is_stored` |
| 21 | A principal with `proposals:write` and no run could file without a run budget; the reviewer called it not reachable today | Low | not verified | I read `ProposalLogic.RequireOpenRun` (`Modules/Proposals/ProposalLogic.cs:85-97`): a machine proposer that is bound to an agent must name its own open run, and the run's proposal limit is held. I found no test of a principal that is bound to no agent, and no commit names the finding |
| 22 | Every export answered 501 because no exporter was registered | Info | fixed in part | `127ba275` built the case file export. `CAS_S11_the_case_file_exports_as_the_same_text_and_its_download_is_permission_checked`. Open: the kinds `cases`, `committee_pack`, `inventory`, `changes`, `audit_log`, `configuration` and `tenant_export` answer 501 `not_built` (`Modules/Reports/Reports.cs:98`; SPEC section 15) |

## 2. Code quality (35 findings and one note)

The reviewer read the same API for reliability and upkeep and reported one critical
finding, seven high, twelve medium and the rest low.

| No. | Finding | Severity | Status | Evidence |
|---|---|---|---|---|
| 1 | Evidence upload could not work in production: the API refused it without a scanner, and only the worker has one | Critical | fixed | `4b782501`: the API stores the file as `pending` and the worker scans it. `CAS_S7_a_file_is_attached_on_an_API_that_has_no_scanner_and_waits_for_the_worker`, `In_production_each_process_refuses_to_boot_without_what_only_it_needs` |
| 2 | The outbox retried at once, gave up after ten tries in seconds and logged no error | High | fixed | `d5adbbfc`. `A_failed_event_waits_twice_as_long_after_each_failure_and_is_given_up_with_an_error_line_at_the_cap` |
| 3 | One passing error, a timeout included, stopped the worker | High | fixed | `d5adbbfc`, `a8de607a`. `A_lost_connection_does_not_stop_the_outbox_loop`, `A_mail_relay_that_times_out_leaves_a_failed_mail_and_no_exception` |
| 4 | Every scheduled job ran in one transaction, so one failure undid the others and mail went out again | High | fixed | `23ee2433`, `639bd709`. `A_failed_scheduled_job_keeps_what_it_committed_takes_back_its_open_transaction_and_its_interval_still_starts`, `A_job_that_fails_and_a_job_the_scheduler_cannot_record_do_not_stop_the_next_and_its_cursor_moves` |
| 5 | A refused library agent made the schedule run every 30 seconds and filled the audit trail | High | fixed | `23ee2433`. `AGT_S6_a_library_agent_that_stays_refused_is_audited_once_in_its_period_however_often_the_beat_runs` |
| 6 | The register lookups and the address check of a research request could not reach the internet | High | fixed | `3c28f3c9` gave the registers a host list of their own on the proxy, and `12ad41ff` bound their client to the proxy and moved the address check behind the source gateway. `The_register_lookups_leave_through_the_egress_proxy_when_one_is_set_and_never_follow_a_redirect`, `AGT_S7_a_request_to_check_an_address_keeps_the_address_for_the_gateway_and_fetches_nothing_itself` |
| 7 | A scanner error was treated as a virus | High | fixed | `4b782501`, as security finding 11 |
| 8 | No exporter existed | High | fixed in part | `127ba275`, as security finding 22 |
| 9 | An evidence scan failed for good when the scanner was not ready | Medium | fixed | `4b782501`: a scan that fails is delivered again, and `SCANNER_TIMEOUT_SECONDS` bounds the whole exchange with the scanner. `CAS_S7_a_scan_that_fails_is_not_a_verdict_and_only_the_last_delivery_ends_the_file_as_error` |
| 10 | Fifty outbox events shared one transaction and one database context | Medium | fixed | `d5adbbfc`. `A_failed_handler_takes_back_what_it_wrote_and_another_event_is_delivered_all_the_same`, `A_handler_that_runs_for_minutes_holds_its_own_event_and_no_other` |
| 11 | An agent run does not survive a worker stop, and a broken stream leaves the run open | Medium | fixed in part | `a8de607a` gave the outside calls time limits. `Modules/Agents/Launcher.cs:85-94` catches a cancelled call, an HTTP error, an invalid state and bad JSON; it does not name an input or output error, and I found no test of a stream that breaks. A run that stays open is closed by the app after `AGENT_RUN_MAX_MINUTES` (360) |
| 12 | A failed export stayed queued | Medium | fixed | `127ba275`. `REP_S2_a_build_that_breaks_fails_the_job_with_a_reason_and_never_leaves_it_queued` |
| 13 | A reindex failed when one embedding failed | Medium | fixed | `2e8ad425`. `The_index_is_rebuilt_from_the_library_by_command_and_a_failed_embedding_is_left_to_the_sweep_which_asks_for_the_same_words_once` |
| 14 | The migrator had a 30 second command timeout, no lock timeout and no way to run a statement outside a transaction | Medium | fixed | `a22596af`. `A_migration_runs_as_long_as_it_needs_gives_up_on_a_held_lock_and_runs_outside_a_transaction_when_marked` |
| 15 | Log lines carried no request id and no stack frames | Medium | fixed | `fb12a1cf`. `An_unexpected_error_is_logged_with_its_request_id_and_stack_frames_and_never_its_message`. The log lines that the database library writes itself still carry the database's error text, seen in the test run of this review; the review did not list it and nothing tracks it but this line and SPEC section 15 |
| 16 | No metrics and no record of how a job ended | Medium | fixed | `508787cf` (system health routes), `44f03b46` (alerts on error lines). `The_operator_sees_the_waiting_and_the_given_up_events_and_each_jobs_last_runs_and_hands_a_dead_event_back`. No screen shows the system health yet |
| 17 | Hybrid search scanned the whole table, and a failed embedder answered 500 | Medium | fixed | `2e8ad425`. `SRC_S1_a_search_answers_by_keyword_when_the_embedder_is_down_or_slow`. The fix work measured 98 to 201 ms inside the scope for 100,000 chunks, with a stand-in embedder on invented data |
| 18 | The database pool was not sized | Medium | fixed | `cd0cafe3`: `DB_POOL_MAX_SIZE`, 30 by default. `The_database_pool_is_as_large_as_its_setting_says_and_30_connections_when_nothing_is_set`. Terraform does not set it; an alert opens at 80 percent of the database's connections (`infra/gcp/monitoring.tf`) |
| 19 | Liveness depended on the database | Medium | fixed | `cd0cafe3`, `6e87b2df`. `Liveness_answers_while_the_database_is_gone_and_health_names_it` |
| 20 | Thin tests of the scheduler, the backoff and concurrency, and no coverage floor in the workflow | Medium | fixed in part | The worker's tests named in findings 2 to 5 and 10 now exist. Open: `.github/workflows/dotnet.yml` holds no coverage floor for the .NET tests (SPEC section 15) |
| 21 | The retention purge is documented and absent | Low | open | Not built in .NET (AUD-04 is `pending`). It is an invariant of `CLAUDE.md` section 5, so it is an open defect: SPEC sections 2, 3 and 15, `docs/TODO_FOR_alex.md` |
| 22 | Expired export files stayed in the bucket | Low | fixed | `127ba275`. `REP_S2_an_expired_export_loses_its_file_once_and_keeps_its_row` |
| 23 | Any database error was reported as 409 `duplicate_key` | Low | fixed | `379cff81`; the register tests hold that an unrelated database error keeps its own answer (`RegisterTests.cs:225`, `355`, `430`, as `7c2f1731` left them) |
| 24 | Any JSON error answered 400 | Low | fixed | `379cff81`. `A_JSON_error_that_did_not_come_from_reading_the_request_is_an_internal_error` |
| 25 | A request that fails validation gets no list of fields | Low | open | `Platform/Http/Problems.cs` can carry a list of errors for 422 `validation_error`, and a body that cannot be bound still answers 400 `bad_request` without one. No commit names the finding (SPEC section 15) |
| 26 | Evidence was held in memory several times, and the limit could be set far above what the platform passes | Low | fixed in part | `4b782501`: `EVIDENCE_MAX_BYTES` is 25 MiB and at most 30 MiB, and the route reads no more. `CAS_S7_the_upload_route_reads_no_more_than_the_file_limit_and_its_form`. I did not count how often the bytes are copied in memory |
| 27 | The production boot guard missed the scanner, the mail relay, the sender and the project | Low | fixed | `4b782501`, `cd0cafe3`. `In_production_each_process_refuses_to_boot_without_what_only_it_needs` |
| 28 | Removing an infected file's bytes failed when the event was delivered again | Low | fixed | `4b782501`. `CAS_S7_removing_an_infected_files_bytes_again_finds_them_gone_in_the_bucket_and_goes_on` |
| 29 | The same text was embedded once for each language | Low | fixed | `2e8ad425`, proven by the test of finding 13 ("asks for the same words once") |
| 30 | The embedder made one call for each text with no timeout | Low | fixed in part | `2e8ad425` added the timeout. `A_call_to_the_embedding_model_that_hangs_ends_as_a_timeout_and_a_cancelled_caller_stays_cancelled`. Open: the embedder still sends one text in each call (`docs/TODO_FOR_alex.md`) |
| 31 | The nightly register re-check held row locks during its HTTP calls | Low | fixed | `23ee2433`: the register is read with no transaction open, and each entry is then stored in a transaction of its own (`Modules/Organisation/RegisterLookups.cs:545-565`). The commit names no test for this part |
| 32 | A signed-in request makes six or seven database round trips | Low | not verified | I looked for a commit that names it and found none. I did not count the queries of a request at HEAD |
| 33 | The same change filed twice at the same moment answered 500 | Low | fixed | `6018667b`. `The_same_change_filed_several_times_at_once_is_registered_once_and_merged_by_the_others` |
| 34 | A missing key in My work, and a reminder time in the hour the clocks skip | Low | fixed | `6018667b`: `Modules/Home/MyWork.cs:285` reads with `TryGetValue`. `An_hour_the_clocks_skip_is_read_as_the_hour_after`. The product fix report lists the first half as not built; the code shows it fixed |
| 35 | Leftovers of the multi-bank edition: columns named `*_api_key_id`, unique indexes named `..._tenant_id_unique`, the method `api_key`, a passkey count | Low | open | The columns keep their names, and SPEC section 6 now says so. The calendar feed still logs its use with the method `api_key` (`Modules/Watch/CalendarLogic.cs:187`). I did not check the other names one by one |
| Note | The check that stops an agent from approving a kind only a person may approve does not refuse an unknown kind | none given | open | `Modules/Proposals/ProposalLogic.cs:439` reads as the reviewer quoted it. Filing refuses an unknown kind (`Modules/Proposals/Checks.cs:254-259`), so no stored proposal reaches the gap today. Tracked in SPEC section 15 |

## 3. Product (29 findings)

The reviewer judged the edition as a product for SEB's compliance staff and named three
blockers: no agent could become active, every export answered 501, and the core journeys
had never run end to end on the .NET stack.

| No. | Finding | Severity | Status | Evidence |
|---|---|---|---|---|
| 1 | No agent can run on a schedule: every agent is seeded inactive and every definition is a draft | Blocker | open | `e0f887da` makes the deploy refuse a draft, and `6e12fa1a` added watch-sweeper v4, library-confirmer v6 and scope-researcher v4, all `status: draft`. Releasing them needs an evaluation against the approved model, which this branch never had: `docs/TODO_FOR_alex.md`, "Release the agents", and SPEC section 15 |
| 2 | The core journeys are unproven on .NET, and the workflow ran none | Blocker | fixed in part | `87bd3451` runs the `@seb` journeys and the frontend gates in the workflow "SEB edition". Ten journeys exist at HEAD (`frontend/tests/e2e/seb-*.journey.spec.ts`). Open: 144 of the 154 applying `@e2e` scenarios have no journey on the SEB stack (SPEC section 15) |
| 3 | Every export answered 501, and the case file panel offers one | Blocker | fixed in part | `127ba275`, as security finding 22. The case file exports; the other kinds answer 501 |
| 4 | The outbox retried with no wait, the index handler could not recover, there was no reindex command and no view of dead events | High | fixed | `d5adbbfc` (backoff), `2e8ad425` (index handler and the `reindex-library` command), `508787cf` (system health). Tests as quality findings 2, 13 and 16. The command has no Cloud Run job, and no screen shows the system health (SPEC section 15) |
| 5 | Search and Ask were never measured on Gemini; there is no reranker and no evaluation run on .NET | High | open | The code has no reranker (`Modules/Search/Hybrid.cs:58-59`), and the search evaluation runs only against the Django stack. `docs/TODO_FOR_alex.md`, "Measure search and Ask on Gemini"; SPEC section 15 |
| 6 | Audit evidence cannot leave the app: no SIEM stream, no audit log export, no log sink | High | fixed in part | `79cea8c0` keeps Google Cloud's audit logs in a bucket with an optional sink to SEB's SIEM. Open: the stream of the app's own audit trail (INT-03) and the `audit_log` export are not built (SPEC sections 11 and 15) |
| 7 | No reporting: REP-01 to REP-03 are pending and no reports page exists | High | open | Not built. SPEC section 15 names the dashboard (REP-01) and the exports |
| 8 | A person with an organisation role and a library role could not reach the console | High | fixed | `dbcc0d3a`. Frontend tests `registry.test.ts`, `shell.test.tsx`, `console.test.tsx`; journey `ID-S52 an administrator crosses to the library console and back, and a person with no console page gets no link` |
| 9 | A risk acceptance that waits for a second person was invisible | High | fixed | `56d51ee3`. `REG_S6_a_requested_risk_acceptance_is_counted_for_and_told_to_those_who_can_approve_and_never_the_requester`, `The_decide_now_count_holds_the_open_proposals_people_filed_and_is_zero_without_the_permission` |
| 10 | The private records page had no way in, and the Today row led nowhere | High | fixed | `dbcc0d3a`. `registry.test.ts`, `TodayScreen.test.tsx` |
| 11 | New library records got no translations: the translator agent did not exist | High | fixed | `a3bac801`: a worker job. `PRO_S19_a_regulations_title_and_summary_reach_every_content_language_as_labelled_machine_translations`, `PRO_S19_the_schedule_asks_once_per_record_and_an_unusable_or_missing_answer_files_nothing`, `PRO_S19_the_models_answer_is_read_strictly` |
| 12 | The baseline needed an operator to run it again after each round of approvals | High | fixed | `d5d0bde6`. `BaselineTests.The_schedule_registers_the_sources_and_files_what_is_due_without_an_operator_and_zero_switches_it_off` |
| 13 | Lithuania has no inventory, and some United Kingdom texts and circulars are absent | High | open | Content work that needs the owner or SEB: `docs/TODO_FOR_alex.md`. The source check of 2026-12-15 also found the two Lithuanian source addresses unreadable (`docs/runbooks/SEB_SOURCE_CHECK.md`) |
| 14 | The spec promised a calendar download, the screen offers only an address, and the copy said "your bank" | Medium | fixed in part | `da10a873` corrected the copy. The spec now says that the code keeps the token address. Open: the download is not built and waits for O-06 |
| 15 | A session that ends loses what the person typed | Medium | open | Not attempted, as frontend finding 8. SPEC section 15 |
| 16 | A person who left keeps access for up to ten hours | Medium | fixed in part | As security finding 5. An organisation sets its own session limits, between 15 and 480 minutes idle and at most 24 hours in all. Open: O-05 |
| 17 | The copy names the vendor and several banks | Medium | fixed | `da10a873`, English and Swedish; `AuthFrame.test.tsx` and the screen tests. The contact addresses are build settings with no default. The wordmark and the favicon are still the vendor's mark (`docs/TODO_FOR_alex.md`) |
| 18 | The security log showed raw keys for the edition's events | Medium | fixed | `6ff9e070`. `members-presentation.test.ts`; journey `ID-S43 the security log names a refused sign-in and a sign-in that went through, in words` |
| 19 | A "this looks wrong" report reaches nobody | Medium | open | Not built: no notice goes to the reviewers and no console page lists the reports. The reporter and a holder of `proposals.create` can read one (`Modules/Governance/GovernanceLogic.cs:244,259`). SPEC section 15; the owner's question on who reads a report is in `docs/TODO_FOR_alex.md` |
| 20 | The spec said "kept" for parts that nothing implements: the retention purge, WAT-06, SRC-04, REG-06, VOC-09, COL-03 | Medium | fixed in part | The spec (version 1.2, sections 2, 3, 11 and 15) now says what is not built. The parts themselves are still `pending` in their `app.md` |
| 21 | The getting-started checklist cannot finish, and it says "Invite the first member" | Medium | open | `da10a873` corrected the copy. The step `vocabularies` is still always false (`Modules/Organisation/TenantLogic.cs:102`), as it is in Django, so the fix work judged it not a defect of the port. The list still cannot finish (SPEC section 15) |
| 22 | Accessibility is unproven: no automated run and no lint rule | Medium | open | I looked in `frontend/package.json` for an accessibility test library and a lint plugin and found neither. `8ec7b149` and `dac912f0` fixed single defects (frontend findings 12, 13 and 29). SPEC section 15 |
| 23 | A mass approval held the transaction of the whole outbox batch | Medium | fixed | `d5adbbfc`: each event has a transaction of its own. `A_handler_that_runs_for_minutes_holds_its_own_event_and_no_other` |
| 24 | Administrators were not told when the cap pauses an agent | Low | fixed | `a234df0b`. `AGT_S6_the_cap_refuses_a_run_now_pauses_a_scheduled_one_and_tells_the_people_who_manage_agents` |
| 25 | The what-applies answer for an agent lacked the register decisions | Low | fixed | `ea456408`. `ACC_S4_an_agent_with_tenant_reach_reads_the_decisions_in_its_scope_and_nothing_else`; the two lines left `contract-parity.allow` |
| 26 | Records about model output name the wrong model | Low | fixed in part | `6e12fa1a`: the newest definitions name the edition's model line. Open: the seeded agent versions still name another provider's model (`backend-dotnet/db/migrations/0002_reference_data.sql:20-22`), and Ask stores the model's name as its version (`Modules/Search/Ask.cs:263`). `docs/TODO_FOR_alex.md`, "Decide whether the reference data should start at the new versions" |
| 27 | The screens exist in English and Swedish only | Low | open | `frontend/src/messages/*/` holds `en.json` and `sv.json` only. No decision asks for more (SPEC section 15) |
| 28 | Feedback has no export and no mail to the people who build the app | Low | open | I found no mail and no export in `Modules/Feedback/`. An administrator reads and answers feedback on a screen. SPEC section 15 |
| 29 | A re-tag asked from the console never files its batch | Low | open | Not built: Django's function has no caller either, and the port needs a way in for the agent. SPEC section 15 |

## 4. Frontend (30 findings)

The reviewer read `frontend/` against the .NET contract and reported three high findings,
sixteen medium and eleven low. The tests named below are in `frontend/src/` unless the row
says journey.

| No. | Finding | Severity | Status | Evidence |
|---|---|---|---|---|
| 1 | Members after the first 100 could not be managed | High | fixed | `91c6513d` (pages of 50), `0c59c66e` (the API reads one member by id). `MembersScreen.test.tsx`, `MemberDetailScreen.test.tsx`, `features/tenant-admin/hooks.test.tsx` |
| 2 | No way into the console for a person with both kinds of role | High | fixed | `dbcc0d3a`, as product finding 8 |
| 3 | No end-to-end proof on .NET: the old journeys cannot pass, and the workflow ran no SEB journey and no frontend gate | High | fixed in part | `87bd3451`: the workflow "SEB edition" runs the frontend gates against the .NET contract and the `@seb` journeys. Open: ten journeys cover 10 of 154 applying scenarios, and the journeys of the other edition are still in `frontend/tests/e2e/` at HEAD (SPEC section 15) |
| 4 | The public demo mode was still wired in | Medium | fixed | `3c94f27c`: the demo is gone, and the pages deny framing. `response-headers.test.ts` |
| 5 | Answers under `/api` carried no `Cache-Control: no-store` | Medium | fixed | A header rule in the frontend did nothing and was withdrawn (`348a8d71`, `0a0086d8`). `0c59c66e` sets the header in the API's pipeline, with a test in `PlatformTests.cs` |
| 6 | The content security policy allows inline scripts | Medium | open | Not attempted: a nonce needs each page rendered for each request (`src/shared/navigation/response-headers.ts:16`). SPEC section 15 |
| 7 | A failed step-up left the pop-up on the sign-in screen | Medium | fixed | `81254630` (screen), `77b66da9` (API). `auth-seb.test.tsx`; journey `ID-S46 a step-up that Entra ID does not confirm says it failed, and nothing is changed` |
| 8 | A session that ends discards typed work, and there is no idle lock | Medium | open | Not attempted: every 401 would have to sign in again in place. SPEC section 15 |
| 9 | Sign-out looked successful when it had failed | Medium | fixed | `3ca1c741`. `features/identity/hooks.test.tsx`, `SessionGate.test.tsx` |
| 10 | No error boundary | Medium | fixed | `c8f2924f`. `RouteError.test.tsx`; not exercised in a browser |
| 11 | Every page had the same document title | Medium | fixed | `c5178330`. `document-title.test.tsx`; journey ID-S42 asserts two titles |
| 12 | Field hints and errors were not tied to their controls, and required fields were not marked | Medium | fixed | `8ec7b149`. `primitives.test.tsx` |
| 13 | Two open dialogs shared one description id | Medium | fixed | `8ec7b149`. `primitives.test.tsx` |
| 14 | Refusals appear in English in the Swedish screens | Medium | fixed in part | `0863194c`: 23 codes have a sentence in the reader's language. `problem-text.test.ts`. Open: `validation_error`, `unknown_key`, `invalid_transition` and similar codes still show the API's English detail (SPEC section 15) |
| 15 | The security log did not know the edition's events | Medium | fixed | `6ff9e070`, as product finding 18 |
| 16 | Copy of the multi-bank product and the vendor's addresses | Medium | fixed | `da10a873`, as product finding 17 |
| 17 | About thirty test private keys are committed and unused in this edition | Medium | open | `frontend/tests/e2e/support/e2e-passkeys.generated.ts`, `passkeys.ts` and `agent-key.ts` are still in the tree at HEAD. They go when the journeys of the other edition are ported or deleted (SPEC section 15) |
| 18 | The app version in a feedback item was always the package version | Medium | fixed | `67cc0abe`; the image build takes `APP_VERSION` (`frontend/Dockerfile:32,38`) and the deploy passes it. `app-version.test.ts`. The image itself was not built in the review |
| 19 | Gaps in the SEB journeys: an assertion that cannot fail, FBK-S2 and FBK-S3 untested in the screens, no step-up refusal | Medium | fixed in part | `94293284` named the feedback journey after the three scenarios it walks through (FBK-S1 to FBK-S3: send, answer, read the answer), and `81254630` added the journey of a step-up that is not confirmed. Open: the journey still sends feedback from `/watch` with no query, so its check that only the path is sent cannot fail (`frontend/tests/e2e/seb-feedback.journey.spec.ts:19-29`) |
| 20 | Screens that poll keep the session alive | Low | open | Six queries still poll while a job runs (`refetchInterval` in `ResearchRequestList.tsx`, `CaseFilePanel.tsx` and four hooks), and any request moves the session's idle clock (`Platform/Auth/SessionStore.cs:79-80`). Each stops when its job ends. SPEC section 15 |
| 21 | Hand-written types where the contract has them | Low | fixed | `f8fb7df5`; typecheck |
| 22 | Dead code, and the unused package `input-otp` | Low | fixed | `f8fb7df5`. The pins table in `CLAUDE.md` section 4 still lists `input-otp` |
| 23 | The opener policy on the proxied sign-in callback may cut the pop-up from its opener | Low | not verified | The frontend's header rules do not reach an answer passed on from the API, which the fix work measured on a production build (`src/shared/navigation/response-headers.ts:50-53`), and `/step-up-done` is served with `unsafe-none`. The step-up journey passes against the stand-in provider. Nothing was tried against a real Entra ID tenant, which is what the reviewer asked for |
| 24 | Lists stop at one page of 100 | Low | fixed in part | `f7ab67e3` for the three places named. `pages.test.ts`, `agents/api.test.ts`, `reference.test.ts`. Open: agent access entries, organisation units, products, the organisation's own agents and the library watch list still read one page; the runs panel reads at most five pages (SPEC section 15) |
| 25 | My feedback did not show the description that was sent | Low | fixed | `9470fe4e`. `feedback-screens.test.tsx` |
| 26 | The feedback entry is two steps deep in the account menu, and focus after the dialog closes | Low | not a defect | The place is the decision D-156: "Send feedback" in the account menu of every screen (`src/components/shell/AccountMenu.tsx:157-160`). I did not check where focus goes when the dialog closes |
| 27 | Times are shown without a zone label | Low | open | `src/shared/utils/format.ts:44-51` formats a time in the reader's zone and adds no zone name. No commit names the finding (SPEC section 15) |
| 28 | The sign-in screen is always in the default language | Low | open | The page is rendered before a person is known (`src/app/(auth)/sign-in/page.tsx:6`). No commit names the finding (SPEC section 15) |
| 29 | The sidebar animation ignored the reduced-motion setting | Low | fixed | `dac912f0`. `sidebar.test.tsx` |
| 30 | Queries retried 403, 404 and 422 answers | Low | fixed | `8efed7bc`. `query-retry.test.ts` |

## 5. Infrastructure, pipeline and agents (29 findings)

The reviewer read `infra/gcp/`, the workflows and `agents-adk/` and reported nine high
findings, fifteen medium and five low. The agents' tests named below are in
`agents-adk/tests/`. The Terraform plan tests are in `infra/gcp/tests/plan.tftest.hcl`;
the fix work reported all 16 green, and this review did not run them again.

| No. | Finding | Severity | Status | Evidence |
|---|---|---|---|---|
| 1 | The workload identity condition named no branch and no workflow | High | fixed | `fa339f4d`. `441b01fd`: the deploy takes only a commit whose "SEB edition" run succeeded and runs in the environment `gcp-production`. The reviewers of that environment are a repository setting that I cannot read |
| 2 | The new code was not scanned: no C#, no agents, no Terraform, no images | High | fixed | `87bd3451` (CodeQL for C# and Python, osv-scanner, Trivy on Terraform and both Dockerfiles), `c6e6da04` (Dependabot). `98981f1f` fixed what the first C# scan found |
| 3 | The network attachment accepted any project | High | fixed | `a16706d9`: `ACCEPT_MANUAL`, and Terraform ignores the accept list |
| 4 | No audit logging was configured | High | fixed | `79cea8c0`: Data Access logs, a bucket `cw-audit` in the EU with a customer key and a retention variable, and an optional sink to SEB's SIEM |
| 5 | No alerts, uptime checks, service level objectives, budget or runbooks for GCP | High | fixed in part | `44f03b46`: alerts on error lines of the API and the worker, on the database's CPU, disk and connections, and a private uptime check. Open: service level objectives, a budget alert and runbooks (SPEC section 15) |
| 6 | One region for the database, the backups, the bucket and the keys | High | open | Not built. SPEC section 13, O-19; `infra/gcp/README.md`, "Known gaps" |
| 7 | The egress proxy blocked the register lookups, and the address check had no route out | High | fixed | `3c28f3c9`, `12ad41ff`, as quality finding 6 |
| 8 | The agents' model calls were not logged, so cost stayed 0 and the monthly cap never tripped | High | fixed | `d5daa89f`. `test_model_calls.py`: `test_each_model_call_is_logged_with_its_model_tokens_cost_and_prompt`, `test_a_call_the_app_refuses_to_log_stops_the_run_before_its_answer_is_used`. Open beside it: a model call that fails is counted and not logged, and the route takes no idempotency key (SPEC section 15) |
| 9 | A draft definition could be deployed, the definitions named another provider's model, and the confirmer had no labelled evaluation | High | fixed in part | `e0f887da`: the deploy refuses a draft unless asked. `test_deploy.py`: `test_a_draft_is_not_deployed_by_accident`. `6e12fa1a`: new versions for this edition. Open: all three newest versions are drafts, no evaluation has run against Gemini, and library-confirmer has no labelled case (`docs/TODO_FOR_alex.md`) |
| 10 | No egress firewall on the Cloud Run subnet and no VPC Service Controls | Medium | fixed in part | `912e5215`: the subnets are denied every private range but the proxy, the database and, for the worker, the mail relay. Open: VPC Service Controls (O-21) |
| 11 | A project-wide Vertex AI role for the API and the worker, and anyone who may query an agent can send it any message | Medium | fixed in part | `1e29ecfd`: two custom roles, prediction for the API, the worker and the agents, and querying an agent for the worker only. `e6b3add2`: a run takes only the app's start message. `test_agents.py`: `test_anything_but_the_apps_start_message_is_refused_before_a_model_call`. Open: the start message is not signed, so IAM on the deployed agent is the only guard (SPEC section 15) |
| 12 | No image provenance: deploy by tag, no signing, no software bill of materials, no Binary Authorization | Medium | fixed in part | `441b01fd`: images are deployed by digest. Open: signing and Binary Authorization (O-20). I did not check the order of migration and code in a deploy |
| 13 | Cloud SQL lacked the logging flags and pgAudit | Medium | fixed | `df0f75c3` |
| 14 | Customer keys were missing on the registry, the staging bucket, the secrets, the agents and the logs | Medium | fixed in part | `dcfe5e42`, `deed8b33`, `79cea8c0`. Open: the agents' own key (O-18). The registry's key needs a new repository |
| 15 | The pool default against the database's connection limit, and a liveness probe that touches the database | Medium | fixed | `6e87b2df` (probes on `/live/`, and on `/robots.txt` for the web), `cd0cafe3` (`/live/`, `DB_POOL_MAX_SIZE`). Tests as quality findings 18 and 19 |
| 16 | The migrator's password: secret version `latest`, a weak TLS mode, an unclear first-apply step | Medium | fixed | `976da766`: version variables that refuse `latest`, `sslmode=verify-ca` |
| 17 | The API and the worker could delete objects in the bucket | Medium | fixed | `7b3717a4`: the API creates and reads, and the worker keeps the role that deletes, because it removes infected files. A retention policy is left out for the same reason |
| 18 | Dependencies are not locked end to end, and the agents are deployed from a workstation | Medium | open | `151c3a65` pinned five more packages of the agents. I found no `packages.lock.json` under `backend-dotnet/` and no hash in `agents-adk/requirements.txt`, and `agents-adk/deploy.py` is still run by a person. No commit names the rest (SPEC section 15) |
| 19 | Prompt injection: the model could overwrite fixed fields of a tool call, and a flagged page was handed over without consequence | Medium | fixed in part | `7acc6365`, `2d1c02e6`. `test_tools.py`: `test_every_tool_of_every_agent_has_a_case`; `test_flagged.py`, seven tests. Open: the app does not derive a proposal's flags from the fetched pages and does not refuse an agent's approval that cites a flagged page; only the agent's runner does (SPEC section 15, `docs/TODO_FOR_alex.md`) |
| 20 | The agents' fetcher had no bound on PDF pages or parse time, and its subdomain rule differed from the proxy's | Medium | fixed in part | The source gateway replaced that fetcher (merge `a72830dc`, ADR 0077): one time limit for the whole fetch, a parse limit and a size limit (`FETCH_TIMEOUT_SECONDS`, `FETCH_PARSE_SECONDS`, `FETCH_MAX_BYTES`). `SourceGatewayTests.A_fetch_that_takes_too_long_or_cannot_connect_is_failed_with_a_reason_and_no_trace`, `AGT_S23_a_body_larger_than_the_cap_is_refused_while_it_streams`. Open, as ADR 0077 says: a PDF built to exhaust memory can stop a worker once, and the app accepts a subdomain that the proxy's exact list then refuses |
| 21 | Mail used STARTTLS only when offered, on port 25 | Medium | fixed | `05ac83ca`, as security finding 16 |
| 22 | Flow logs were missing on two subnets | Medium | fixed | `dcfe5e42`. Private Google Access stays off on the agents' subnet by D-157 |
| 23 | The agents' path to Gemini and their identity token are unproven | Medium | open | Nothing has run on Agent Runtime or against a real model (SPEC section 15, "Nothing has run for real") |
| 24 | The documents disagreed with the build | Medium | fixed in part | `aa1afec3` corrected `infra/gcp/README.md`; this review corrected `docs/seb/SPEC.md`, `docs/seb/ARCHITECTURE.md` and ADR 0073. Open: the README's "Known gaps" has lines that later fixes made stale, for example that the app writes an exception as its type only |
| 25 | Checkouts kept credentials, service images by tag, a loose Terraform version | Low | fixed in part | `87bd3451`, `441b01fd`, `aa1afec3`. Open: the `pgvector/pgvector:pg16` service image is still named by tag |
| 26 | ClamAV by tag, a bootstrap image with no tag, no web probes, and seed code and notes in the image | Low | fixed in part | `9d25f3c2`. Open: the end-to-end seed and its data are compiled into the production image (SPEC section 15) |
| 27 | Query strings, a search text included, are in the load balancer's and Cloud Run's request logs | Low | open | `infra/gcp/lb.tf:34-38` logs every request, and no commit names the finding. Tenant content in logs is against `CLAUDE.md` section 5, so it is an open defect (SPEC section 15) |
| 28 | Forwarded headers were trusted from any sender | Low | fixed in part | `c2ea6836`, as security finding 13; O-22 |
| 29 | The runner's budgets: one limit not enforced, a missing key meant no limit, no cap on time | Low | fixed | `607d4628`. `test_agents.py`: `test_a_missing_budget_stops_the_run_and_never_means_no_limit`, `test_a_definition_without_a_budget_it_counts_is_not_built` |

## 6. Specs (25 findings)

The reviewer compared `docs/seb/SPEC.md`, the ADRs and every `app.md` with the code. It
gave no severity. Its answer was that the specs were not fully updated: about fifteen
wrong statements in the spec, and seventeen `app.md` files that the edition had not
touched.

| No. | Finding | Severity | Status | Evidence |
|---|---|---|---|---|
| 1 | Evidence upload answered 503 in production | none given | fixed | `4b782501`, as quality finding 1 |
| 2 | The register lookups were blocked, and O-10 differed from Terraform | none given | fixed | `3c28f3c9`, `12ad41ff`; SPEC sections 3 and 13 (O-10) now name `register_hosts` |
| 3 | The retention purge is absent, and the spec said it stays | none given | open | As quality finding 21. The spec now says that it is not built |
| 4 | No translator, and "every module ported" was wrong | none given | fixed | `a3bac801`; SPEC sections 8 and 15 |
| 5 | Revoking a principal had no step-up | none given | fixed | `0cfe392b` |
| 6 | Registering a principal needed only `agents.manage` | none given | fixed | `0cfe392b` |
| 7 | The calendar feed keeps its token address, and the spec said "download" | none given | open | The spec (section 10, O-06) now states what the code does. The decision is the owner's, as security finding 7 |
| 8 | Columns named `*_api_key_id` remain, and three documents said they were renamed | none given | fixed in part | SPEC section 6 and ADR 0074 now name the columns that kept their names. Open: `backend-dotnet/PORTING.md:24` still says that they are renamed |
| 9 | The spec said "403 `no_access`", and the code redirects | none given | fixed | SPEC section 4.1 |
| 10 | ClamAV was drawn as a service of its own | none given | fixed | SPEC section 3, ARCHITECTURE section 2, ADR 0073. I did not check `architecture.excalidraw` or `architecture.png` |
| 11 | "Cloud NAT" where the build has Secure Web Proxy | none given | fixed | ARCHITECTURE section 2, ADR 0073 |
| 12 | "Both database users use IAM", and the migrator's secret was not named | none given | fixed | ARCHITECTURE section 2, SPEC section 3 |
| 13 | "253 operations" | none given | fixed | SPEC section 15: 264 operations on 220 paths, counted from `backend-dotnet/openapi.json` |
| 14 | "214 tests" | none given | fixed | SPEC section 15: 410 tests, from a run at commit `06444da9` |
| 15 | The list of new operations left out the model-call route and listed `/auth/callback` | none given | fixed | SPEC section 7 |
| 16 | A person with only a library team role could not send feedback | none given | fixed | `a1b5a70b`. `FeedbackTests.FBK_S1_a_person_who_holds_only_a_library_team_role_sends_feedback_too` |
| 17 | The SIEM stream (INT-03) read as built | none given | fixed | SPEC section 11 and ARCHITECTURE section 1 say that it is not built. The stream itself is open, as product finding 6 |
| 18 | "Errors go to Error Reporting" | none given | fixed | SPEC section 10 |
| 19 | ADR 0075 item 5, one test for each `@integration` scenario, is not met | none given | fixed in part | `2b54182c`: a gate holds every applying scenario to a test or a stated reason, and ADR 0075 says so. Open: 90 scenarios are on the allow list, which can only shrink |
| 20 | Two stale lines in the "Known gaps" of `infra/gcp/README.md` | none given | fixed in part | `aa1afec3` corrected both. Other lines are stale at HEAD, as infrastructure finding 24 |
| 21 | Four small wrong statements: a section number in a code comment, the default of `GEMINI_MODEL`, the seeded agent versions, an example prefix in the porting guide | none given | open | All four are as the reviewer found them: `Platform/Auth/Permissions.cs:5` cites SPEC section 6 where it means 5; `Platform/Settings.cs:164` defaults to a model that Terraform does not name (production refuses to start without the variable); `db/migrations/0002_reference_data.sql:20-22`; `backend-dotnet/PORTING.md:126`. None is a document of this review (SPEC section 15) |
| 22 | One session holds both kinds of role, against ADR 0067 and D-122 | none given | open | ADR 0072 now says that it amends ADR 0067 and D-122, and SPEC section 4.1 states the rule. The owner has not confirmed it in words (`docs/TODO_FOR_alex.md`) |
| 23 | No rule for reading "bleqq", "the platform" and "the console" in the older documents | none given | fixed | SPEC, the reading rule after the version table |
| 24 | No .NET test and no scenario text for the Entra ID sign-in, the step-up and the session limits | none given | fixed | `77b66da9` (`IdentityTests`, ID-S42 to ID-S51), `75e95afe` (the scenarios in `backend/apps/identity/app.md`) |
| 25 | `Idempotency-Key` is accepted and not read on the watch and agent-run writes | none given | open | SPEC section 7 states it: those writes are idempotent by their data, and the model-call route is not. `CLAUDE.md` section 12 asks for idempotency on agent writes (`docs/TODO_FOR_alex.md`) |

The specs notes also held parts without numbers. Their state is as follows.

- The format gaps are closed: feedback has an `app.md` and PRD rows (`94293284`), the Entra
  ID scenarios have IDs and the journeys carry them (`75e95afe`), every `app.md` has the
  "SEB edition" column (`40465e13`), a gate holds the scenarios to the .NET tests
  (`2b54182c`), and the workflow runs it with the journeys (`87bd3451`).
- The other documents now know the edition: the README, the conventions and the runbooks
  (`322d79ca`), and `docs/DECISIONS.md`, `docs/plans/IMPLEMENTATION_STATUS.md`,
  `docs/TODO_FOR_alex.md`, `docs/PLAYBOOK.md` Appendix B and `CLAUDE.md` section 10 in this
  review.
- The requirements whose fate the reviewer called unclear (among them INV-07, PRO-03,
  OWN-03, OWN-04, AUD-03, AGT-03, AGT-04, REP-04, HOM-04, VOC-09 and ID-08) are questions
  for the owner in `docs/TODO_FOR_alex.md`.
- The source gateway has its scenarios since `e303cd13`: AGT-S20 to AGT-S28 in
  `backend/apps/agents/app.md`, each with a .NET test that carries the ID and a skipped
  stub for the other edition's gate in `backend/apps/agents/tests_scenarios.py`.

## 7. Second passes (46 findings and eight frontend items)

After the fixes of sections 1 to 6 were merged, three more passes ran on the merged code.
Two reviewers read it again and changed nothing, one for security and one for the
platform (Terraform, the workflows and the agents), and a frontend pass took the eight
items that the first frontend fixes had left. A fix branch or a direct commit then took
each finding. A second reliability pass and a second product pass followed on f5b1d2d5
(sections 7.5 and 7.6). The totals above do not count this section.

### 7.1 Security, second pass (6 findings)

| No. | Finding | Severity | Status | Evidence |
|---|---|---|---|---|
| 1 | A holder of `agents.manage` alone could give an identity of the organisation's own agent the library team's scopes | high | fixed | `9772f3de`: `sources:write`, `changes:write` and `proposals:review` answer `scope_not_for_kind` for an agent of scope `tenant`; `AgentsTests.AGT_S15_...` |
| 2 | An evidence upload was read into memory before the gate answered 401 | low | fixed | `9772f3de`: a form from a caller nobody knows is refused before it is read; `PlatformTests.A_form_from_a_caller_nobody_knows_is_refused_before_it_is_read`, which fails without the fix |
| 3 | `fetch-source` printed the page text of a fetched page | low | fixed | `9772f3de`: in production the command prints the summary only; `SourceGatewayTests` |
| 4 | The calendar feed's token is in the load balancer's request log | low | fixed | `36a20d8d`: log exclusion `cw-calendar-feed-requests` with a plan assertion |
| 5 | Parsing a page is not cancelled after the parse limit | low | fixed in part | The limit is checked for each PDF page and for each 4,096 HTML nodes, so a long parse stops between steps. One call into the PDF or HTML library still cannot be cut short |
| 6 | A backtracking expression read register pages with no time limit | low | fixed | `9772f3de`: a two second limit, and a page that exceeds it reads as "register unavailable"; `OrgUnitsTests.A_register_page_reads_as_its_lines_...` |

The reviewer also noted that the boot guards key on `CW_ENVIRONMENT=production`, whose
default is `local`. Terraform sets the value, and `settings_overrides` can no longer
change it (`36a20d8d`).

### 7.2 Platform, second pass (14 findings)

| No. | Finding | Severity | Status | Evidence |
|---|---|---|---|---|
| 1 | A failed deploy left the three services on different versions, and production could plan without a mail server | medium | fixed | `57f5a12c`, `36a20d8d`: new revisions take no traffic until all three started; plan tests `production_names_its_mail_server` and `a_test_environment_may_go_without_mail`. No canary and no automatic move back |
| 2 | The web server shared the API's subnet | medium | fixed | `36a20d8d`: subnet `cw-web`, denied every private address; plan test `the_web_subnet_is_large_enough_for_cloud_run` |
| 3 | The proxy is not the only way out, and a note said it was | medium | fixed in part | `36a20d8d`: `.run.app` left `NO_PROXY`, every workload is asserted on `ALL_TRAFFIC`, and the notes state the limit. Private Google Access still reaches a Google API of another project; only VPC Service Controls close that (O-21) |
| 4 | Nothing scanned the images that run, and nothing started the API image | medium | fixed | `57f5a12c`: the workflow starts the API image and scans the three images at MEDIUM and above; `e3b852c9` moved the base image to the digest its tag names |
| 5 | The agents' packages had no hashes, and a deploy took the working tree | medium | fixed in part | `5cc68d5b`: two hashed locks, `pip install --require-hashes`, a deploy refuses a tree that differs from its commit and labels the commit; `agents-adk/tests/test_deploy.py`. Agent Runtime's own install does not check hashes |
| 6 | The identity federation's condition used a claim that only reusable workflows carry | medium | fixed | `36a20d8d`: `workflow_ref`, held by a plan assertion |
| 7 | The plan tests proved less than they said, and `settings_overrides` could change a derived setting | medium | fixed | `36a20d8d`: the setting names are read from `Platform/Settings.cs` in the test; five plan tests refuse a derived setting, a secret and a proxy variable |
| 8 | A fetched page could rebuild the mark that fences untrusted text | low | fixed | `5cc68d5b`: runs of three or more angle brackets are cut to one and the page is flagged; `agents-adk/tests/test_fetch.py`, where the old code fails nine tests |
| 9 | No alert saw a dead API | low | fixed | `36a20d8d`: an alert on the API's share of 5xx answers and alerts on refused egress. The uptime check still asks the web server only |
| 10 | Dependabot targets `main` and has no entry for the edition's folders | low | open | `docs/TODO_FOR_alex.md`. The edition's branch gets no update pull requests |
| 11 | The deploy accepted a pull request's run as proof, and the gcloud version floated | low | fixed | `57f5a12c`: only a push or a by-hand run counts; gcloud is pinned |
| 12 | Notes in Terraform and the README were stale | low | fixed | `36a20d8d`, `5cc68d5b` |
| 13 | The agents' role may be too narrow, and `gemini_location` took any value | low | fixed in part | `36a20d8d`: `gemini_location` must be `eu`. Whether an agent runs with `aiplatform.endpoints.predict` alone is a check on the first deploy (`infra/gcp/README.md`) |
| 14 | The calendar feed's token in the request log | low | fixed | As finding 4 of 7.1 |

None of the Terraform has been applied. The plan tests run on mocked providers, so whether
Cloud Monitoring accepts the new alert filters is not proven.

### 7.3 Frontend, second pass (8 items)

| No. | Item | Status | Evidence |
|---|---|---|---|
| 1 | The audit log's filter offered kinds this edition never writes | fixed | `0f9d0e8f`: the list is held to the API's code by a unit test; `e3b852c9` files a tag under the record's own kind |
| 2 | No screen showed the state of the background work | fixed | `418a27f8`: `/console/system-health` for holders of `system.health` |
| 3 | Five lists stopped at 100 rows | fixed | `3d9b5a5a`, `da7d24ce` |
| 4 | Three refusals read in English only | fixed in part | `c50eb224`: a sentence in the reader's language, followed by the API's own line. The API's line stays English, because the limit or value exists only in that sentence |
| 5 | Two refusals named a permission key and no reason | fixed | `9419f284` |
| 6 | A refusal the API never gives was handled | fixed | `12db68ce` |
| 7 | A session that ended during a write lost what the person typed | fixed | `2f48126b`: the person signs in again in a window and sends the write again; a different person makes the page reload. `e3b852c9` sends a refused sign-in to that window |
| 8 | The content security policy allowed inline scripts | fixed | `e93d9314`: a nonce for each page and `'strict-dynamic'`. Every page is rendered for its request; the first byte of `/watch` moved from 1.6 ms to 4.8 ms at the median on the production build |

### 7.4 What else changed after the first record

- The API now decides the risk flags of what an agent files, from the pages the agent's
  own run fetched, and refuses an agent's approval that cites a flagged page (`fa16c83f`;
  AGT-S17 to AGT-S19, PRO-S22, PRO-S23 and WAT-S13).
- A first row is no longer read without an order or a key, and the tests fail on such a
  read (`d0896556`).
- The deployed API image carries no journey seed and no test people (`e3b852c9`).
- The database library's own log lines no longer carry the database's error text, which
  can echo what a person typed (the note under quality finding 15):
  `PlatformTests.A_database_error_that_echoes_what_a_person_typed_is_logged_without_that_text`
  fails without the change.
- Building both images found that the web image no longer built, because the journeys'
  config was type checked without the helper it imports (`7f876476`). The scan of the
  three images that run passes with 20 dated acceptances, all MEDIUM, each tied to a
  package version (`.trivyignore.yaml`).
- Three rows above are older than the code. Quality finding 35: the calendar feed's
  security log names the method `feed_address` since `54e48acd`. Specs finding 8:
  `backend-dotnet/PORTING.md` is corrected (`e303cd13`). Specs finding 21: the comment in
  `Permissions.cs`, the default of `GEMINI_MODEL` and the example in `PORTING.md` are
  corrected (`e303cd13`); the seeded agent versions stay as they are, because the release
  procedure publishes the new ones (O-03).

### 7.5 Reliability, second pass (9 findings)

Each fix has a test that failed before it.

| # | Finding | Severity | Status |
|---|---|---|---|
| 1 | A translation call that the model never answers stops every scheduled job, because the worker runs its schedule in one loop | HIGH | Fixed (`f0e9e337`): each call has `LIBRARY_TRANSLATION_TIMEOUT_MS` (120 s). The model client has no client-wide limit, because Ask streams inside a person's request |
| 2 | The embedding sweep drains the whole backlog in one run, and a translation run makes up to 100 calls, while the worker's other jobs wait | MED | Fixed (`7914eca2`): `SEARCH_EMBED_SWEEP_MAX_S` (120 s) and `LIBRARY_TRANSLATION_RUN_MAX_S` (300 s) end a run, and the next run goes on |
| 3 | What applies holds the agent spend lock while the model answers | MED | Fixed (`588d603f`): the cap is checked before the call and the lock is taken only to log the cost. Summaries at the same moment can each pass the cap by one call's cost |
| 4 | A search index rebuild runs in one transaction, and embedding locks rows while the model answers, so approvals wait | MED | Fixed (`dd6850d2`): a rebuild commits each piece; embedding reads without a lock and writes back only where the text is unchanged |
| 5 | The source gateway's cache serves a 429 or 5xx answer to every agent | LOW-MED | Fixed (`de3f10b7`): only answers below 400 are cached |
| 6 | A page added to a change while an agent confirms it can escape the check for flagged pages | LOW-MED | Fixed (`acc7e194`): adding a page takes the change's row lock, as a confirmation does |
| 7 | The library baseline files a refused entry again every hour, one refused source stops the whole filing, and a renamed source is registered again | LOW | Fixed in part (`c5a462b0`): a refusal is recorded once and filed again only when its words change, and each source is registered on its own. A source cannot be renamed, so the third part does not hold |
| 8 | A broken compressed body escapes the fetcher as an error and leaves the fetch stuck | LOW | Fixed (`1631e161`): it ends as `failed` with `decode_failed` |
| 9 | One expired export file that cannot be deleted keeps every later one in storage | LOW | Fixed (`fcd89b10`) |

The fix of finding 4 made one embedder run at a time, and the sweep then stopped when a
delivery held the lock, so a backlog waited a minute per batch. The journey stack found it
by not starting; the sweep now waits and asks again within its time (`3848052d`).

Not verified: whether the Gemini SDK stops a cancelled call (the worker moves on either
way), real Cloud Storage for finding 9, and the speed of the baseline's audit read on a
large audit table.

### 7.6 Product, second pass (9 findings)

| # | Finding | Severity | Status |
|---|---|---|---|
| 1 | The owner of a case cannot give an action to anyone else | HIGH | Fixed (`278e3a29`) |
| 2 | Evidence stays "Being checked" and sign-off stays shut until the page is reloaded | MED | Fixed (`171c1111`): the list asks again every `EVIDENCE_POLL_MS` (3 s) while a file is checked |
| 3 | A removed member can never come back | MED | Owner decision (`docs/TODO_FOR_alex.md`) |
| 4 | On day one, the people pickers list only people who have signed in | MED | Owner decision; the pickers now say that a person appears after their first sign-in (`18062506`) |
| 5 | A run of the organisation's own agent reads "no findings" though it filed proposals | MED | Fixed (`c5a7e071`) |
| 6 | "Research a topic", "Check a web address" and "Run now" return nothing to read | LOW-MED | Owner decision on a result summary; the screen no longer promises an answer (`84e61c4d`) |
| 7 | The removal dialog offers owners that the server refuses after the step-up | LOW | Fixed (`5f8ffee2`) |
| 8 | The new owner of work moved by a removal is not told | LOW | Fixed (`a6dc8582`) |
| 9 | An own agent waits for good when no monthly cap is set | LOW | Not a defect: the agent cannot be switched on without a cap |

### 7.7 Journeys on the .NET stack

The browser journeys were ported to the edition by area. They found and fixed five more
product defects, each with a test: approving a change to a library list value answered 500
(`6d7d4b28`, and the same fix found again in `711e8de9`), changing your own language
answered 500 (`e697ae02`), adding a team without an address answered 500 (`55300c8b`), a
register read did not carry its related changes (`cab0d25d`), and confirming a triage
with no owner named the wrong field (`f046935d`). Seven journeys proved behaviour that no
scenario described; they are AUD-S10, ADM-S20, ADM-S21, ADM-S22, TEN-S18, ID-S53 and
NFR-S21.

A journey stays `test.fixme` where the edition cannot run it yet, with the cause beside it:

- PRO-S13: the journey stack has no machine principal path.
- FP-S19, COL-S2: the stand-in agent runner reports nothing, and no runner starts the
  reminder, escalation and digest jobs on demand.
- TEN-S13, FP-S20, J-13: the stand-in registers hold no second company group.
- ADM-S5: the edition's health check covers only the database and pgvector, so the
  scenario needs the edition's wording.
- REG-S9, COL-S4: attestation, waivers and following a record are built in neither
  edition.

Some journeys use up seeded state and pass only once on a stack: VOC-S2, VOC-S3, VOC-S5,
VOC-S7, VOC-S11, VOC-S15, REG-S7, REG-S22, CAS-S10, TEN-S5 and the hand-back of ADM-S21.
CI starts a fresh stack for each run, so this holds there.

### 7.8 What writing the use cases found

Writing the twenty use cases (`docs/seb/use-cases/`, ADR 0078) meant reading each step
against the code and the tests. The faults below are fixed: the coverage gate counted a
`test.fixme` as a journey and lost the `@seb` tag after a nested group, the contract did not
list the notification kind `feedback_triaged`, and three sentences of the specs and the code
no longer matched (commits `b8167e57` and `2a10d570`). The rest is open:

| Finding | Where | What it means |
|---|---|---|
| A compliance officer cannot propose a private record (INV-07, PRO-S12) | `Modules/Proposals/ProposalsModule.cs`: the route files with `isPrivate` false; only the organisation's own agent files a private record | The PRO-S12 test calls the logic directly, so it passes. A decision is needed: give the officer a route, or change the scenario |
| The organisation's own agent cannot file controls (OWN-05, REG-S17) | `Modules/Agents/Launcher.cs` accepts only `new_instrument` and `new_obligation` | UC-08.9 and UC-14.7 stay below Verified |
| A topic in the scope always reads `waiting_for_agent` (FP-S5) | `Modules/Taxonomy/FootprintLogic.cs`: the status follows only from `in_scope` | The research run's progress does not reach the scope page |
| Every sign-in creates a membership (ID-S32) | `Platform/Auth/UserDirectory.cs` | The edition line says a person with only library team roles has no membership and gets 404; the code gives them one, and the test does not check the 404 |
| The health check has no worker ping (ADM-S5) | `/health/` covers the database and pgvector | ADM-S5 needs the edition's wording; its slice is Defined |
| Search has no reranker (SRC-01, SRC-S1) | `Modules/Search/Hybrid.cs` | Known in SPEC section 15; SRC-S1 has no edition line, so UC-10.1 is held |
| The exports run with a test-only exporter (REP-S2) | `GovernanceTests.cs` registers `InventoryExporter`; the service registers only the case file's | The committee pack and the other export kinds are not built |
| A re-tag's batch is not filed (AGT-S7) | the AGT-S7 test checks only that the run opens | Known in SPEC section 15 |
| WAT-06, REG-06 and COL-03 read `kept` but are not built in .NET | the app.md rows | The edition column and SPEC section 15 need to agree |
| Retiring a team that owns open work answers 409 `open_work` without a test or a scenario | `Modules/Taxonomy/VocabularyLogic.cs` | A refusal a member meets with no proof |
| D-125, the sole approver of a scope change, has a test but no scenario | `TaxonomyTests.cs`, `FootprintSoleApproverTests` | The use case cannot name it until a scenario exists |
| Tests that prove a scenario without its ID in the name | FP-S4, FP-S6, FP-S8, FP-S9, FP-S11 to FP-S17, INV-S12, INV-S13, PRO-S10, PRO-S11, PRO-S16, PRO-S20, PRO-S21, AGT-S3, WAT-S12, ID-S15, ID-S19, ID-S21, ID-S31, ID-S38, AUD-S9, VOC-S10, TEN-S3 | Renaming the tests moves their slices to Verified and shrinks `requirements-coverage.allow`; the FP-S3 test does not prove its whole scenario |
| ID-S52 names ACC-02, which it does not exercise | `backend/apps/identity/app.md` | A wrong reference in the heading |
