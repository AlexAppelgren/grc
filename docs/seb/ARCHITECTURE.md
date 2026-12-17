# Compliance Watch, SEB edition: architecture

The spec is `docs/seb/SPEC.md`. An editable drawing of the deployment is `docs/seb/architecture.excalidraw` (open it at excalidraw.com or in an Excalidraw editor), with a preview in `docs/seb/architecture.png`; it shows the source gateway (D-157) and the decided sign-in through the web server (D-159, ADR 0079, not built), with SEB's token as a placeholder. This file shows the parts and how they talk, in four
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
    gcplogs["Cloud Logging\nthe project's audit logs"]
  end
  regulators["Public regulator and register sites\n(EU and 12 home markets, GLEIF,\nFinansinspektionen, EBA)"]

  people -- "browser, SEB network" --> cw
  tools -- "Entra ID token" --> cw
  cw -- "OIDC code flow + PKCE" --> entra
  cw -- "notifications, digest" --> smtp
  gcplogs -. "optional log sink" .-> siem
  cw -- "Ask, drafts, embeddings" --> vertex
  cw -- "start run" --> agents
  agents -- "Google ID token:\nchecks, changes, proposals,\npage requests" --> cw
  agents -- "reasoning" --> vertex
  cw -- "the worker fetches pages for the agents\n(egress proxy, host allowlist);\nthe worker's register lookups\n(same proxy, a host list of their own)" --> regulators
```

The agents have no arrow to the outside: they ask the app for a page, and the worker's
source fetcher, deterministic code with no model in it, gets it (D-157, ADR 0077). The
API fetches nothing from outside: the address of a "check this address" request goes
through the same gateway.

The arrow to SEB's SIEM carries the Google Cloud project's audit logs, and only when SEB
names a destination (`siem_sink_destination`). The stream of the app's own audit trail to
the SIEM (INT-03) is not built.

## 2. Deployment on Google Cloud

```mermaid
flowchart TB
  user["SEB network\n(Interconnect or VPN)"] --> ilb

  subgraph project["GCP project, region europe-north1 (or north2)"]
    ilb["Internal Application Load Balancer\nTLS, SEB certificate"]
    subgraph run["Cloud Run, ingress internal, Direct VPC egress"]
      web["web\nNext.js 16 standalone"]
      api["api\nASP.NET Core, .NET 11\n(BFF for Entra ID)"]
      worker["worker (own subnet)\nsame image: outbox + schedules\n+ source fetcher (no model)\n+ ClamAV sidecar (virus scanning)"]
      migrate["migrate (job)\nsame image: SQL migrations"]
    end
    subgraph data["Data"]
      sql[("Cloud SQL PostgreSQL 16\npgvector, citext, pg_trgm\nprivate IP, CMEK, PITR\nIAM auth: api and worker\npassword: migrator")]
      gcs[("Cloud Storage\nevidence, exports\nCMEK, versioning")]
    end
    subgraph sec["Security"]
      kms["Cloud KMS\nkeys: SQL, storage, registry,\nsecrets, logs, agent staging,\ndata-protection key ring"]
      sm["Secret Manager (CMEK)\nmigrator connection string;\nEntra client secret only\nwithout federation;\nread at a pinned version"]
      fw["VPC firewall\nCloud Run subnets: proxy 8888,\ndatabase 5432, worker to mail relay,\nevery other private range denied\nagents' subnet: load balancer 443 only"]
    end
    subgraph ai["Gemini Enterprise Agent Platform"]
      runtime["Agent Runtime\nADK agents, one service account each"]
      vertex["Vertex AI models\nEU multi-region endpoint"]
    end
    swp["Secure Web Proxy\nhost lists: platform, regulators, registers\nits own Cloud NAT, which nothing else uses"]
    logs["Cloud Logging\nJSON logs; bucket cw-audit (CMEK)\nfor the Data Access audit logs"]
    mon["Cloud Monitoring\nalerts: ERROR logs, Cloud SQL,\nprivate uptime check"]
    ar["Artifact Registry (CMEK)"]
  end
  relay["SEB SMTP relay"]
  siem["SEB SIEM"]

  ilb -- "/api/*" --> api
  ilb -- "everything else" --> web
  web -- "server-side fetch /api\n(the API's run.app address)" --> api
  api --> sql
  worker --> sql
  migrate --> sql
  api -- "stores and reads files" --> gcs
  worker -- "scans, builds exports,\ndeletes infected and expired files" --> gcs
  worker -- "mail, STARTTLS" --> relay
  api --> vertex
  worker --> vertex
  worker -- "IAgentRunner" --> runtime
  runtime -- "Google ID token:\nAPI calls, page requests" --> ilb
  runtime --> vertex
  worker -- "regulator pages (source fetcher),\nregisters, platform hosts" --> swp
  api -- "platform hosts: Entra ID, Google sign-in,\nEU Gemini endpoint" --> swp
  sql -.-> kms
  gcs -.-> kms
  api -.-> kms
  ar -.-> kms
  sm -.-> kms
  logs -.-> kms
  api -.-> sm
  migrate -.-> sm
  api --> logs
  worker --> logs
  logs --> mon
  mon -- "uptime check" --> ilb
  logs -. "optional sink:\nthe project's audit logs" .-> siem
  ar -.-> run

  gh["GitHub Actions\nWorkload Identity Federation"] -- "push images, run migrate,\ndeploy by digest" --> ar
```

Notes:

- One container image runs `api`, `worker` or `migrate` by its first argument, so
  the three always run the same code.
- `cw_app` (the API and worker) owns nothing in the database; `cw_migrator` owns the
  schema and is used only by `migrate`. Only the API and the worker are IAM database
  users. The migrator has a password, because the triggers check `session_user`; its
  connection string is in Secret Manager and the job reads it at a version Terraform
  names, never `latest` (O-16).
- A second job, `file-library-baseline`, runs the same image as the worker's service
  account. A person starts it by hand; the worker's own schedule files the baseline
  without it.
- ClamAV is a sidecar container of the worker, not a service of its own, because a Cloud
  Run service takes no raw TCP from another service. The API stores an uploaded file as
  pending and the worker scans it. The API holds `objectCreator` and `objectViewer` on
  the bucket; the worker holds `objectUser`, because it deletes infected and expired
  files.
- The web service passes `/api` calls on to the API's own `run.app` address, inside the
  VPC, and not back through the load balancer.
- The agents reach the API through the internal load balancer and nothing else. Their
  subnet's firewall rule names the load balancer on 443 only, so they have no route to
  the egress proxy and none to the internet.
- A page an agent wants is fetched by the worker's source fetcher through the proxy. The
  proxy lets only the worker's subnet through to a regulator's site, and holds the same
  host list as the app's `FETCH_ALLOWED_HOSTS` (D-157, ADR 0077).
- Egress is the Secure Web Proxy and nothing else. It holds three host lists: the
  platform's own hosts for the API and the worker (Entra ID, Google sign-in, the EU
  Gemini endpoint, ClamAV's signatures), the regulators' hosts for the worker, and the
  three register hosts for the worker (`register_hosts`). Its own Cloud NAT is the only
  NAT, and no service uses it directly.
- The firewall for the two Cloud Run subnets allows the proxy on 8888, the database on
  5432 and, for the worker, the mail relay's ranges (`smtp_relay_cidrs`, empty until SEB
  sets it). A last rule denies every other private address. The agents' network
  attachment accepts only the projects on its list (`ACCEPT_MANUAL`).
- Data Access audit logs of the project go to the log bucket `cw-audit`, in the region
  and under its own key, for `audit_log_retention_days`. A sink to SEB's SIEM exists only
  when `siem_sink_destination` is set. This is not the app's audit trail: that stays in
  the database, and its stream to the SIEM (INT-03) is not built.
- Alert policies match log lines of severity ERROR or above from the API and the worker,
  the database's processor, disk and connections, and a private uptime check that asks
  the app for `/robots.txt`. Error Reporting is not used: a log line holds an exception's
  type and stack frames and never its message.
- Customer-managed keys cover the database, the buckets, the image registry, the
  secrets, the audit log bucket, the agents' staging bucket and the data-protection key
  ring. The agents themselves have none yet (O-18).
- A deploy takes only a commit whose "SEB edition" workflow run succeeded, and names each
  image by its digest.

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
  Note over A,D: A token with no app role removes the person's roles and ends their sessions. The browser goes to /sign-in?error=no_access
```

The API finds a person by the object id only. A token without an object id or an
address is refused, and an address that another person's row holds is never linked to a
new object id.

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
  A->>D: set the roles from the token again, insert step_up_event, update the session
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
  R->>A: POST /agent-runs/{id}/changes (Bearer token)
  A->>A: verify signature, audience, email_verified
  A->>D: machine_principal by (google, email), not revoked
  A->>A: gate: scope changes:write
  A->>D: the run is open and belongs to this principal
  A->>D: write change + audit + outbox, one transaction
  A-->>R: 201
```

### 3.4 Decided, not built: a person signs in through the web server

D-159 and ADR 0079 move sign-in from the API to the web server. Sections 3.1 and 3.2 show
the flow the code runs today. SEB's token is a placeholder until SEB names its format and
claims (O-24).

```mermaid
sequenceDiagram
  autonumber
  participant B as Browser
  participant W as web (Node.js)
  participant E as Entra ID
  participant A as api (.NET)
  participant D as PostgreSQL
  B->>W: open a page (no session)
  W-->>B: redirect to Entra ID (code flow, PKCE, nonce)
  B->>E: sign in with MFA (SEB's Conditional Access)
  E-->>B: redirect to the web server with a one-time code
  B->>W: callback with the code
  W->>E: redeem the code (federated credential, no secret)
  E-->>W: SEB token for the API (placeholder)
  W->>D: insert the session (role cw_web)
  W-->>B: Set-Cookie (HttpOnly), redirect to the page
  B->>W: a call to /api
  W->>A: the call with the SEB token as a bearer token
  A->>E: OpenID metadata and signing keys (cached)
  A->>A: check signature, issuer, tenant, audience, expiry
  A->>D: find the person by object id, roles, the call itself
  A-->>W: answer
  W-->>B: answer
```

A step-up works the same way: the web server sends the person to Entra ID for a fresh
sign-in under the authentication context, and the API checks the context and the sign-in
time in the token it receives.

## 4. From a regulator's page to the library

```mermaid
flowchart LR
  sched["worker schedule\n(agent cadence, budget)"] --> open["open run\nagent_run"]
  open --> start["IAgentRunner:\none start message,\nthe pinned version"]
  start --> sweep["watch-sweeper\nask for pages, classify"]
  sweep -- "agent-runs:write:\neach model call" --> calls["ai_generation\nmodel-call log, cost, cap"]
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

The app opens every run. The agent opens none, refuses a start message that names
another version than the one it was built from, and logs each model call with the app
before it uses the answer. Each log carries an `Idempotency-Key`, so a retried log is one
row and one cost, and a call that failed is logged as failed.

The confirmer and the person reach only the queue; neither writes a library row
directly. The apply path is the only one the database's library-door trigger lets
through, and the approver can never be the proposer.

## 5. Inside the API

```mermaid
flowchart TB
  req["request"] --> fh["forwarded headers"] --> rid["request id + Server-Timing\nno-store on /api answers"]
  rid --> prob["problem details (RFC 9457)"] --> limit["JSON body limit\n(413 payload_too_large)"]
  limit --> origin["same-origin check on cookie writes"]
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
