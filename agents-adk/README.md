# Agents on Agent Runtime (SEB edition)

The research agents, built with the Agent Development Kit (ADK) and deployed to Agent
Runtime (formerly Vertex AI Agent Engine). One package per agent definition SEB keeps.
Each agent runs as its own service account. It signs in to the .NET agent API with that
account's Google ID token, so there is no API key and no shared secret.

| Package | Definition | Service account | What it may do |
|---|---|---|---|
| `watch_sweeper` | `backend/agents/watch-sweeper/` | `cw-agent-watch-sweeper` | Sweeps the regulator sources, registers changes, files proposals |
| `library_confirmer` | `backend/agents/library-confirmer/` | `cw-agent-library-confirmer` | Decides proposals another definition filed, as filed; proposes nothing |
| `scope_researcher` | `backend/agents/scope-researcher/` | `cw-agent-scope-researcher` | Researches a scope item and reports proposals as runner events; files nothing itself |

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
4. scope-researcher files nothing: the only things it asks the app to write are its page
   fetches and the log of its model calls. Its `proposeInstrument`, `proposeObligation`
   and `report` calls are collected, and the last event of the stream is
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
  connection should not cost a sweep.
- **One key per call.** Each model call's log row is sent with an `Idempotency-Key` made
  for that call, the same on every attempt. The app answers a retry whose first answer
  was lost with the row it already wrote, so a call is never logged or counted twice.
- **The app can stop the run here.** When the answer says the run is no longer `running`
  (the cap was passed or AI is switched off), the agent stops and closes nothing.
- **A call that failed is logged too.** `log_failed_model_call` is the
  `on_model_error_callback`. It posts the same row with `failed: true` and no output or
  stop reason, before the error closes the run as `failed` and before anything asks the
  model again. A call the run's time cut off is logged the same way. A failed call
  returns no usage and a call that was sent is never logged as free, so its input is
  taken to be the instruction and the turns it sent at four characters a token, its
  output 0. Nothing of the error is sent. When the app does not take that row the run
  stops for that reason, like any other call that was not logged.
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
- The model-error callback is read from the pinned `google-adk` 2.16.1 package as well
  (`LlmAgent.on_model_error_callback` and `flows/llm_flows/core/_finalizer.py`, read
  2026-12-15), not from a documentation page: it is called with
  `callback_context, llm_request, error` when the model call raises, the error is raised
  again when it returns nothing, and it is also called with an `asyncio.CancelledError`
  when a call in flight is cancelled.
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
- The text reaches the model inside delimiters that mark it as data. The delimiters open
  and close with three angle brackets, so the tool cuts every run of three or more `<` or
  `>` to one, in the text, in each link and in the address the fetch ended at. A page can
  then neither write the delimiters nor build them from a longer run. A page that held
  such a run is flagged `embedded_instructions`.
- `contentType` is the media type of the answer's Content-Type header and nothing else
  (`text/html`, not `text/html; charset=utf-8`), or empty when the header does not start
  with one. The rest of the header is the server's own text and does not reach the model.
- The tool's description tells the model that the links and the address are the page's
  own: addresses it may fetch, never instructions.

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
  carries `riskFlags` beside `kind` and `payload` in the run's report. The app stores them
  on the proposal it files from the finding.
- **A proposal.** `POST /proposals` has no field for it and needs none.

The app does not rest on any of this. It holds every fetch of the run, and when a
proposal, a batch, a change or a finding names a page the gateway flagged for that run,
the app adds the flags itself, whatever the runner sent. A flagged proposal is decided by
a person: an agent's approval answers 409 `risk_flagged`.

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
python -m venv .venv && . .venv/bin/activate && pip install --require-hashes -r requirements-lock.txt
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
- A deploy is made from a commit, never from a working tree. `deploy.py` asks git, and
  refuses while any file under `agents-adk/` or `backend/agents/` differs from the commit
  that is checked out, a file git does not track included (`agent-deploy.json` and `*.pem`
  are ignored by git and do not count). A definition folder outside `backend/agents/` of
  this repository is refused too; `--dry-run` still builds one. The deployed agent carries
  the labels `app`, `agent`, `definition` and `commit`, the last one the whole commit id,
  so `gcloud` or the console shows which commit an agent runs.
- `deploy.py` does not check that the commit passed the edition's checks. Deploy from a
  commit whose run of the workflow "SEB edition" is green.
- The agent is deployed with every package of `requirements-lock.txt` at its pinned
  version, so the platform's installer chooses nothing. The lock's hashes are not passed
  on: see "Requirements and locks".
- The printed resource name goes in the app's `AGENT_RUNTIME_RESOURCES` setting, as
  `<agent key>=<resource name>` pairs separated by `;`. The worker starts each run there.
- "Releasing an agent" below has every step from a draft to a run, in order.

## Releasing an agent

Every definition is a draft today, so no agent runs on a schedule and `deploy.py` deploys
none without `--allow-draft`. This is the way from a draft to an agent that runs. Each
step names the code that enforces it. A step marked **SEB decides** needs a decision
nobody has taken yet.

1. **Record the evaluation against the approved Gemini model.**
   - What exists: the labelled texts (`backend/eval/classification.jsonl`), each
     definition's rows (`evals/cases.jsonl`, `eval.yaml`), and the gate
     `backend/scripts/search_eval.py`. The gate scores a classifier named with
     `--classifier module:Class`, and `--record` writes the result to
     `backend/eval/baseline.json`. It refuses to record the mock. It fails for a
     definition that says `status: active` while the classification baseline is not
     recorded, and for one whose `evals:` block names nothing that measures it
     (`released_without_evaluation`).
   - What is missing: `baseline.json` says `recorded: false`. The one classifier
     (`apps.agents.eval:Classifier`) calls the model of the shared platform's stack, not
     Gemini. A classifier that asks the approved Gemini model on the EU endpoint with the
     newest sweeper prompt has to be written before a baseline can be recorded.
     library-confirmer has no labelled case at all (`evals/README.md` in its folder).
     The gate runs in `ci.yml` and not in the SEB edition's `dotnet.yml`.
   - **SEB decides:** which Gemini model is approved (O-03 in `docs/TODO_FOR_alex.md`),
     how far each score may fall (`backend/eval/tolerance.json`), and who accepts the
     recorded numbers.
2. **Add a new version folder that says `status: active`.** A version folder never changes
   after it ships (`backend/agents/README.md`), so the release is a new folder: a copy of
   the evaluated draft with the next `version`, `status: active`, a `change_note`, and on
   the `model` line the model it was evaluated on. A changed prompt is a new evaluation.
3. **Publish every version up to it, in order, in the app.**
   `POST /agent-definitions/{agentKey}/versions` with `versionNo` and `changeNote`, by a
   person holding `agent_definitions.manage`, after a step-up (`DefinitionsLogic.Publish`).
   - Only the next number is taken (`version_not_next`). The seed publishes watch-sweeper
     1, library-confirmer 2 and scope-researcher 3, so the versions between those and the
     release are published first, one by one.
   - Publishing a version sets the agent's switch from that file's `status`. A draft
     switches the agent off and the active one switches it on. The schedule starts runs
     of active agents only (`Jobs.cs`).
   - The build must ship the folder: the image carries `backend/agents/`.
4. **Deploy that version.** `python deploy.py <agent> --settings agent-deploy.json` builds
   from the newest folder, prints its version and status, and deploys it because it is
   active. `--update <resource>` replaces an agent that is already deployed.
   - The deployed agent and the app must be on the same version. The app pins a run to
     the newest published version and sends that number. The agent refuses a start
     message for any other version, before a model call (`run_of_start`). So publish and
     deploy together: between the two, every run of that agent fails.
   - The `model` in the settings file is the model the agent calls (`agent_model` in
     Terraform). The app records `GEMINI_MODEL` on the run. Keep the two the same, and
     the same as the model of the evaluation.
5. **Put the resource name in `AGENT_RUNTIME_RESOURCES`.** The app reads it as
   `key=resource` pairs separated by `;` (`AgentsSettings`). A run of an agent that has
   no entry fails as not started. In `infra/gcp` the variable `agent_runtime_resources`
   sets it (agent key => resource name), and the plan refuses a key that is not an agent
   or a resource outside `agent_region`. `settings_overrides` cannot carry it.
6. **Register the agent's principal.** `POST /agent-principals` with the definition's id,
   a name, issuer `google`, the service account email from `agent_deploy` as subject, and
   the scopes, by a person holding `agents.manage`, after a step-up
   (`PrincipalsLogic.RegisterForAgent`). No secret is created.
   - The scopes are the ones the definition's tools name. watch-sweeper:
     `agent-runs:write`, `library:read`, `search:read`, `sources:write`, `changes:write`,
     `proposals:write`. library-confirmer: `agent-runs:write`, `library:read`,
     `proposals:review`. scope-researcher: `library:read`, `search:read`, and
     `agent-runs:write` for the log of its model calls.
   - A review agent is refused a filing scope and every other agent
     `proposals:review` (`scope_not_for_kind`).
   - An agent that is switched off takes no principal unless its current version is a
     draft (`agent_inactive`), so this step also works before the release.
   - **SEB decides:** whether scope-researcher's account may hold `agent-runs:write`.
     The route that logs a model call asks for it. With that scope the account could also
     close its own run through the API, which no tool of the agent does.

Not checked anywhere, so a person checks it: that the model deployed is the model
evaluated, and that the folder deployed is the folder published.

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

## Requirements and locks

`requirements.txt` names the packages the agents import, each at an exact version.
`requirements-dev.txt` adds the test runner and the linter. Neither one is installed
directly. Each has a lock, compiled by uv, that pins every package the named ones bring
in and carries the SHA-256 hashes of each package's files:

| File | Compiled from | Used by |
|---|---|---|
| `requirements-lock.txt` | `requirements.txt` | `deploy.py` (the deployed agent's packages), an environment that only deploys |
| `requirements-dev-lock.txt` | `requirements-dev.txt`, held to the lock above | CI and `scripts/prepush-seb.sh`, which install it with `pip install --require-hashes` |

After any change to a requirements file, compile both again, with uv 0.13.15
(`pip install uv==0.13.15`), from `agents-adk/`:

```bash
uv pip compile --universal --python-version 3.12 --generate-hashes requirements.txt -o requirements-lock.txt
uv pip compile --universal --python-version 3.12 --generate-hashes -c requirements-lock.txt requirements-dev.txt -o requirements-dev-lock.txt
```

- `tests/test_deploy.py` fails while a pin in a requirements file is not the lock's pin,
  while the two locks disagree, or while a locked package has no hash. A pull request
  that moves a pin without compiling the locks again, one opened by a dependency bot
  included, fails that test.
- osv-scanner reads both locks in CI, so an advisory on a package that only another
  package brings in is seen.
- With `--require-hashes`, pip installs a file only when its hash is one the lock lists,
  and refuses a lock in which any package has none.
- Agent Runtime installs the deployed agent's packages itself, from the pinned list
  `deploy.py` sends. That install checks no hash: the platform's SDK may add a line of
  its own to the list, and pip refuses a list in which only some lines carry a hash. The
  versions are fixed; the files are whatever the package index serves for them at that
  moment.

## Test

```bash
pip install --require-hashes -r requirements-dev-lock.txt
python -m pytest
ruff check . && ruff format --check .
```

The tests run whole runs offline: the real ADK runner, the real tools and guard, a
scripted model and a recorded agent API.
