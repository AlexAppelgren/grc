# Which sources the agents can read (SEB edition)

Agents never fetch from the internet (D-157, ADR 0077). The worker's fetcher is the only code that
goes out, and two developer tools run that same fetcher with no agent, no model and no database:

| Need | Command |
|---|---|
| What an agent gets for one address | `bash scripts/fetch-source-seb.sh <address> [--summary]` |
| Which registered sources are readable | `python3 scripts/check-sources-seb.py [--json] [address ...]` |

Both read `EGRESS_PROXY_URL` (else `HTTPS_PROXY`) and `FETCH_ALLOWED_HOSTS`. The check uses the
default of `regulator_hosts` in `infra/gcp/variables.tf` when no allowlist is set, which is the
allowlist a deployment gets. The reason codes are explained in
`.claude/skills/seb-source-fetch/SKILL.md` and in the contract of `GET /source-fetches/{fetchId}`.

Run the check from the network the worker leaves through before the first release and after every
change to `backend/apps/library/baseline/sources.json` or `regulator_hosts`. A site can answer one
network and refuse another, so a result from a developer's machine is an indication only.

## Result of 2026-12-15

Measured from the build container's network, not from SEB's. 46 of the 54 registered addresses gave
an agent a page with text. Eight did not:

| Source address | Outcome | Cause | What it needs |
|---|---|---|---|
| `https://eur-lex.europa.eu/oj/direct-access.html` | `failed`, `bot_challenge`, HTTP 202 | Every `eur-lex.europa.eu` address tried answered an automated client with an AWS WAF challenge (`x-amzn-waf-action: challenge`) and no page | An owner decision, see below. EUR-Lex is the most cited host in the library baseline |
| `https://www.e-tar.lt/portal/` | `failed`, `bot_challenge`, HTTP 403 | Cloudflare challenge (`cf-mitigated: challenge`) | Another address of the Lithuanian register of legal acts, or access agreed with the publisher |
| `https://www.lb.lt/` | `failed`, `bot_challenge`, HTTP 403 | Cloudflare challenge | Another address of Lietuvos bankas, or access agreed with the publisher |
| `https://www.dnb.nl/voor-de-sector/open-boek-toezicht/` | `done`, HTTP 403 | The site's edge refuses the client ("Access Denied") | Another address of De Nederlandsche Bank, or access agreed with the publisher |
| `https://www.fi.se/sv/vara-register/fffs/` | `done`, HTTP 404 | The address does not exist | The current address of Finansinspektionen's regulations (FFFS) in `sources.json` |
| `https://www.retsinformation.dk/` | `done`, HTTP 200, no text | The page builds itself in the browser | The feed or API address of Retsinformation |
| `https://www.finanstilsynet.no/nyhetsarkiv/` | `done`, HTTP 200, no text | The list builds itself in the browser | The feed address of Finanstilsynet's news |
| `https://www.riigiteataja.ee/` | `done`, HTTP 200, no text | The page builds itself in the browser | The feed or API address of Riigi Teataja |

Two readable addresses were flagged `embedded_instructions` on ordinary content, so what an agent
files from them waits for a person:

| Source address | Rule the visible text trips |
|---|---|
| `https://www.fca.org.uk/news` | `role prefix` |
| `https://www.fma.gv.at/feed/` | `hidden markup` (the feed carries HTML inside its items) |

## EU law: what was measured

- `eur-lex.europa.eu` answered every address tried with HTTP 202, the header
  `x-amzn-waf-action: challenge` and a script in place of the page: the text of a
  regulation, its ELI address, and the Official Journal's daily view. `data.europa.eu/eli/...`
  redirects to the same host.
- The Publications Office serves the same acts without a challenge. A manifestation address
  (`https://publications.europa.eu/resource/cellar/<id>.<language>.<n>/DOC_1`) answered HTTP 200
  with the act as XHTML to a plain GET.
- The stable address by CELEX number (`https://publications.europa.eu/resource/celex/<number>`)
  chooses what to send from the request headers: with `Accept: application/xhtml+xml` and an
  `Accept-Language` it redirects to the act in that language, and with `Accept: */*` it redirects
  to the act's metadata as RDF. Both redirects point at an `http://` address of the same host.

The fetcher sends `Accept: */*` and no language, and it refuses a redirect to an address that is
not https. So today an agent reads no EU act through either host. Reading EU law through the
Publications Office needs three changes to the gateway's rule, each a change to ADR 0077 for the
owner to decide: a language on the fetch request, an `Accept` header that prefers a document, and
following a redirect to `http://` on an allowed host as the same address over https. The first
step is to run the check from SEB's network, because the challenge may not meet every network.
