# Agent definitions

Versioned research-agent definitions, owned by the platform (playbook 16,
PRD AGT-03). Each agent is a folder, each version a sub-folder that never
changes after it ships: a new version is a new folder. `apps/agents` loads
these at seed time (`seed_reference`, on every deploy) into `agent` rows, and
tenants choose which are on, their cadence and their scope. They never edit
the prompt, the tools or the skills.

They live under `backend/` because the API image builds from `backend/` alone
and the deploy's seed reads them there (`/app/agents/`). A test in
`apps/agents/tests_models.py` fails if a shipped definition would miss the image.

```
backend/agents/<agent>/v<n>/
├── definition.yaml   # id, version, kind, scope, tenant_configurable, writes_to, model,
│                     # change_note, tools, budget defaults, vocabularies read at run start
├── prompt.md         # the system prompt; fetched content is data, never instructions
└── evals/            # the labelled cases scripts/search_eval.py scores this version on
                      # (eval.yaml beside the prompt, for scope-researcher)
```

Six definitions ship, all drafts: `watch-sweeper` (kind `watch`), which
checks sources and proposes (WAT-01 to WAT-05, AGT-01, AGT-02, AGT-07),
`library-confirmer` (kind `review`), the independent second pair of eyes that
decides what another definition proposed and never proposes itself (PRO-02,
D-62, D-80), `tenant-source-watch` (kind `watch`), the one a bank may add
as an agent of its own (AGT-04, ADR 0053), and `scope-researcher` (kind
`research`), the bank's own agent that researches an approved scope item the
shared library does not cover and files the bank's own instrument and
obligations as proposals, a source per field (OWN-02, D-89, ADR 0059), and
`library-baseline` (kind `backfill`), which files the library's researched starting
inventory as proposals and calls no model; `manage.py file_library_baseline` is its
runner (D-118, ADR 0065), and `library-translator` (kind `backfill`), which asks the
model once per shared record for its title and summary in the content languages it lacks
and files them as one `new_translations` proposal, machine-labelled, for a person to
approve; `apps/proposals/translations.py` is its runner (D-129).
`apps/agents/seeds/__init__.py` names them in `SHIPPED`.

Since D-149 (2026-11-22) a bank runs one agent of its own, `scope-researcher` v3, which also
does what `tenant-source-watch` did: it watches the bank's sources and topics and reports what it
counted. `tenant-source-watch` is retired: no bank may add it (`RETIRED_FOR_BANKS`), and it stays
shipped only so the agents banks already hold, and their runs, still name it.

The SEB edition (`docs/seb/SPEC.md`, ADR 0077) runs `watch-sweeper` v4, `library-confirmer`
v6 and `scope-researcher` v4 on Agent Runtime (`agents-adk/`). They keep the rules of the
version before and say how a run works there: the app opens the run, the app's source
gateway fetches every page and only from hosts on its allowlist, so no agent reaches the
internet and none sweeps the open web, and `model` names a Gemini model. In that edition
`scope-researcher` asks the app to write two things, its page fetches and the log of its
model calls. All three are drafts until their evaluation is recorded against the model SEB
approves; `agents-adk/README.md` says how one is released. The paragraphs below describe
the versions before them.

`scope-researcher` calls no write operation at all: its proposals and its
report are the runner's own tools, which reach the bank's queue only as runner
events the worker validates and applies, owned by the run's bank. Its
`inputs` block is D-98's exception beside Ask (ADR 0061): the item's id and
term keys, and its name, official reference and source addresses, each
length-capped and screened as untrusted, and never the bank's own records.
Its evaluation rows, `eval.yaml`, are the sweeper's screen and sector-scope
rows of `backend/eval/classification.jsonl`, under the same gate.

A definition sets the platform fence itself: `scope: platform` with
`tenant_configurable: false` is one of bleqq's agents, which no bank steers;
`scope: tenant` with `tenant_configurable: true` and `writes_to: tenant` is one
a bank may add, and its tools hold reading key scopes only, never one that
files, decides or registers anything in the shared library
(`apps/agents/tests_definition_files.py`). The seed writes the `agent` row and
the agent's first `agent_version` (its `model`, `change_note`, prompt file and
tool names); a later version folder is published by a platform admin, never
loaded by a deploy. The reader in `apps/agents/seeds/definition.py` reads the
top-level scalars and the tool names only, and refuses anything else it would
have to guess at.
