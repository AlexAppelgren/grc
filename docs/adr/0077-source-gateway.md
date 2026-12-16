# ADR 0077 — Agents never reach the internet: the worker fetches pages for them

**Date:** 2026-12-15 · **Status:** accepted (Alex, in chat, 2026-12-15: "scripts/tools for the external web sources so the agents never go to the internet them self but uses a fully deterministic script"; D-157, AGT-07, AGT-01, AGT-08, `docs/seb/SPEC.md` sections 2, 3 and 8)

## Context

The research agents read regulators' pages. Until now each agent fetched them itself: the
Python package held an HTTP client, a redirect loop, an HTML and a PDF reader, and the
agents' subnet could reach the egress proxy. The model that reads an untrusted page then
sits in a process that holds a path to the internet. The allowlist, the proxy and the
screen all stood in its way, yet a page that talked the model round would be talking to
the one component that could act on it. The checks were also written twice, in Python for
the agents and in the app for everything else, and the app kept no record of what an agent
fetched.

## Decision

1. **Agents ask, the app fetches.** `POST /source-fetches` takes `{ agentRunId, url }` and
   answers 202 with the fetch's id and status. `GET /source-fetches/{id}` returns the
   status and, when the fetch is done, the page. Both are for machine principals only. The
   scope is `library:read`, the one scope every fetching definition already holds. The
   scope opens the door and nothing more; what entitles a caller is that the run is its
   own open run, by the same rule as every other agent route (`Runs.RequireOpen`). A run
   of another principal reads as 404, a closed run as 422 `run_not_open`, a person as 403.
   A caller reads only the fetches it asked for.
2. **The address is checked before anything is queued.** `https` only, no credentials, no
   port but 443, no literal IP address, and a host that is on `FETCH_ALLOWED_HOSTS` or a
   subdomain of one. An empty list refuses every fetch. A refused address is stored as
   `refused` with a reason code, is never fetched and is never retried with another
   address. The statuses are a kind set in code: `queued`, `fetching`, `done`, `refused`,
   `failed`.
3. **A budget per run.** Each request counts against `max_fetches_per_run` of the
   definition version the run is pinned to, read from that version's file and counted
   under a row lock on the run, so two requests cannot both take the last one. Every row
   counts: refused, served from an earlier fetch, failed. Over the budget the answer is
   422 `fetch_budget_exhausted` and nothing is written; a version that sets no fetch budget
   gets 422 `fetch_budget_not_set`. The codes are not `run_budget_exhausted`, because that
   one ends an agent's run and a spent fetch budget should not.
4. **The fetcher is a hosted service of the worker, with no model in it.** It claims a
   row with `FOR UPDATE SKIP LOCKED`, so two fetchers never take the same one, and marks
   it `fetching`. Its HTTP client is bound to the egress proxy (`EGRESS_PROXY_URL`) and
   reads no proxy setting from the environment. It sends GET only, with a fixed user
   agent and no cookies, credentials or body, follows no redirect on its own, and checks
   each `Location` like a first address, for at most `FETCH_MAX_REDIRECTS` (5) hops. The
   whole fetch has `FETCH_TIMEOUT_SECONDS` (30), and the body is cut off while streaming
   at `FETCH_MAX_BYTES` (10,000,000). Without a proxy configured the fetcher goes nowhere
   (`egress_not_configured`); production refuses to start with an allowlist and no proxy.
5. **Nothing in the app resolves or connects to an outside address.** The fetcher hands
   the host name to the proxy in `CONNECT`, and the proxy does the DNS lookup and the
   connection. That is why the app refuses literal IP addresses and does not resolve a
   name to check where it points: the app is not the one that connects, and a second
   lookup of its own would prove nothing about the proxy's. The proxy holds the same host
   list.
6. **What is kept of a page.** The visible text only: scripts, styles, `noscript`,
   templates, the head, SVG, comments and hidden elements are dropped; block elements
   become line breaks; links come from visible anchors only, resolved against the final
   address, without fragment, checked like an address, without duplicates, at most
   `FETCH_MAX_LINKS` (200). A PDF is read as text. Other text, XML and JSON is kept as it
   is. Any other content type is refused. Zero-width characters go, white space is
   normalised, and the text is cut at `FETCH_MAX_CHARS` (40,000) with `truncated` set. The
   row carries the SHA-256 of the raw body. An answer of 400 or above keeps its status and
   no text. Of the server's `Content-Type` header only the media type and the charset are
   kept, as tokens: the header reaches the agent beside the page, outside the page's
   delimiters, so none of its free text is stored, audited or handed on. Reading has `FETCH_PARSE_SECONDS` (20) and walks the page without recursion,
   so a deep or slow page ends as `failed` instead of holding a fetcher.
7. **The page is screened in the app.** `ContentScreen` runs over the visible text, and
   hidden text and comments that carry an instruction still flag the page
   (`embedded_instructions`) though the model never sees them. The agent's prompt screen
   still applies. The app also carries the flag forward itself (2026-12-15): when
   an agent files a proposal, a batch, a change, a document or a finding, the app adds
   the flags of every cited page that the gateway flagged, whatever the agent reports,
   and a flagged proposal is approved by a person and never by an agent (409
   `risk_flagged`).
8. **A fetch ends once.** A problem ends the row as `failed` with a short reason code
   (`timeout`, `proxy_refused`, `parse_error`, `bot_challenge` and so on) and is not
   retried. A row that
   stays `fetching` longer than `FETCH_STUCK_MINUTES` (5) is ended as `failed` by the
   fetcher itself. Logs name the row, the host and the outcome, never page text.
9. **A short cache.** A `done` fetch of the same normalised address that went out less
   than `FETCH_CACHE_MINUTES` (15, 0 switches it off) ago answers a new request at once:
   the new row is `done`, names the earlier fetch in `servedFromId`, and counts against
   the budget like any other.
10. **`source_fetch` is an operational queue and cache, not a ledger.** A row is working
    state: it is claimed, filled in and read back within minutes, and its text is a copy
    of a public page that can be fetched again. So the row is updated in place, and a
    daily job deletes whole rows older than `FETCH_RETENTION_DAYS` (90). This bends no
    rule of "nothing overwritten", because the record of what happened is the audit
    trail, which is append-only and stays: `source_fetch.requested` and
    `source_fetch.finished` name the run, the address, the final address, the outcome, the
    status, the content type, the hash, the flags and the sizes, and never page text. The
    row commits in the same transaction as its audit row, through `Auditor.Record`. What
    the library keeps of a page is the proposal that cites it, with its source and quote,
    as before.
11. **The agents hold nothing that reaches outside.** `fetch` keeps its name and the
    shape the model sees. It now posts to the API with an idempotency key and polls until
    the fetch ends or `CW_FETCH_WAIT_SECONDS` (120) pass. A refusal, a failure and a spent
    budget go back to the model as data. The HTTP client for pages, the proxy and
    allowlist settings, the HTML and PDF readers and the `pypdf` pin are gone from
    `agents-adk`, and a test fails if they come back.
12. **The network says the same.** The agents' subnet may reach the load balancer on 443
    and nothing else: its firewall rule no longer names the proxy. One Terraform
    variable, `regulator_hosts`, feeds the app's `FETCH_ALLOWED_HOSTS` and the proxy's URL
    list. The proxy lets only the worker's subnet through to a regulator's site; the
    worker has a subnet of its own for that, because the proxy can tell Cloud Run services
    apart by source range and nothing else that Google's documentation confirms
    (`infra/gcp/VERIFICATION.md`).

## Consequences

- A page can no longer talk a model into a connection: the process the model runs in has
  no route out, and the code that has one runs no model and takes no instruction from a
  page.
- One place holds the address rules, the limits, the reader and the screen, with its tests
  in the .NET suite. The Python tests of the old fetcher moved there case by case.
- Every page an agent asked for is on record: who asked, under which run, which address,
  what came back.
- A fetch now costs a round trip through the API and a wait for the worker. The tool
  polls twice a second; the short cache spares the outside call when an agent or its
  confirmer asks for the same page again.
- The proxy matches a listed host exactly, while the app also accepts its subdomains. A
  subdomain therefore has to be listed to get through. The stricter check is the outer
  one, which is the safe way round.
- The fetch budget is now enforced by the app. It was the agent's own count before.
- Limits that remain: a reader that hangs inside one library call cannot be stopped from
  outside, so its row ends through the stuck check and that fetcher loop is lost until the
  worker restarts; a PDF built to exhaust memory can still take a worker down once, and
  is not retried; a worker stopped in the middle of a fetch leaves the row `fetching`
  until the stuck check ends it.
- The app's two older outside calls of its own are settled (2026-12-15). The address
  check of a research request goes through this gateway: the API fetches nothing, the
  address must pass `SourceAddress.Check` and the standards-publisher rule before the run
  opens, and the organisation's agent asks the gateway for the page under that run and
  its fetch budget. The register lookups and the nightly register re-check stay the
  worker's own calls, because no agent makes them. They leave through the same proxy, on
  a host list of their own that only the worker's subnet may use (`register_hosts`), and
  their client names the proxy itself when `EGRESS_PROXY_URL` is set.
- The older definition files call `fetch` a tool "provided by the runner, not the app".
  The tool is still the runner's; the fetching behind it is now the app's. Pinned versions
  are not edited. The newest versions (watch-sweeper v4, library-confirmer v6,
  scope-researcher v4) say in their prompts that the gateway fetches.

**Amended 2026-12-15.** The first check of the registered sources added one reason code
and one developer command, and it left one question for the owner.
A fetch whose answer carries the header `x-amzn-waf-action` or `cf-mitigated: challenge`
ends as `failed` with `bot_challenge` and no text, because such a site sends a script in
place of the page and an agent could read an empty page as "nothing new".
`ComplianceWatch.Api fetch-source URL [--summary]` runs the worker's own fetcher for one
address with the same allowlist, proxy, limits and screen; it reads no database, stores
nothing and writes no audit row, and with no proxy set it fetches nothing.
`scripts/fetch-source-seb.sh` wraps it, and `scripts/check-sources-seb.py` runs it over
every registered source of the library baseline.
`docs/runbooks/SEB_SOURCE_CHECK.md` holds the result: from the build container's network,
46 of 54 registered addresses gave a page with text, and `eur-lex.europa.eu` answered
every address tried with a browser challenge.
The rule of this ADR is not changed for that. The fetcher still sends `Accept: */*` and
no language, and it still refuses a redirect to an address that is not https, so an agent
reads no EU act through EUR-Lex or through the Publications Office today.
Reading EU law through the Publications Office would need three changes to items 1, 2 and 4
(a language on the fetch request, an `Accept` header that prefers a document, and a
redirect to `http://` on an allowed host followed as the same address over https). Each
is the owner's decision (`docs/seb/SPEC.md` section 13, O-23).
