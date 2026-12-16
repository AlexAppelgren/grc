# Use-case model of Compliance Watch, SEB edition

This folder describes Compliance Watch as use cases, in the form of *Use-Case 3.0: The Guide
to Succeeding with Use Cases, Refreshed* (Ivar Jacobson, Ian Spence and Keith de Mendonca,
Ivar Jacobson International, May 2024) (ADR 0078, D-158). It adds a view of the product to
the specs and replaces none of them. The requirements stay in the `app.md` files and the PRD,
and the Gherkin scenarios stay the test cases. A use case shows how the requirements join up
into a path to a goal, and each step names the requirements it serves.

## How to read and write a use case

The guide's terms are used with the guide's meaning:

- **System of interest:** Compliance Watch as SEB runs it: the web app, the API, the worker
  and the agents on Agent Runtime. Entra ID, Gemini on Vertex AI, the regulators' sites and
  the public registers are outside it.
- **Actor:** a role that a person or another system plays. The primary actor starts the use
  case for a goal. A supporting actor is called on by the system.
- **Use case:** all the ways of using the system to reach one goal of the primary actor.
- **Basic flow:** the normal path to the goal. **Alternative flow:** a special case, an
  option or an error, written relative to a step of the basic flow.
- **Use-case slice:** one or more paths through the use case that give clear value. A slice
  starts at the start of the use case, ends at its end, and is complete only with its test
  cases.
- **Test case:** a Gherkin scenario of an `app.md`, named by its ID. Its .NET test and its
  `@seb` journey are its automated form.

Each use case is a file `UC-<nn>-<name>.md` with these parts, in this order:

1. The heading `# UC-<nn> — <name>`. The name is the goal, said from the primary actor's
   side, and the same as in the table below.
2. A table with the primary actor, the supporting actors (or "none"), the goal, the state of
   the use case and the narrative level. Each actor is in the actor table below.
3. `## Basic flow`: the sentence "The use case starts when ...", the numbered steps, and the
   sentence "The use case ends when ...".
4. `## Alternative flows`: each flow under `### A<n> — <name> (at step <n>)`, its numbered
   steps, and then "The flow rejoins at step <n>." or "The use case ends.". A use case can
   have no alternative flow.
5. `## Slices`: one table row per slice: its ID `UC-<nn>.<m>` and name, the flows it runs
   through (`Basic`, `A1` and so on), its test cases (scenario IDs) and its state.

Each step is one line. It says who does what, in the present tense, and ends with the
requirements it serves in square brackets: `[FBK-01, FBK-04]`. Every step names at least
one requirement. A step names a requirement only when the step does what the requirement
asks, not when it only touches the same screen.

The states are the guide's. A use case is at Goal Established, Flow Structure Understood,
Basic Flow Enabled, Sufficient Flows Fulfilled or All Flows Fulfilled. A slice is
Identified, Defined, Analyzed, Prepared, Implemented or Verified. In this edition a slice is
Verified only when a .NET test or a `@seb` journey proves each of its test cases, and
Implemented when the code is built but a test case has no such proof yet. A test that passes
but does not prove the whole scenario does not make a slice Verified: a sentence under the
slice table then says why the slice is held. The narrative level
is the guide's too: Briefly Described, Bulleted Outline, Essential Outline or Fully Described.
This edition writes Essential Outline, which says for each step whether the actor or the
system acts.

`python3 backend-dotnet/scripts/use_cases_seb.py` checks every rule that a script can check:
that each step names a requirement that applies in the edition, that each flow branches from
and rejoins at a step the basic flow has, that each slice names its test cases and that a
Verified slice is proven, and that every applying requirement and every applying scenario is
in a use case or in the supporting information below. It runs in `scripts/prepush-seb.sh`
and in the workflow "SEB edition". When a requirement or a scenario changes, change the use
cases in the same commit.

## Actors

| Actor | Kind | Who or what |
|---|---|---|
| Member | Primary | Any person who signs in with a role of the app: every role below includes it |
| Reader | Primary | A member who reads the library, the watch feed, the register, cases and reports |
| Compliance officer | Primary | Triages changes, works cases, keeps the register and the regulatory scope, proposes library changes |
| Owner | Primary | Owns cases, actions and register entries and works them |
| Contributor | Primary | Adds input, actions and evidence to work that someone else owns |
| Approver | Primary | The second person who approves a scope change, a sign-off or a private record, with a fresh sign-in |
| Auditor | Primary | Reads the audit trail, the AI log and the exports |
| Administrator | Primary | Runs the organisation: members, roles, teams, departments, lists, agents, integrations and feedback |
| Security administrator | Primary | Holds `security.manage`: session policy and the security log |
| Library editor | Primary | A person of SEB's library team who reviews proposals into the shared library |
| Platform administrator | Primary | Runs the platform side: agent definitions, system health and the console |
| Research agent | Primary | The `watch_sweeper` agent: reads the regulators' sources, registers changes and files proposals |
| Confirming agent | Primary | The `library_confirmer` agent: decides proposals another agent definition filed |
| Own agent | Primary | The `scope_researcher` agent: researches a scope item the library does not cover and reports what it found |
| Coding agent | Primary | A tool of SEB's that asks what applies to a product through an agent access entry |
| Integration | Primary | Another SEB system that calls the API with an Entra ID application token |
| Schedule | Primary | Time: the worker's scheduled jobs, which start reminders, escalations, digests, sweeps and purges |
| Entra ID | Supporting | Signs people in, gives their app roles, and confirms a step-up under the authentication context |
| Gemini | Supporting | The models on Vertex AI in the EU endpoint: drafts, summaries, translations, embeddings and the agents' reasoning |
| Regulator source | Supporting | A regulator's or a legislator's site, read only by the worker's fetcher through the source gateway |
| Public register | Supporting | A company register or GLEIF, read through the source gateway |
| Mail relay | Supporting | SEB's mail relay, which carries notices and digests |
| Virus scanner | Supporting | The ClamAV sidecar of the worker, which checks every uploaded file |

## Use cases

| Use case | Name | Primary actor | Goal |
|---|---|---|---|
| [UC-01](UC-01-sign-in-and-keep-a-session.md) | Sign in and keep a session | Member | Reach the work their roles allow, and only that, without a password |
| [UC-02](UC-02-run-the-organisation.md) | Run the organisation | Administrator | Keep the members, roles, teams, departments and legal entities true |
| [UC-03](UC-03-change-the-regulatory-scope.md) | Change the regulatory scope | Compliance officer | Make the markets, licences and scope items the bank is under match reality, with a second person's approval |
| [UC-04](UC-04-watch-the-regulators.md) | Watch the regulators | Research agent | Find each new regulatory change at its source and register it with its facts |
| [UC-05](UC-05-keep-the-library-true.md) | Keep the library true | Confirming agent | Let only proposals that a second, independent principal approved into the shared library |
| [UC-06](UC-06-triage-a-regulatory-change.md) | Triage a regulatory change | Compliance officer | Decide what a new change means for the bank and who owns the response |
| [UC-07](UC-07-work-a-case-to-sign-off.md) | Work a case to sign-off | Owner | Close the response to a change with assessed impact, completed actions, clean evidence and a second person's sign-off |
| [UC-08](UC-08-decide-what-applies-and-whether-we-comply.md) | Decide what applies and whether we comply | Compliance officer | Hold, per legal entity, whether each obligation applies and whether the bank complies, with reasons |
| [UC-09](UC-09-read-the-obligations-inventory.md) | Read the obligations inventory | Reader | Know what each obligation says, which version holds on a date, and what changed |
| [UC-10](UC-10-search-and-ask.md) | Search and ask | Member | Find the right record and get a cited answer to a question |
| [UC-11](UC-11-start-the-day.md) | Start the day | Member | See what needs them today and what is coming |
| [UC-12](UC-12-work-together.md) | Work together | Contributor | Bring the right people into a record and keep them told |
| [UC-13](UC-13-keep-the-lists-without-a-deploy.md) | Keep the lists without a deploy | Administrator | Change the types, statuses, tags and other lists the screens offer, without a release |
| [UC-14](UC-14-research-our-own-regulations.md) | Research our own regulations | Compliance officer | Bring a regulation the shared library does not cover into the bank's own records |
| [UC-15](UC-15-let-a-coding-agent-ask-what-applies.md) | Let a coding agent ask what applies | Coding agent | Learn, for a product, which obligations apply and how the bank reads them |
| [UC-16](UC-16-run-and-govern-the-agents.md) | Run and govern the agents | Administrator | Run the agents within their scopes and caps, and see what each run did |
| [UC-17](UC-17-report-and-export.md) | Report and export | Auditor | Take the bank's compliance position out as a report or a file |
| [UC-18](UC-18-bring-data-in-and-connect-systems.md) | Bring data in and connect systems | Administrator | Load existing work and connect SEB's other systems |
| [UC-19](UC-19-oversee-and-audit.md) | Oversee and audit | Auditor | Prove who did what and when, and see that the service is healthy |
| [UC-20](UC-20-send-feedback-and-act-on-it.md) | Send feedback and act on it | Member | Tell the product team about an idea, an improvement or a fault, and hear what they decided |

## Supporting information

The guide puts here the requirements that do not belong to one use case, such as the
quality attributes that hold for all of them. Each row names a requirement or a scenario
and why no single use case holds it. The gate refuses a row whose ID a use case already
covers.

| ID | Why it is here |
|---|---|
| NFR-01 | Every route has a permission, a scope or a named reason to be open, and the guard on the database role holds at boot. This is true of every route of every use case |
| NFR-S2 | The boot guard on the database role holds for the whole service before a use case starts |
| NFR-S13 | The check that every route has a gate covers the routes of all use cases |
| NFR-S16 | One problem shape and an empty 200 hold for every refusal and every list in every use case |
| NFR-02 | The performance budgets hold for every screen and route of every use case |
| NFR-S6 | Server-Timing and the API budget hold on every response |
| NFR-S7 | The screen budget holds for every destination of every use case |
| NFR-03 | The design, the six pill tones, both themes and WCAG AA hold on every screen |
| NFR-S8 | The pill gallery is a design check and not a path to a goal |
| NFR-S9 | Contrast holds on every screen and pill of every use case |
| NFR-S10 | No person chooses a tone and no API field holds a phrase, on every list and write |
| NFR-S20 | The plain-text and HTML form holds for every mail the service sends, whichever use case sends it |
| NFR-04 | Hosting in SEB's project, the boot guards, the logs and the content security policy hold for the whole service |
| NFR-S11 | The guard on the environment's name acts at boot, before a use case starts |
| NFR-S12 | The configuration guards act at boot, before a use case starts |
| NFR-S14 | `/health/` is the platform's probe, and no actor of a use case reads it |
| NFR-S15 | No content and no personal data beyond a name and an id reach a log, in every use case |
| NFR-S21 | A script nonce for each page holds on every page |
| I18N-S1 | Languages and jurisdictions are rows: a rule of the data model for every record |
| I18N-S2 | Translation rows with their fallback hold for every read of content in every use case |
| SRC-05 | A release gate on the quality of search and classification, in the console and in CI. No actor's flow goes through it |
| SRC-S8 | It proves that release gate, which no flow goes through |
| SRC-S9 | The time budgets and the rate limit of search and Ask hold for every search and every question |
| HOM-S12 | The time budget and the fixed number of queries of My work hold for every read of it |
