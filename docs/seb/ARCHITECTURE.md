# Compliance Watch, SEB edition: architecture

The spec is `docs/seb/SPEC.md`. A drawn version of the deployment diagram is `docs/seb/site/index.html`; an editable one is `docs/seb/architecture.excalidraw` (open it at excalidraw.com or in an Excalidraw editor), with a preview in `docs/seb/architecture.png`. Those three drawings predate the source gateway (D-157) and still show the agents fetching through the egress allowlist; the diagrams in this file are the current ones. This file shows the parts and how they talk, in four
diagrams: the system in its context, the deployment on Google Cloud, the identity
flows, and the agents' path from a regulator's page to an approved library record.

## 1. System context

```mermaid
flowchart LR
  subgraph SEB["SEB"]
    people["SEB people\ncompliance, library team, admins"]
    tools["SEB tools and own agents\n(agent access, MCP)"]
    entra["Entra ID\nsign-in, app roles,\nConditional Access"]
    smtp["SMTP relay"]
    siem["SEB SIEM"]
  end
  subgraph GCP["SEB's Google Cloud project (EU)"]
    cw["Compliance Watch\nweb, api, worker"]
    agents["Research agents\nAgent Runtime"]
    vertex["Vertex AI\nGemini, embeddings\n(EU endpoint)"]
  end
  regulators["Public regulator and register sites\n(EU and 12 home markets, GLEIF)"]

  people -- "browser, SEB network" --> cw
  tools -- "Entra ID token" --> cw
  cw -- "OIDC code flow + PKCE" --> entra
  cw -- "notifications, digest" --> smtp
  cw -- "audit stream" --> siem
  cw -- "Ask, drafts, embeddings" --> vertex
  cw -- "start run" --> agents
  agents -- "Google ID token:\nchecks, changes, proposals,\npage requests" --> cw
  agents -- "reasoning" --> vertex
  cw -- "the worker fetches pages for the agents\n(egress proxy, host allowlist);\nnightly register re-check" --> regulators
```

The agents have no arrow to the outside: they ask the app for a page, and the worker's
source fetcher, deterministic code with no model in it, gets it (D-157, ADR 0077).

## 2. Deployment on Google Cloud

```mermaid
flowchart TB
  user["SEB network\n(Interconnect or VPN)"] --> ilb

  subgraph project["GCP project, region europe-north1 (or north2)"]
    ilb["Internal Application Load Balancer\nTLS, SEB certificate"]
    subgraph run["Cloud Run, ingress internal, Direct VPC egress"]
      web["web\nNext.js 16 standalone"]
      api["api\nASP.NET Core, .NET 11\n(BFF for Entra ID)"]
      worker["worker (own subnet)\nsame image: outbox + schedules\n+ source fetcher (no model)"]
      migrate["migrate (job)\nsame image: SQL migrations"]
      clamav["clamav\nvirus scanning"]
    end
    subgraph data["Data"]
      sql[("Cloud SQL PostgreSQL 16\npgvector, citext, pg_trgm\nprivate IP, IAM auth, CMEK, PITR")]
      gcs[("Cloud Storage\nevidence, exports\nCMEK, versioning")]
    end
    subgraph sec["Security"]
      kms["Cloud KMS\nkeys: SQL, storage,\ndata-protection key ring"]
      sm["Secret Manager\n(Entra client secret, only\nwithout federation)"]
    end
    subgraph ai["Gemini Enterprise Agent Platform"]
      runtime["Agent Runtime\nADK agents, one service account each"]
      vertex["Vertex AI models\nEU multi-region endpoint"]
    end
    nat["Secure Web Proxy\nhost allowlists, its own Cloud NAT"]
    logs["Cloud Logging\nError Reporting"]
    ar["Artifact Registry"]
  end

  ilb -- "/api/*" --> api
  ilb -- "everything else" --> web
  web -- "server-side fetch /api" --> api
  api --> sql
  worker --> sql
  migrate --> sql
  api --> gcs
  api --> clamav
  api --> vertex
  worker --> vertex
  worker -- "IAgentRunner" --> runtime
  runtime -- "Google ID token:\nAPI calls, page requests" --> ilb
  runtime --> vertex
  worker -- "regulator pages\n(source fetcher)" --> nat
  api -- "Entra ID, Google sign-in,\nEU Gemini endpoint" --> nat
  sql -.-> kms
  gcs -.-> kms
  api -.-> kms
  api -.-> sm
  api --> logs
  worker --> logs
  ar -.-> run

  gh["GitHub Actions\nWorkload Identity Federation"] -- "push images,\nrun migrate, deploy" --> ar
```

Notes:

- One container image runs `api`, `worker` or `migrate` by its first argument, so
  the three always run the same code.
- `cw_app` (the API and worker) owns nothing in the database; `cw_migrator` owns the
  schema and is used only by `migrate`. Both are IAM database users.
- The agents reach the API through the internal load balancer and nothing else. Their
  subnet's firewall rule names the load balancer on 443 only, so they have no route to
  the egress proxy and none to the internet.
- A page an agent wants is fetched by the worker's source fetcher through the proxy. The
  proxy lets only the worker's subnet through to a regulator's site, and holds the same
  host list as the app's `FETCH_ALLOWED_HOSTS` (D-157, ADR 0077).

## 3. Identity flows

### 3.1 A person signs in

```mermaid
sequenceDiagram
  autonumber
  participant B as Browser
  participant W as web (Next.js)
  participant A as api (.NET)
  participant E as Entra ID
  participant D as PostgreSQL
  B->>W: open a page
  W->>A: GET /api/v1/me (cookie)
  A-->>W: 401 unauthenticated
  W-->>B: go to /api/v1/auth/sign-in?returnTo=/page
  B->>A: GET /auth/sign-in
  A-->>B: redirect to Entra ID (code flow, PKCE, nonce)
  B->>E: sign in (SEB policies)
  E-->>B: redirect to /api/v1/auth/callback?code=...
  B->>A: callback
  A->>E: redeem code (federated credential from Google SA, no secret)
  E-->>A: ID token (oid, tid, roles)
  A->>D: find or create person by oid, set system roles from app roles, audit, login_event
  A->>D: insert user_session
  A-->>B: Set-Cookie __Host-cw-session, redirect to /page
```

### 3.2 A person steps up before an approval

```mermaid
sequenceDiagram
  autonumber
  participant B as Browser
  participant A as api (.NET)
  participant E as Entra ID
  participant D as PostgreSQL
  B->>A: POST /proposals/{id}/approve
  A-->>B: 403 step_up_required, stepUpUrl
  B->>A: popup: GET /auth/step-up?returnTo=/step-up-done
  A-->>B: redirect to Entra ID (prompt=login, max_age=0, claims acrs=c1)
  B->>E: sign in again under the authentication context
  E-->>B: callback with a fresh token (acrs contains c1)
  B->>A: callback
  A->>D: insert step_up_event, update the session
  A-->>B: /step-up-done posts a message to the opener and closes
  B->>A: POST /proposals/{id}/approve (retry)
  A->>D: apply + audit row naming step_up_event_id, one transaction
  A-->>B: 200
```

### 3.3 An agent calls the API

```mermaid
sequenceDiagram
  autonumber
  participant R as Agent on Agent Runtime
  participant M as Google metadata server
  participant A as api (.NET)
  participant D as PostgreSQL
  R->>M: ID token for audience MACHINE_AUDIENCE
  M-->>R: signed Google ID token (email = agent service account)
  R->>A: POST /agent-runs/{id}/changes (Bearer token, Idempotency-Key)
  A->>A: verify signature, audience, email_verified
  A->>D: machine_principal by (google, email), not revoked
  A->>A: gate: scope changes:write
  A->>D: write change + audit + outbox, one transaction
  A-->>R: 201
```

## 4. From a regulator's page to the library

```mermaid
flowchart LR
  sched["worker schedule\n(agent cadence, budget)"] --> open["open run\nagent_run"]
  open --> start["IAgentRunner:\nstart on Agent Runtime"]
  start --> sweep["watch-sweeper\nask for pages, classify"]
  sweep -- "POST /source-fetches\n(own open run, budget)" --> gateway["source gateway\napi: address check, queue\nworker: fetch, extract, screen\n(no model)"]
  gateway -- "egress proxy,\nallowlisted hosts" --> sites["regulator sites"]
  gateway -- "visible text, flags,\nlinks, sha256" --> sweep
  sweep -- "changes:write" --> change["regulatory_change\n+ case per change"]
  sweep -- "proposals:write" --> queue["proposal queue"]
  queue --> confirm["library-confirmer\n(other agent, other SA)\nproposals:review"]
  queue --> person["library team person\nstep-up"]
  confirm --> apply["apply in one transaction:\nlibrary door, version, audit, re-index"]
  person --> apply
  apply --> lib[("library\nversions, never overwritten")]
  lib --> search["search_chunk\nembeddings vector(1024)"]
  change --> cases["SEB cases:\ntriage, assess, act, evidence,\nsign-off by a second person"]
```

No agent fetches a page itself. The sweeper, the confirmer and the scope researcher ask
the source gateway, which checks the address, fetches through the egress proxy and hands
back the visible text, already screened, as untrusted data.

The confirmer and the person reach only the queue; neither writes a library row
directly. The apply path is the only one the database's library-door trigger lets
through, and the approver can never be the proposer.

## 5. Inside the API

```mermaid
flowchart TB
  req["request"] --> fh["forwarded headers"] --> rid["request id + Server-Timing"]
  rid --> prob["problem details (RFC 9457)"] --> origin["same-origin check on cookie writes"]
  origin --> authn["authentication: session cookie,\nGoogle ID token or Entra ID token"]
  authn --> caller["Caller from the database\n(person, person token, machine)"]
  caller --> tx["write transaction\n(non-GET, commits below 400)"]
  tx --> gate["gate: permission, scope,\nstep-up or a named reason"]
  gate --> logic["module logic\n(rules, Auditor.Record)"]
  logic --> db[("PostgreSQL")]
```

Modules (`backend-dotnet/src/ComplianceWatch.Api/Modules/`): Taxonomy, Library,
Proposals, Watch, Register, Cases, Search, Home, Collab, Agents, Organisation, Me,
Governance, Reports, Integrations and Feedback. Each registers its own services and
routes; a module reads other modules' tables and talks to them through outbox
topics.
