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

1. The app's worker opens the run, or the agent opens it with `POST /agent-runs` if the
   definition has `startAgentRun`. To pass a run it opened, the app sends the run id as
   the message, `{"runId": "<uuid>", ...}`.
2. `RunGuard` (in `cw_agents/run.py`) is the deployed root agent. It hands the run to the
   model agent, which has the definition's prompt and exactly the definition's tools. If
   the run ends with an error, an exhausted budget or no `finishAgentRun` call, the guard
   closes it as `failed`. It closes nothing that the server already closed
   (`run_finished`, `run_not_open`, `run_budget_exhausted`).
3. Budgets come from the definition's `budget_defaults`. The guard counts model calls and
   fetches itself, and those counts replace whatever the model reports.
4. scope-researcher calls no write operation. Its `proposeInstrument`, `proposeObligation`
   and `report` calls are collected, and the last event of the stream is
   `{"cwRunReport": {...}}`. The app validates that report, files it as proposals and
   closes the run from it.
5. Sessions are held in memory for one query only. Agent Runtime's telemetry is off
   (`GOOGLE_CLOUD_AGENT_ENGINE_ENABLE_TELEMETRY=false`), so page text and the bank's own
   text are neither stored by the platform nor logged. The run's record is the app's
   `agent_run` row and its audit trail.

## Fetching

`fetch` is the only way an agent reads the outside world:

- It accepts only `https` pages on a host in `CW_FETCH_ALLOWED_HOSTS` (Terraform's
  `regulator_hosts`), or a subdomain of one.
- It refuses addresses with credentials or a port.
- It re-checks every redirect hop.
- It caps the body size.
- It goes out only through the Secure Web Proxy. The proxy enforces the same host list
  again, for the agents' subnet.

Pages are untrusted content:

- Scripts, styles, comments and hidden elements are dropped before the model sees the
  page.
- The text is pre-screened for instructions aimed at a model, and a match flags the page
  `embedded_instructions`.
- The text reaches the model inside delimiters that mark it as data.

The prompt's own screen still applies. Model input that becomes a URL path (ids, list
keys) is validated before any call is made.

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

- `--dry-run` prints the configuration and deploys nothing.
- `--update <resource>` replaces a deployed agent.
- The printed resource name goes in the app's `AGENT_RUNTIME_RESOURCES` setting, as
  `<agent key>=<resource name>` pairs separated by `;`. The worker starts each run there.
- After the first deploy, a platform admin adds a `machine_principal` row for each agent,
  with issuer `google` and subject the service account email from `agent_deploy`, holding
  that definition's scopes.

## Test

```bash
pip install -r requirements-dev.txt
python -m pytest
ruff check . && ruff format --check .
```

The tests run whole runs offline: the real ADK runner, the real tools and guard, a
scripted model and a recorded agent API.
