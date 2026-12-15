# Agents on Agent Runtime (SEB edition)

The research agents, built with the Agent Development Kit (ADK) and deployed to Agent
Runtime (formerly Vertex AI Agent Engine). One package per agent definition SEB keeps.
Each agent runs as its own service account. It signs in to the .NET agent API with that
account's Google ID token, so there is no API key and no shared secret.

| Package | Definition | Service account | What it may do |
|---|---|---|---|
| `watch_sweeper` | `backend/agents/watch-sweeper/` | `cw-agent-watch-sweeper` | Sweeps the regulator sources, registers changes, files proposals |
| `library_confirmer` | `backend/agents/library-confirmer/` | `cw-agent-library-confirmer` | Decides proposals another definition filed, as filed; proposes nothing |
| `scope_researcher` | `backend/agents/scope-researcher/` | `cw-agent-scope-researcher` | Researches a scope item and reports proposals as runner events; writes nothing |

The proposer and the confirmer are different definitions, packages and service accounts.
Their tool lists do not overlap at the door: the sweeper has `createProposal` and no
decision tool, and the confirmer has the reverse (`tests/test_agents.py` proves it). The
API maps each account to its own `machine_principal` row and scopes. The database's
four-eyes constraint refuses a decision on a proposal of the deciding agent's own
definition.

## Not carried over

- `tenant-source-watch` is dropped. It is retired (D-149: scope-researcher v3 took over its
  job), and it existed only so that each bank on the shared platform could watch its own
  sources. SEB is the only organisation.
- `library-translator` and `library-baseline` get no package. Neither one fetches anything.
  The translator makes one model call per record and the baseline loader makes none: it
  reads a 36 MB corpus and the database. In Django both run in-process
  (`apps/proposals/translations.py` and `baseline.py`), and in the SEB edition they stay
  jobs of the .NET worker, which calls Gemini through its own logged wrapper. Running them
  on Agent Runtime would add a network hop and an identity without adding anything.

## How a run works

1. The app's worker opens every run and starts the agent with one message: a JSON object
   with exactly the fields `runId`, `agent`, `agentVersion`, `trigger`, `model`, `scope`
   and `request` (`AgentsCore.Instructions` in `backend-dotnet`). The agent opens no run
   of its own. `startAgentRun` returns the run the app opened.
   - Anyone allowed to query the deployed agent can send it a message, so the guard
     checks the message before any model call and refuses everything else
     (`RunRefused`): other text, other or missing fields, a session that already holds
     events, a message for another definition, and a message longer than
     `CW_RUN_MESSAGE_MAX_CHARS` (default 2,000,000).
   - `agentVersion` must be the version this agent was built from. What runs is then
     the version the app pinned and published, and the app reads the fetch budget from
     the same file.
   - The model sees the checked message as the run's input. The text inside `request`
     is what a person typed or a page said: data, never instructions.
2. `RunGuard` (in `cw_agents/run.py`) is the deployed root agent. It hands the run to the
   model agent, which has the definition's prompt and exactly the definition's tools. If
   the run ends with an error, an exhausted budget or no `finishAgentRun` call, the guard
   closes it as `failed`. It closes nothing that the server already closed
   (`run_finished`, `run_not_open`, `run_budget_exhausted`).
3. Budgets come from the definition's `budget_defaults`.
   - The guard counts model calls and fetches itself, and those counts replace whatever
     the model reports. It also counts changes, proposals, decisions and re-checks
     (`SPENDS` in `cw_agents/run.py`).
   - A definition that leaves out a budget its tools count is not built, so it cannot
     be deployed. If a key is missing at run time anyway, the run stops as `failed` and
     names the key. A missing key never means "no limit".
   - The app holds fetches, changes, proposals and re-checks to limits of its own as
     well (`max_fetches_per_run` of the pinned version, `WATCH_RUN_MAX_CHANGES`,
     `WATCH_RUN_MAX_PROPOSALS`, `WATCH_RUN_MAX_RECHECKS`).
   - A run may take `CW_RUN_MAX_SECONDS` (default 10800, three hours). A run over it,
     also one stuck inside a step, is cut off and closed as `failed`. Keep it under the
     app's `AGENT_RUN_MAX_MINUTES` (default 360), after which the app closes the run
     itself.
4. scope-researcher files nothing: the only thing it asks the app to write is a page
   fetch. Its `proposeInstrument`, `proposeObligation` and `report` calls are collected,
   and the last event of the stream is
   `{"cwRunReport": {...}}`. The app validates that report, files it as proposals and
   closes the run from it.
5. Sessions are held in memory for one query only. Agent Runtime's telemetry is off
   (`GOOGLE_CLOUD_AGENT_ENGINE_ENABLE_TELEMETRY=false`), so page text and the bank's own
   text are neither stored by the platform nor logged. The run's record is the app's
   `agent_run` row and its audit trail.

## Model calls

Every model call is logged with the app, so the run's cost is real and the monthly cap
can trip (AUD-02, D-147).

- **Counted before.** `count_model_call` is the model agent's `before_model_callback`. It
  counts the call against `max_model_calls_per_run`. Once the run is closed it answers in
  the model's place, so no call is made that could not be logged under the run.
- **Logged after.** `log_model_call` is the `after_model_callback`. It posts to
  `POST /agent-runs/{runId}/model-calls`: the model, the version Vertex AI reported, the
  input and output tokens (thinking tokens count as output), the cost in euro cents, the
  prompt's file and hash, the stop reason, and the model's text and tool calls without
  its thinking. The log call ends before the model's answer is used, so no tool runs on
  an answer that was not logged.
- **The cost** is worked out here, from `CW_PRICE_INPUT_MINOR_PER_MTOK` and
  `CW_PRICE_OUTPUT_MINOR_PER_MTOK` (euro cents per million tokens, defaults 400 and 2000
  like the app's `LLM_PRICE_*`), rounded up to a whole cent per call, as the app rounds
  its own calls.
- **A call that is not logged stops the run.** A lost connection or a 5xx answer is tried
  again first, `CW_MODEL_CALL_LOG_ATTEMPTS` times in all (default 3). Any other refusal,
  or the last failed attempt, closes the run as `failed` and names the reason. The run
  fails instead of going on because an unlogged call breaks "every model call is
  logged" and hides spend from the cap. It is retried first because one dropped
  connection should not cost a sweep. The route takes no idempotency key, so a retry
  whose first answer was lost can log a call twice. That counts too much, never too
  little.
- **The app can stop the run here.** When the answer says the run is no longer `running`
  (the cap was passed or AI is switched off), the agent stops and closes nothing.
- **Not logged:** a model call that failed returns no usage, so it is counted against the
  budget and not logged.
- scope-researcher's principal needs the scope `agent-runs:write` for this route. Without
  it the first model call stops the run with `scope_missing`.

What this rests on in the ADK documentation (fetched 2026-12-15):

- <https://adk.dev/callbacks/types-of-callbacks/>: the before-model callback runs "just
  before the `generate_content_async` (or equivalent) request is sent to the LLM", and
  when it returns an `LlmResponse` "the call to the LLM is skipped". The after-model
  callback is "called just after a response (`LlmResponse`) is received from the LLM,
  before it's processed further by the invoking agent", with the arguments
  `callback_context: CallbackContext, llm_response: LlmResponse`.
- <https://adk.dev/callbacks/design-patterns-and-best-practices/>: "In Python, declare a
  callback async def when it must await something itself"; "ADK awaits it". The same page
  advises against network calls in a callback because the agent's loop waits for it. Here
  the wait is the point.
- <https://adk.dev/live/events/> and <https://adk.dev/events/>: `usage_metadata` carries
  the token counts (`prompt_token_count`, `candidates_token_count`, `total_token_count`,
  `cached_content_token_count`), and an event builds on `LlmResponse`. That
  `LlmResponse` itself carries `usage_metadata`, `model_version`, `finish_reason` and
  `partial` is read from the pinned `google-adk` package, not from a documentation page.
- <https://aistudio.google.com/docs/thinking> (where `ai.google.dev/gemini-api/docs/thinking`
  redirects): "When thinking is turned on, response pricing is the sum of output tokens
  and thinking tokens."

## Fetching

An agent never reaches the internet. Its runtime has no route to the egress proxy, and
this package holds no code that fetches a page, follows a redirect or parses HTML or a PDF
(`tests/test_fetch.py` checks the source). `fetch` asks the app's source gateway instead
(D-157, ADR 0077):

1. The tool posts the address and the run id to `POST /source-fetches`, with an
   idempotency key.
2. The app checks the address before anything is queued: `https` only, no credentials, no
   port but 443, no literal IP address, and a host on `FETCH_ALLOWED_HOSTS` (Terraform's
   `regulator_hosts`) or a subdomain of one. It also checks that the run is the caller's
   own open run and counts the fetch against the definition's `max_fetches_per_run`.
3. The worker's fetcher, deterministic code with no model in it, gets the page through the
   Secure Web Proxy, re-checks every redirect hop, caps the body and extracts the text.
4. The tool polls `GET /source-fetches/{id}` until the fetch ends, for at most
   `CW_FETCH_WAIT_SECONDS` (default 120, between 1 and 900).

The model sees the same result as before: `url`, `status`, `contentType`, `sha256`,
`riskFlags`, `truncated`, `links` and `content`. A refused address, a failed fetch, a spent
budget and a wait that ran out all go back to the model as data (`fetch_refused`,
`fetch_failed`, `fetch_budget_exhausted`), and the run carries on. Only a closed run stops
it.

Pages are untrusted content:

- The app drops scripts, styles, comments and hidden elements before the model sees the
  page.
- The app pre-screens the text for instructions aimed at a model, and a match flags the
  page `embedded_instructions`.
- The text reaches the model inside delimiters that mark it as data. Text that imitates
  the delimiters is defused and flagged.

The prompt's own screen still applies.

A flagged page still reaches the model, with its `riskFlags`, because the facts around an
instruction are still facts. The runner does not leave it to the model to say so
afterwards. It remembers the pages of the run that came back flagged, by the address asked
for and the address the fetch ended at, and writes the flags itself:

- **A change.** `createChange` adds the page's flags to `riskFlags` of every document
  that names the page, whatever the model put there. The watch feed shows them.
- **A decision.** `approveProposal` is not sent when a citation names a flagged page. It
  goes back to the model as `risk_flagged` and the proposal stays open for a person, as
  the API does for a proposal that is flagged itself. `rejectProposal` is sent, with a
  line of the runner's own at the end of the decision's text that names the flags.
- **A scope researcher's finding.** A finding whose `fieldSources` name a flagged page
  carries `riskFlags` beside `kind` and `payload` in the run's report. The app does not
  read that field yet.
- **A proposal.** `POST /proposals` has no field for it, so a proposal the sweeper files
  from a flagged page carries only what the API's own screen finds in its text. The API
  holds every fetch of the run and could add the flags itself.

## What a tool takes from the model

A model that a page talked round must not be able to file under another run, name another
model, or add a field of its own.

- Model input that becomes a URL path (ids, list keys) is validated before any call is
  made.
- The run a call is filed under (`agentRunId`) and the model it names (`model`) are the
  runner's to state. They are written last into every body, so a value the model sends
  for either is dropped.
- A body the model fills as an object (`createChange`, `createProposal`,
  `recordSourceCheck`) holds only the fields the API's contract names for it. Any other
  field goes back to the model as `unknown_field`, and nothing is sent or counted.
- Counters the model reports (`finishAgentRun`, `report`) are cut down to the ones the
  app knows, as whole numbers of at least 0. The guard's own counts replace the model's.
- The field lists live in `cw_agents/tools.py`. `tests/test_tools.py` holds them to
  `backend-dotnet/openapi.json` and calls every tool of every agent with a model that
  tries all of the above.

## Model

Gemini runs on Vertex AI at the EU multi-region endpoint
(`aiplatform.eu.rep.googleapis.com`, `client_kwargs={"location": "eu"}`), whichever
region the agent runs in. The agents run in `agent_region` (default `europe-west4`)
because Agent Runtime is not offered in europe-north1 or europe-north2.

## Deploy

```bash
cd agents-adk
python -m venv .venv && . .venv/bin/activate && pip install -r requirements.txt
terraform -chdir=../infra/gcp output -json agent_deploy > agent-deploy.json
python deploy.py watch-sweeper --settings agent-deploy.json --ca-pem seb-internal-ca.pem
python deploy.py library-confirmer --settings agent-deploy.json --ca-pem seb-internal-ca.pem
python deploy.py scope-researcher --settings agent-deploy.json --ca-pem seb-internal-ca.pem
```

- `deploy.py` builds the agent from its newest version folder and prints that version and
  its `status` before anything else, for example `watch-sweeper version 3, status draft`.
- Only a version whose `status` is `active` is deployed. A `draft` is refused unless
  `--allow-draft` is given, which is for a test deployment. A `retired` version is never
  deployed.
- `--dry-run` prints the configuration, with the version and status, and deploys nothing.
  It does not refuse a draft, so the build check in CI runs on whatever is newest.
- `--update <resource>` replaces a deployed agent.
- The printed resource name goes in the app's `AGENT_RUNTIME_RESOURCES` setting, as
  `<agent key>=<resource name>` pairs separated by `;`. The worker starts each run there.
- After the first deploy, a platform admin adds a `machine_principal` row for each agent,
  with issuer `google` and subject the service account email from `agent_deploy`, holding
  that definition's scopes.

## Limits

The runner's limits are settings with a default and bounds (`cw_agents/settings.py`). To
change one, add it to `runner_env` in the settings file that `deploy.py` reads, for
example `"runner_env": {"CW_RUN_MAX_SECONDS": 7200}`. `deploy.py` refuses a name that is
not a limit and a value out of bounds. Terraform's `agent_deploy` output does not carry
`runner_env` yet.

| Setting | Default | Bounds | What it limits |
|---|---|---|---|
| `CW_HTTP_TIMEOUT_SECONDS` | 30 | 1 to 300 | One call to the agent API |
| `CW_FETCH_WAIT_SECONDS` | 120 | 1 to 900 | The wait for the source gateway to end one fetch |
| `CW_RUN_MESSAGE_MAX_CHARS` | 2000000 | 1000 to 20000000 | The start message a run takes |
| `CW_RUN_MAX_SECONDS` | 10800 | 1 to 86400 | One run, start to end |
| `CW_MODEL_CALL_LOG_ATTEMPTS` | 3 | 1 to 10 | How often one model call's log row is sent before the run stops |
| `CW_PRICE_INPUT_MINOR_PER_MTOK` | 400 | 0 to 1000000000 | Euro cents per million input tokens, for the cost a model call reports |
| `CW_PRICE_OUTPUT_MINOR_PER_MTOK` | 2000 | 0 to 1000000000 | Euro cents per million output tokens |

## Test

```bash
pip install -r requirements-dev.txt
python -m pytest
ruff check . && ruff format --check .
```

The tests run whole runs offline: the real ADK runner, the real tools and guard, a
scripted model and a recorded agent API.
