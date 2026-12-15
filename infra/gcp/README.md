# Compliance Watch on GCP (SEB edition)

This module deploys the SEB edition to one GCP project per environment:

- the .NET backend (`backend-dotnet/`) and the Next.js frontend (`frontend/`) on Cloud Run;
- the agents (`agents-adk/`) on Agent Runtime.

SEB is the only organisation. People sign in with SEB's Entra ID (`ENTRA.md`), and the app
is reachable only from SEB's network. Every claim about Google's or Microsoft's platform
is sourced in `VERIFICATION.md`.

```
people (SEB network) --Interconnect / VPN--> internal Application Load Balancer (app_host, TLS)
    /api/*  -> Cloud Run api      ingress internal, Direct VPC egress (all traffic)
    /*      -> Cloud Run web      ingress internal, Direct VPC egress (its own subnet, no private address)
Cloud Run worker (min 1, CPU always on, its own subnet) with a ClamAV sidecar      Cloud Run jobs migrate, file-library-baseline, reindex-library
Cloud SQL PostgreSQL 16: private IP only, IAM auth, CMEK, PITR     GCS evidence bucket (CMEK, versioned)
Agents on Agent Runtime (agent_region) --PSC interface--> this VPC
    the API through the internal load balancer, and nothing else: no internet
Internet egress: Secure Web Proxy (explicit, host allowlists) and its own Cloud NAT, nothing else
    regulator sites for the worker alone (it fetches pages for the agents), platform hosts for the API and the worker
Google's own APIs and services: direct, through Private Google Access, with no allowlist (see "Known gaps")
```

## Files

| File | What |
|---|---|
| `versions.tf`, `variables.tf`, `main.tf` | Providers (pinned), inputs, the APIs the project needs |
| `network.tf` | VPC, private subnets (the worker and the web server each have their own), Private Google Access, private services access for Cloud SQL, the agents' network attachment, firewall, private DNS zone for `app_host` |
| `egress.tf` | Secure Web Proxy and its two allowlists: regulator sites for the worker alone, platform hosts for the API and the worker |
| `kms.tf` | Key rings and keys, one per purpose: `cloud-sql`, `storage`, `registry`, `secrets`, `data-protection` (`DATA_PROTECTION_KMS_KEY`), and `agent-staging` in the agents' region |
| `logging.tf` | Data Access audit logs, the audit log bucket in the EU with its key `logs`, the sink to it and the optional sink to SEB's SIEM, and the exclusion that keeps the calendar feed's token out of the request logs |
| `monitoring.tf` | Alerts on error logs, on the API's failed requests, on refusals at the egress proxy and at the agents' firewall, and on the database, and the private uptime check of the load balancer |
| `database.tf` | Cloud SQL, the database, the IAM database users, and the migrator's connection secret (a person adds its versions) |
| `storage.tf` | Evidence bucket, the agents' staging bucket, Artifact Registry (app images and a Docker Hub remote for ClamAV) |
| `iam.tf` | One service account per service, per agent and for the deploy, each least-privilege; workload identity federation for GitHub |
| `run.tf` | Services `api`, `worker` (with the `clamav` sidecar) and `web`, the jobs `migrate`, `file-library-baseline` and `reindex-library`, and every variable `Platform/Settings.cs` reads (a plan test holds the list to that file) |
| `lb.tf` | Internal Application Load Balancer, HTTPS only, TLS 1.2+ |
| `outputs.tf` | What the steps below and the deploy workflow read |
| `db/roles.sql` | The one-time database role setup |
| `tests/plan.tftest.hcl` | Plan tests with mocked providers (`terraform test`, no cloud access) |

## Decisions in this module, and why

- **ClamAV is a sidecar of the worker, not a service.** Cloud Run services take HTTP only,
  and clamd speaks raw TCP on port 3310. Only the worker scans (the Django edition ran the
  scan in the worker task `cases.tasks.scan_evidence`). It reaches the sidecar on
  `127.0.0.1:3310`, and the sidecar fetches its signatures through the egress proxy.
- **The migrator signs in with a password; the API and the worker do not.** The schema's
  triggers recognise the migrator by `session_user = 'cw_migrator'`, and an IAM database
  user's login name can never be `cw_migrator`. So `cw_migrator` is a built-in user, and
  its connection string lives in Secret Manager. Only the migrate job's service account
  can read it. The API and the worker sign in as IAM database users that inherit `cw_app`;
  their token is the password, and `DbRoleGuard` refuses to boot on any role that owns a
  table or can bypass row-level security.
- **Egress is Secure Web Proxy, not Cloud NGFW FQDN rules.** It matches the host a client
  asks for rather than addresses resolved from a name, it does the DNS lookup itself, and
  Cloud Run Direct VPC egress works with it. The only Cloud NAT is the one the proxy
  creates for itself, so no request to a host that is not Google's bypasses it. Google's
  own APIs and services are another matter: Private Google Access serves them direct, and
  only a service perimeter limits that path (see "Known gaps").
- **The agents reach the app and nothing else (D-157, ADR 0077).** The firewall lets the
  agents' subnet reach the load balancer on 443 and denies the rest, the proxy included,
  so an agent has no path to the internet. An agent asks the app for a page
  (`POST /source-fetches`), and the worker's fetcher, deterministic code with no model in
  it, gets the page through the proxy.
  - One variable, `regulator_hosts`, feeds both checks: the app's `FETCH_ALLOWED_HOSTS`
    and the proxy's URL list. Add a regulator's host there and apply; nothing else names
    it.
  - The two checks differ on purpose. The app also accepts a subdomain of a listed host,
    while the proxy's list matches a host exactly, so a subdomain has to be listed to get
    through. The stricter check is the outer one.
  - Only the worker may ask the proxy for a regulator's site. The proxy tells the worker
    from the API by source range, so the worker has a subnet of its own
    (`worker_subnet_cidr`). Matching a Cloud Run service by its service account could not
    be confirmed from Google's documentation, and Cloud Run's addresses are ephemeral, so
    a whole subnet is the documented unit (VERIFICATION.md).
  - The worker's register lookups (GLEIF, Finansinspektionen's company register, the
    EBA's register) are a second list, `register_hosts`, on a rule of their own for the
    worker's subnet. The source gateway does not hold that list, so an agent cannot ask
    for those hosts. The registers' client is bound to the proxy by name
    (`EGRESS_PROXY_URL`), as the fetcher is.
- **The Cloud Run subnets reach three things on private addresses, and the web server
  none.** A firewall rule denies the API's, the worker's and the web server's subnets
  every private range (10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16, and what
  `private_ranges_extra` adds). Rules above it allow the API's and the worker's subnets
  the egress proxy's address on its port and the database's range on 5432 and, for the
  worker's subnet only, SEB's mail relay (`smtp_relay_cidrs`, `smtp_port`). Mail is not
  sent until SEB names the relay's addresses there, and the worker sends nothing to a
  relay that does not offer STARTTLS. The deny does not name 0.0.0.0/0: Private Google
  Access uses Google's public addresses, and no other public address can be reached
  without the proxy. Firewall rule logging does not work for Direct VPC egress, so the
  subnets' flow logs are the record.
- **The web server has a subnet of its own (`web_subnet_cidr`).** It calls the API on the
  API's run.app address, which Private Google Access serves, and nothing else. No allow
  rule and no rule of the egress proxy names its subnet, so a web server that was taken
  over reaches neither the database nor the proxy. The jobs stay on the API's subnet:
  each needs the database.
- **Database TLS.** The connection is encrypted (`ssl_mode = ENCRYPTED_ONLY`) and verified:
  `DB_SERVER_CA` carries the instance's server CA certificates from the
  `google_sql_ca_certs` data source, and the backend connects with `VerifyCA` (the
  per-instance CA names no address to check on a private IP, so not `VerifyFull`).
  Production refuses to start without it. To rotate the server CA, add the new CA, apply
  Terraform so every service trusts both, redeploy, then complete the rotation.
- **`settings_overrides` changes tunable settings only.** Terraform sets every variable
  `Platform/Settings.cs` reads. The ones it derives from a variable or a resource (the
  environment, the database, Entra ID, the proxy, the host lists, the keys, the
  production switches) are refused in `settings_overrides` and merged last; the rest
  (session lengths, page sizes, the outbox, the database pool) take a value there. The
  modules' own settings run on the defaults in the code unless named there.
- **The agents run in `agent_region`** (default europe-west4) because Agent Runtime is not
  offered in europe-north1 or europe-north2. Their model calls go to the EU multi-region
  Gemini endpoint.
- **No Cloud Scheduler and no Sentry.** The worker runs schedules itself. Logs go to Cloud
  Logging, one JSON line per entry with its `severity`, and the alerts match on severity
  (see "Alerts"). Error Reporting is not used: the app writes an exception as its type
  only, never its message or stack, so there is nothing for it to group.

## First apply

Steps marked **(SEB)** need a decision or an access only SEB has.

1. **(SEB) Project and state.**
   - Create the project, and a GCS bucket for Terraform state with versioning on.
   - Choose `app_host`.
   - Issue its certificate into Certificate Manager in `region`, signed by SEB's internal
     CA. A Google-managed certificate needs DNS authorization, which an internal-only name
     may not allow.
2. **Configure.**
   ```bash
   cd infra/gcp
   cp terraform.tfvars.example terraform.tfvars   # fill in; never commit it
   terraform init -backend-config="bucket=<state bucket>" -backend-config="prefix=compliance-watch/<environment>"
   terraform plan -out plan.tfplan && terraform apply plan.tfplan
   ```
   - The services start on `bootstrap_image`, a placeholder. Deploys change only the
     images and the traffic; Terraform ignores image drift and does not declare the
     traffic split.
   - `smtp_host` and `mail_from` are required when `cw_environment` is `production`:
     the worker refuses to start without them, so the plan is refused first.
   - If `entra_client_secret_mode` is false (the default), no Entra secret exists anywhere.
3. **(SEB) Entra ID.** Follow `ENTRA.md`. The federated credential's subject is
   `terraform output api_service_account_unique_id`.
4. **Database roles, once.** From a machine inside the VPC or on SEB's network (the
   database has no public address):
   - Set a password for the built-in `postgres` user with
     `gcloud sql users set-password postgres --instance=<instance> --prompt-for-password`.
   - Generate a long random password for `cw_migrator`.
   - Run `db/roles.sql` exactly as its header shows. The database users are in
     `terraform output database_iam_users`.
   - Add the migrator's connection string as the first version of its secret:
     ```bash
     printf 'postgres://cw_migrator:%s@%s:5432/compliance_watch' "<url-encoded password>" "$(terraform output -raw database_private_ip)" \
       | gcloud secrets versions add cw-migrator-database-url --data-file=-
     ```
   - Afterwards, set the `postgres` password again, to a long random value that nobody
     keeps: `gcloud sql users set-password postgres --instance=<instance> --password="$(openssl rand -base64 48)"`.
     A Cloud SQL user cannot be left without a password, and nothing in the app uses this
     one. Whoever needs `postgres` later sets a new password first, which the audit log
     records.
   - The migrate job reads version `migrator_secret_version` of the secret (default 1),
     never `latest`. To rotate the migrator's password: change it with `ALTER ROLE`, add
     the new connection string as a new version, raise `migrator_secret_version`, apply,
     then disable the old version.
5. **(SEB) GitHub.**
   - Create the environment `gcp-production`, with required reviewers if SEB wants a
     second person on every release.
   - Set the variables `GCP_PROJECT`, `GCP_REGION`, `GCP_WORKLOAD_IDENTITY_PROVIDER`
     (`terraform output github_workload_identity_provider`) and
     `GCP_DEPLOY_SERVICE_ACCOUNT` (`terraform output deploy_service_account`).
   - Set `github_repository` and `github_repository_id` in tfvars and apply again.
   - No keys are created.
6. **Deploy.** Run the workflow **Deploy to GCP (SEB)** (`.github/workflows/deploy-gcp.yml`).
   - It deploys only a commit that passed the edition's checks: the workflow **SEB edition**
     must have a successful run on that exact commit, started by a push or by hand (a run
     for a pull request tests the merge, not the commit, and does not count). A commit that
     changed none of the edition's files has no such run; start **SEB edition** by hand on
     the branch first.
   - It builds and pushes both images once, reads each image's digest from the registry,
     and runs `migrate` and waits for it. The job and the services are given the digest,
     never the tag.
   - It then gives `api`, `worker` and `web` each a new revision without traffic. Cloud Run
     starts one instance of each and waits for its startup check, so a revision that does
     not boot fails the deploy while all three services still serve the old revisions.
     Only when all three are up does it move the traffic, in one step.
   - If a deploy stops half way, the old revisions keep serving. Run the workflow again on
     the same commit to finish it. Until it has finished, a service's traffic is pinned to
     its old revision, so a Terraform change to that service makes a revision that takes
     no traffic either. `gcloud run services update-traffic <service> --region <region>
     --to-latest` moves one service by hand.
   - It gives the jobs `file-library-baseline` and `reindex-library` the new image too, but
     never runs them (step 8 and "Rebuilding the search index").
7. **Agents.** Follow `agents-adk/README.md`:
   - `terraform output -json agent_deploy`, then `python deploy.py <agent>` for each agent.
   - Put the resource name each deploy prints in `agent_runtime_resources` and apply. The
     worker starts an agent's run there (`AGENT_RUNTIME_RESOURCES`); an agent without an
     entry does not run.
   - A platform admin adds each agent's `machine_principal` row (issuer `google`, subject
     the agent's service account email).
8. **Library baseline.** The image carries the sourced library baseline
   (`backend/apps/library/baseline`, ADR 0065). The job `file-library-baseline` files it as
   proposals from the agent `library-baseline`, which people then approve. The library
   changes only through those approvals. The job runs as the worker's account and database
   user.
   - Look first. A dry run prints what each tranche would file and writes nothing:
     `gcloud run jobs execute file-library-baseline --region <region> --wait --args=file-library-baseline,--dry-run`
   - File: `gcloud run jobs execute file-library-baseline --region <region> --wait`.
     This registers the baseline's watch sources (weekly) and files every tranche's
     instruments. Add `--args=file-library-baseline,--tranche,<name>` to file one tranche.
   - Run it again after each round of approvals. The duties, summaries and provisions of an
     approved instrument file next, then the corrections of an approved duty. A rerun files
     only what is due and never refiles an open or decided proposal.
   - Read the job's log. It prints the counts per tranche, then every refused entry with its
     reason. A refused entry stops nothing else.

## Rebuilding the search index

An approval moves the search index in the same transaction as the library, so the index follows
the library without help. The job `reindex-library` is for the two cases where they can differ:
library rows that were written without an approval (a seed), and a release that changed how a
record is cut into search chunks. It rebuilds the chunks from the library and prints how many it
wrote, rewrote, left unchanged and removed. The worker then embeds what the rebuild left owing.

`gcloud run jobs execute reindex-library --region <region> --wait`

The job runs as the worker's account and database user and changes no library record.

## How SEB's network reaches the app

The load balancer has one internal address in `frontend_subnet_cidr`
(`terraform output load_balancer_ip`). Nothing has a public address. Global access is on,
so clients in any region of the VPC, or connected to it, can reach it. To connect, SEB's
network team:

1. **Connects SEB's network to the VPC `cw-vpc`** with Cloud Interconnect (Dedicated or
   Partner) or HA VPN. Either one ends on a Cloud Router in the VPC.
   - The Cloud Router must advertise the frontend subnet (at least the load balancer's
     address) to SEB.
   - It learns SEB's client ranges in return. The VPC's dynamic routing is global, so the
     agents' subnet in `agent_region` learns them too, though its firewall lets it reach
     only the load balancer.
   - Which product, how much bandwidth, which on-premises location and which ASNs are
     SEB's decisions. This module does not create the attachment or the router, because
     their parameters are SEB's.
   - If SEB runs a Shared VPC hub, the same can be done by peering or by a Network
     Connectivity Center spoke instead.
2. **Makes `app_host` resolve to the load balancer** for SEB's clients. Either add an A
   record in SEB's own DNS, or forward the zone to Cloud DNS through an inbound server
   policy. The private zone in `network.tf` already answers inside the VPC and for the
   agents.
3. **Trusts the certificate.** The certificate from step 1 must chain to a CA that SEB's
   browsers trust. Give the same CA to the agents' deploy (`--ca-pem`), because they call
   the API through the same load balancer.
4. **Keeps the address ranges apart.** The ranges in `terraform.tfvars` must not overlap
   anything SEB routes into the VPC.

The app does not depend on where people's traffic comes from beyond this. Sign-in, roles
and step-up are Entra ID's, with SEB's Conditional Access in front.

## Audit logs

- Google always records who changes a resource (Admin Activity). `logging.tf` also turns on
  the Data Access logs, which record who read and wrote data, read a secret or used a key,
  for the services in `audit_data_access_services`. The database's pgAudit entries land in
  the same log.
- Every audit log goes to the log bucket `cw-audit` in `region`, encrypted with the key
  `logs` and kept for `audit_log_retention_days` (400).
- **(SEB) SIEM.** Set `siem_sink_destination` to send the same entries on, for example to
  a Pub/Sub topic that the SIEM reads. Then grant the identity in
  `terraform output siem_sink_writer` the right to write there (for a topic, Pub/Sub
  Publisher). Without a destination there is no sink.
- **The calendar feed is not in the request logs.** Its address carries the reader's
  token in the query string, and a request log entry holds the whole URL. A log exclusion
  (`cw-calendar-feed-requests`) drops the entries of `/api/v1/calendar/feed.ics` from the
  load balancer's and Cloud Run's request logs before they are stored, so no log shows
  who fetched the feed or how often. **(SEB)** The exclusion acts on the project's
  `_Default` sink only. A sink of SEB's organisation or folder that takes this project's
  request logs needs the same filter, or it stores the tokens.

## Alerts

`monitoring.tf` creates the alerts an operator needs on the first day:

| Alert | Opens when |
|---|---|
| The api logged an error, the worker logged an error | A log entry of severity ERROR or above. At most one notification every `alert_error_log_minutes` |
| The API fails its requests | The load balancer answered more than `alert_api_error_ratio` (a tenth) of the requests to the API with a 5xx status for `alert_window_minutes`. With no request there is no ratio and no alert |
| The egress proxy refused a request | A proxy log entry with the action DENIED: a site moved to a host the lists do not name, or a process asked for a host it should not. At most one notification every `alert_error_log_minutes` |
| The agents' firewall denied a connection | A firewall log entry of the rule `cw-agents-deny-all`: an agent tried to reach something other than the app. Same limit |
| The database's CPU, disk, connections | Above `alert_sql_cpu_utilization`, `alert_sql_disk_utilization` or `alert_sql_connections` for `alert_window_minutes` |
| The app does not answer | The uptime check fails from more than one location for `alert_window_minutes` |

- **(SEB) Who is told.** Create the notification channels in Cloud Monitoring (an email
  group, a pager, a chat room) and list them in `alert_notification_channels`. Without a
  channel an alert opens an incident that nobody is told about.
- **The uptime check is a private one.** The load balancer has no public address, so
  Google's checkers reach it through Service Directory, from `35.199.192.0/19`, on 443.
  The check asks for `/robots.txt`, which the web server answers without the API. It
  therefore stays green while the API is down; the alert on the API's failed requests is
  what sees that, and only while requests arrive. `/health/` and `/live/` are at the
  root of the API, which the load balancer does not route, so no uptime check asks the
  API itself (see "Known gaps").
- **If creating the uptime check fails on the first apply.** The first private check of a
  project makes Cloud Monitoring create a service account and give it two roles. An
  organisation that forbids that grant makes the creation fail once. Grant the roles and
  apply again:
  ```bash
  n="$(gcloud projects describe <project> --format='value(projectNumber)')"
  for role in roles/servicedirectory.viewer roles/servicedirectory.pscAuthorizedService; do
    gcloud projects add-iam-policy-binding <project> --role "$role" \
      --member "serviceAccount:service-$n@gcp-sa-monitoring-notification.iam.gserviceaccount.com"
  done
  ```

## Known gaps

Each is a decision for SEB or a change outside this module. None is built here.

### A second region (not built)

Everything is in one region: the database and its backups, the evidence bucket, the keys,
the services. The database has a standby in a second zone (`sql_availability_type`), which
covers the loss of a zone and not of the region. No recovery point or recovery time is
agreed, so nothing here is sized against one. To decide and then build:

- **(SEB) The targets.** How much data may be lost (RPO) and how long the app may be away
  (RTO) when the region is lost. They choose between the two options below.
- **Backups in a second region (hours).** Cloud SQL can restore a backup into a new
  instance in another region. Storing the backups themselves in another region needs
  "enhanced backups" (the Backup and DR service). The evidence bucket would become a
  dual-region bucket or be copied to a second bucket. Each copy needs a key in its own
  location, because a key ring must be where the data is.
- **A standing copy (minutes).** A cross-region read replica of the database that is
  promoted when the region is lost, the bucket as above, and the services, the load
  balancer, the egress proxy and the subnets a second time in the second region.
- **What does not move.** The agents run in `agent_region` already. Entra ID, the
  certificate and SEB's routes to the second region are SEB's.
- **A runbook and a rehearsal.** Who decides to fail over, the steps, and a restore that
  was tried. A copy that was never restored is not a recovery plan.

### Signed images and Binary Authorization (not built)

The deploy builds each image once and deploys it by digest, and only a commit whose checks
passed (`.github/workflows/deploy-gcp.yml`). Nothing proves to Cloud Run that an image came
from that workflow: whoever can update a service can point it at any image the service
agent can pull. To close that:

- **A signature on each image.** The deploy workflow signs the digest it pushed, with a
  key in Cloud KMS or with its workload identity, and records which commit and workflow
  run built it (build provenance, and an SBOM if SEB's policy asks for one).
- **A Binary Authorization policy** for the project that admits only images from this
  project's repository that carry that signature, with the ClamAV image from the
  pull-through cache named as an exception or signed after review. The services and the
  jobs then run with `binary_authorization` set to that policy.
- **(SEB) An organisation policy that requires Binary Authorization on Cloud Run.**
  Without it, Google's page says, a developer who can update a service can switch the
  check off.
- **(SEB) A break-glass rule**: who may deploy an unsigned image in an emergency, and who
  is told.
- **The ClamAV image is not SEB's.** It is named by digest (`clamav_image`), so it cannot
  change unseen, but it is Docker Hub's build and carries no signature of SEB's. The
  policy needs an exception for it, or SEB copies and signs it after review.
- **Migrations before code.** The deploy migrates the database, starts the new revisions
  without traffic and then moves the traffic. The old code runs on the new schema from
  the migration until the traffic moves, and for as long as a failed deploy leaves it
  there, and nothing rolls a migration back. Migrations must therefore stay compatible
  with the release before. There is no canary: the traffic moves all at once.

### Other gaps

- **VPC Service Controls (SEB's decision).** The egress proxy is the only way to a host
  that is not Google's. It is not the only way out. Private Google Access with the
  default domains serves most Google APIs and services, whether the app uses them or
  not, and Google's web applications, and `NO_PROXY` sends the Google APIs the app uses
  direct. A process that was taken over can therefore write to a bucket or call a
  run.app service in a project that is not SEB's. That needs credentials for the other
  project, which an attacker brings, and no role in SEB's. The services' IAM roles limit
  what they can do inside SEB's project and nothing beyond it.
  - A service perimeter around the project, with the APIs the app uses as its restricted
    services, closes that path. It is not built here: a perimeter belongs to SEB's
    organisation and its access policy, it needs an ingress rule for the deploy
    workflow's identity and for Agent Runtime, and it cannot be tried without the
    organisation.
  - `restricted.googleapis.com` without a perimeter was considered and not built. It
    limits Private Google Access to the services a perimeter can cover and drops
    Google's web applications. It costs private DNS zones for `googleapis.com`,
    `run.app` (the web server calls the API there) and every other Google domain in
    use, and a route and a firewall rule for its range. Cloud Storage and Cloud Run are
    services a perimeter covers, so another project's bucket or service stays reachable
    until the perimeter exists (VERIFICATION.md).
  - What is closed today: `NO_PROXY` names no run.app address, so a client that honours
    the proxy setting is refused there by the proxy. A process that was taken over does
    not have to honour it.
- **No uptime check asks the API.** The private uptime check gets `/robots.txt` from the
  web server. The API's `/health/` and `/live/` are at its root, and the load balancer
  routes only `/api` to it. An uptime check of the API needs a health route under `/api`
  in the app, and a check that names `app_host` (a private check sends no Host header
  of ours). Until then a dead API is seen by the alert on failed requests, and only
  while requests arrive.
- **Database connections.** Each API and worker process keeps a pool of up to
  `DB_POOL_MAX_SIZE` connections, which `run.tf` sets to 30, the app's default. With
  `api_max_instances` at 10 and two workers that is up to 360, and the default
  `sql_tier` allows 400; a running job adds its own pool. Nothing checks the sum:
  Terraform does not hold the instance's connection limit, which Google derives from the
  tier. Whoever raises `api_max_instances` or `DB_POOL_MAX_SIZE` (in
  `settings_overrides`), or lowers `sql_tier`, does the sum by hand. The connections
  alert opens at `alert_sql_connections`.
- **One grant to start every agent.** The worker's role lets it start any agent of the
  project. A grant on each agent can only be made once the agent exists, so it belongs to
  `agents-adk/deploy.py`.
- **The agents' own encryption.** Agent Runtime takes a customer-managed key on a
  single-region endpoint only (VERIFICATION.md), and none is set (SPEC, open question
  O-18). The agents keep their sessions in memory and read and write through the API.
- **Where Google keeps the other logs.** The audit logs go to the bucket `cw-audit` in
  `region` under SEB's key. The application's own logs stay in the project's `_Default`
  bucket, whose location and key are an organisation setting (the default resource
  location), not this module's.

## Checks on the first deploy

What only a deployed stack can show. `VERIFICATION.md` marks each as not confirmed and
says what proves it.

- **The agents' role.** Each agent's service account holds one Vertex AI permission,
  `aiplatform.endpoints.predict` (the custom role `cwModelCaller`). Google's setup page
  says a custom service account "typically needs the Agent Platform User role". The role
  is not widened on that sentence. Deploy one agent and start a run. If it fails for a
  missing permission, add the permission the error names to `cwModelCaller` and nothing
  more.
- **The alerts.** After the first apply, open each alert policy in Cloud Monitoring and
  see that it took its filter. Two things about the new ones are shown only by a test:
  that the load balancer counts its own 5xx answers under the API's backend service
  (stop the API's traffic for a minute and read the metric), and that an agent's denied
  connection reaches the firewall log (ask a test agent for an address outside the app).
- **A deploy that fails half way.** The deploy gives each service its new revision
  without traffic and moves the traffic at the end (step 6). In the test environment,
  make one deploy fail on purpose (for example an image that does not start) and see
  that all three services still serve the old revisions. See also how long the instance
  that Cloud Run starts to check the worker's new revision stays up: it runs the worker's
  loops beside the old revision's for that time. Two workers at once is a state the
  service already allows (`max_instance_count = 2` on the worker).
- **The image scan.** The workflow **SEB edition** scans the images that run. Read its
  first run: the base image of the API and the ClamAV image each carry findings that
  have to be fixed by a newer digest or accepted, with an expiry, in `.trivyignore.yaml`.
