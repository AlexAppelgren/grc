# Provider claims this deployment relies on

Every outside-world fact the Dockerfiles, the Terraform, the agents and the workflows rely
on, with where it was checked. The checks were made on 2026-12-14 and 2026-12-15, from the
provider's own documentation, registry or package source, and not from memory. A claim
marked *inferred* is a reading of the documentation that no page states outright. It
names what would prove it.

## Images

| Claim | Source |
|---|---|
| .NET 11 images exist: SDK `11.0.101-resolute`, runtime `aspnet:11.0.1-resolute-chiseled-extra`. They are pinned by digest (`sha256:6a14ece7…` and `sha256:d593c0a9…`) | https://mcr.microsoft.com/v2/dotnet/sdk/tags/list, https://mcr.microsoft.com/v2/dotnet/aspnet/tags/list and the manifests of those tags (registry API) |
| Chiseled images have no shell or package manager and run as the non-root `app` user (`APP_UID` 1654). The `-extra` variant adds ICU and tzdata, needed because the app sets `InvariantGlobalization=false` | https://github.com/dotnet/dotnet-docker/blob/main/documentation/ubuntu-chiseled.md; confirmed with `docker inspect` on the built image (User `app`, `ASPNETCORE_HTTP_PORTS=8080`) |
| `clamav/clamav:1.5.5` is a current tag | https://hub.docker.com/v2/repositories/clamav/clamav/tags |

## Cloud Run

| Claim | Source |
|---|---|
| A service's ingress container must listen for HTTP on its port; a service takes no raw TCP. ClamAV's TCP port 3310 is therefore served by a sidecar on localhost, not by a separate service | https://docs.cloud.google.com/run/docs/container-contract |
| Direct VPC egress sends `ALL_TRAFFIC` or `PRIVATE_RANGES_ONLY` through the VPC. Only `ALL_TRAFFIC` keeps internet-bound traffic on the VPC, where the proxy and the absence of NAT apply. Direct VPC *ingress* exists only for worker pools | https://docs.cloud.google.com/run/docs/configuring/vpc-direct-vpc |
| Multi-container services (sidecars): containers are named with `--container`, and the `--image` after it belongs to that container | https://docs.cloud.google.com/run/docs/deploying#sidecars, https://docs.cloud.google.com/sdk/gcloud/reference/run/deploy |
| `roles/run.developer` holds `run.jobs.run`, `run.jobs.update`, `run.executions.get` and `run.services.update`. A deployer also needs `iam.serviceAccounts.actAs` on the service identity (Service Account User) | https://docs.cloud.google.com/run/docs/reference/iam/roles |

## Network and egress

| Claim | Source |
|---|---|
| Secure Web Proxy in explicit mode: clients name it as their HTTPS proxy and policies match hosts with `inUrlList(host(), …)` and source ranges with `inIpRange(source.ip, …)` | https://docs.cloud.google.com/secure-web-proxy/docs/overview, https://docs.cloud.google.com/secure-web-proxy/docs/deployment-modes, https://docs.cloud.google.com/secure-web-proxy/docs/cel-matcher-language-reference, https://docs.cloud.google.com/secure-web-proxy/docs/url-list-syntax-reference |
| Provisioning the proxy creates its own Cloud NAT (`swg-autogen-nat`) that only the proxy uses | https://docs.cloud.google.com/secure-web-proxy/docs/quickstart, https://docs.cloud.google.com/secure-web-proxy/docs/use-cloud-nat-for-swp |
| Secure Web Proxy serves Cloud Run egress | https://docs.cloud.google.com/secure-web-proxy/docs/cloud-run-and-serverless |
| With only a PSC interface, an agent's traffic enters the VPC, which by default gives it no path to the internet; Google's way out is a proxy inside the VPC. The agents are given no such way (D-157): their firewall rule reaches the load balancer only, and the worker fetches for them | https://docs.cloud.google.com/gemini/platform/scale/runtime/private-service-connect-interface, https://codelabs.developers.google.com/agent-engine-psc-interface-swp |
| A URL list entry without a wildcard matches that host exactly: `example.com` matches `example.com` and not `server.example.com`; `*example.com` would match both. Matched against `host()`, only the domain part of an entry counts. The proxy is therefore stricter than the app's allowlist, which also accepts a subdomain of a listed host (checked 2026-12-15) | https://docs.cloud.google.com/secure-web-proxy/docs/url-list-syntax-reference |
| Telling the worker from the API at the proxy. A session matcher can name a source by range (`inIpRange(source.ip, …)`), by secure tag (`source.matchTag`) or by service account (`source.matchServiceAccount`). The pages show the tag and the service account on a VM instance only; none states that either identifies a Cloud Run service on Direct VPC egress, and Cloud Run's page says firewall rules cannot use Resource Manager tags attached to Cloud Run workloads. Cloud Run's addresses are ephemeral, and a policy by address "must use the IP address range of the entire subnet"; a subnet for Cloud Run must be /26 or larger. So the worker has its own subnet and the regulator rule names that range (checked 2026-12-15) | https://docs.cloud.google.com/secure-web-proxy/docs/cel-matcher-language-reference, https://docs.cloud.google.com/secure-web-proxy/docs/use-service-accounts, https://docs.cloud.google.com/secure-web-proxy/docs/use-tags, https://docs.cloud.google.com/run/docs/configuring/vpc-direct-vpc |
| *Inferred:* the proxy resolves the host a client names in `CONNECT`, so a workload behind it needs no DNS for outside names. The CEL reference calls `host()` the "host value used for DNS resolution and upstream connections", taken from the CONNECT target. No page says in so many words that the client does not resolve | A fetch of a regulator's page from the deployed worker, whose subnet has no route or resolver for outside names, shows it |
| VPC Flow Logs record the traffic of VM instances and of Cloud Run with Direct VPC egress. "Proxy-only subnets don't support VPC Flow Logs", and the provider says the same of `log_config` on a subnet whose purpose is `REGIONAL_MANAGED_PROXY`. So every subnet but `cw-proxy-only` has flow logs (checked 2026-12-15) | https://docs.cloud.google.com/vpc/docs/flow-logs, https://docs.cloud.google.com/load-balancing/docs/proxy-only-subnets, https://registry.terraform.io/providers/hashicorp/google/8.12.0/docs/resources/compute_subnetwork (read from the provider's repository at tag v8.12.0) |
| Private Google Access is a setting of a subnet and serves "VM instances that only have internal IP addresses". No page says that it can be set on a proxy-only subnet, or what it does for a Private Service Connect interface. It is therefore left off on `cw-proxy-only` (not confirmed, accepted in `.trivyignore.yaml`) and off on `cw-agents` (a decision, D-157) (checked 2026-12-15) | https://docs.cloud.google.com/vpc/docs/private-google-access, https://docs.cloud.google.com/vpc/docs/configure-private-google-access |
| Private Google Access does not serve endpoints ending in `rep.googleapis.com`. The EU Gemini endpoint therefore goes through the proxy, and every other Google API the app uses goes direct (`NO_PROXY`) | https://docs.cloud.google.com/vpc/docs/private-google-access, https://docs.cloud.google.com/vpc/docs/access-regional-google-apis-endpoints, https://docs.cloud.google.com/vpc/docs/regional-service-endpoints |

## Cloud SQL

| Claim | Source |
|---|---|
| IAM database authentication: the `cloudsql.iam_authentication` flag; IAM logins need SSL; a service account's database user is its email without `.gserviceaccount.com`, at most 63 characters | https://docs.cloud.google.com/sql/docs/postgres/iam-authentication |
| An IAM database user gets no database privileges by default; they are granted with SQL. That is why `db/roles.sql` grants `cw_app` | https://docs.cloud.google.com/sql/docs/postgres/add-manage-iam-users |
| `postgres` and users created through the API are in `cloudsqlsuperuser` (CREATEROLE, CREATEDB, not SUPERUSER); users created with SQL are not | https://docs.cloud.google.com/sql/docs/postgres/users |
| The log flags are supported flags that need no restart: `log_connections`, `log_disconnections`, `log_checkpoints` and `log_lock_waits` are `on` or `off` (default `off`); `log_temp_files` is a size in kilobytes, where `0` logs every temporary file and `-1` none (checked 2026-12-15) | https://docs.cloud.google.com/sql/docs/postgres/flags |
| pgAudit on Cloud SQL takes three steps: the flag `cloudsql.enable_pgaudit=on` (changing it restarts the instance), `CREATE EXTENSION pgaudit` with a psql client ("Cloud SQL doesn't support using Terraform to create the pgAudit extension"), and the flag `pgaudit.log`, a comma-separated list of `read`, `write`, `function`, `role`, `ddl`, `misc`, `misc_set`, `all` or `none` (default `none`). The entries go to Cloud Logging as Data Access audit logs, so those must be enabled for the project; the service name is `cloudsql.googleapis.com`. The entries are written to the instance's disk first, so heavy auditing uses disk (checked 2026-12-15) | https://docs.cloud.google.com/sql/docs/postgres/pg-audit, https://docs.cloud.google.com/sql/docs/postgres/flags, https://docs.cloud.google.com/sql/docs/postgres/audit-logging |
| pgAudit replaces everything after the word `password` in a `CREATE ROLE` or `ALTER ROLE` statement with `<REDACTED>`, so the migrator's password in `db/roles.sql` does not reach the audit log with the `role` class on (checked 2026-12-15) | https://github.com/pgaudit/pgaudit/blob/REL_16_STABLE/pgaudit.c (the block under "redact all text in the command after the password token") |
| *Inferred:* `cloudsqlsuperuser` can run `ALTER SCHEMA public OWNER TO cw_migrator` and `CREATE EXTENSION vector, citext, pg_trgm`. Proven on a local emulation (a non-superuser role with the same attributes) but not on Cloud SQL itself | The first run of `db/roles.sql` on the instance proves or refutes it |

## Vertex AI, Gemini and Agent Runtime

| Claim | Source |
|---|---|
| Agent Runtime (formerly Agent Engine) is offered in europe-west1, -west2, -west3, -west4, -west6, -west8 and europe-southwest1, and not in europe-north1 or -north2. Hence `agent_region` | https://docs.cloud.google.com/gemini/platform/resources/agent-locations |
| The EU multi-region endpoint `aiplatform.eu.rep.googleapis.com` serves Gemini with processing in the EU | https://docs.cloud.google.com/vertex-ai/generative-ai/docs/learn/multi-region-endpoints, https://docs.cloud.google.com/vertex-ai/generative-ai/docs/learn/data-residency, https://docs.cloud.google.com/vertex-ai/generative-ai/docs/learn/locations |
| `gemini-3.1-pro` (model ID `gemini-3.1-pro-preview`) is available on the global endpoint only, so it has no EU residency. Terraform's default model is therefore `gemini-2.5-pro` | https://docs.cloud.google.com/vertex-ai/generative-ai/docs/models/gemini/3-1-pro |
| google-genai maps `location="eu"` to `https://aiplatform.eu.rep.googleapis.com/` | Package source, google-genai 2.34.0 (`_api_client.py`), installed from PyPI |
| ADK `Gemini(model=…, client_kwargs={…})` passes `client_kwargs` to `google.genai.Client` | Package source, google-adk 2.16.1, `google/adk/models/google_llm.py` |
| Deploy: `vertexai.Client(project, location).agent_engines.create(agent=AdkApp(agent=…), config={…})`. The config keys used are `service_account`, `psc_interface_config` (`network_attachment`, `dns_peering_configs[{domain, target_project, target_network}]`), `env_vars`, `requirements`, `extra_packages`, `staging_bucket`, `display_name`, `description`, `labels` | https://docs.cloud.google.com/gemini/platform/scale/runtime/deploy-an-agent; `vertexai._genai.types.AgentEngineConfig` in google-cloud-aiplatform 2.12.0 |
| `AdkApp(session_service_builder=…)` replaces the default (managed Vertex AI sessions when deployed). `async_stream_query(message, user_id, session_id=None, session_events=…)` creates a session when none is given | Package source, google-cloud-aiplatform 2.12.0, `vertexai/agent_engines/templates/adk.py` |
| Telemetry is controlled by the `GOOGLE_CLOUD_AGENT_ENGINE_ENABLE_TELEMETRY` environment variable; the `enable_tracing` argument is deprecated | Deprecation warning raised by google-cloud-aiplatform 2.12.0 `AdkApp` |
| Using an agent: the REST `:query` and `:streamQuery` methods with `class_method`, such as `async_stream_query`. `aiplatform.reasoningEngines.query` is in `roles/aiplatform.user` and `roles/aiplatform.viewer` | https://docs.cloud.google.com/gemini/platform/scale/runtime/use-an-adk-agent, https://docs.cloud.google.com/gemini/platform/scale/runtime/manage-agent-access, https://docs.cloud.google.com/gemini/platform/reference/rest/v1/projects.locations.reasoningEngines |
| An agent can run as its own service account (`service_account`) | https://docs.cloud.google.com/gemini/platform/scale/runtime/manage-agent-access |
| PSC interface: the Vertex AI service agent needs Compute Network Admin, or a custom role with `compute.networkAttachments.get`/`update` and `compute.regionOperations.get`. The attachment's subnet is at least /28 | https://docs.cloud.google.com/gemini/platform/scale/runtime/private-service-connect-interface |
| A network attachment's connection preference is `ACCEPT_AUTOMATIC` ("new connections are automatically accepted") or `ACCEPT_MANUAL` ("the state of new connections is determined by a network attachment's accept list"); a producer that is not on the list cannot create its interface. Agent Runtime works with both: "A network attachment configured with the ACCEPT_MANUAL connection preference is supported in Gemini platform without configuring the Gemini platform project ID in the accepted project", because it "uses the permissions (compute.networkAttachments.update and compute.regionOperations.get) to authorize the tenant project hosting Gemini platform to use the network attachment". So the attachment is `ACCEPT_MANUAL`, and Terraform ignores changes to the accept list. Google's own setup example uses `ACCEPT_AUTOMATIC`; its Vertex AI Pipelines codelab uses `ACCEPT_MANUAL` with an empty list (checked 2026-12-15) | https://docs.cloud.google.com/vpc/docs/about-network-attachments, https://docs.cloud.google.com/vertex-ai/docs/general/psc-interfaces, https://docs.cloud.google.com/vertex-ai/docs/general/vpc-psc-i-setup, https://codelabs.developers.google.com/psc-interface-pipelines |
| DNS peering: each `domain` ends with a dot, and the Vertex AI service agent needs `roles/dns.peer` on the project that holds the zone | https://docs.cloud.google.com/vertex-ai/docs/reference/rest/v1/PscInterfaceConfig and its `DnsPeeringConfig` |
| CMEK on a deployed agent is supported only on single-region endpoints | https://docs.cloud.google.com/vertex-ai/generative-ai/docs/agent-engine/deploy |
| *Inferred:* the agent's runtime issues Google ID tokens for its service account through the metadata server. If it does not, `cw_agents.api.google_id_token` falls back to the IAM Credentials `generateIdToken` for the agent's own account | The first deployed run shows which path it took |

## Entra ID

See `ENTRA.md`, section "Sources": federated credentials (issuer
`https://accounts.google.com`, subject = the service account's unique ID, audience
`api://AzureADTokenExchange`), app roles, assignment, authentication context (`acrs`,
`c1` to `c99`), optional claims (`auth_time`, `acrs`, `email`), exposing an API, and
redirect URI rules.

## Audit logs, alerts and uptime

| Claim | Source |
|---|---|
| "Data Access audit logs are disabled by default for all services except some BigQuery services" and are turned on per service and per type: `ADMIN_READ`, `DATA_READ`, `DATA_WRITE`. They "are stored in the _Default bucket unless you've routed them elsewhere". The audit log names are `cloudaudit.googleapis.com/activity`, `/data_access`, `/system_event` and `/policy` (checked 2026-12-15) | https://docs.cloud.google.com/logging/docs/audit/configure-data-access, https://docs.cloud.google.com/logging/docs/audit |
| A log bucket can be created in `europe-north1` and `europe-north2`. Its retention is 1 to 3650 days (30 when not set). A bucket with a customer-managed key cannot be global, and "the location of the log bucket must match the location of the key". The account that needs the Encrypter/Decrypter role is the `kmsServiceAccountId` of the project's logging settings, which the provider reads as `google_logging_project_cmek_settings.service_account_id`. Once set, a bucket's key can be changed but not removed (checked 2026-12-15) | https://docs.cloud.google.com/logging/docs/region-support, https://docs.cloud.google.com/logging/docs/buckets, https://docs.cloud.google.com/logging/docs/routing/managed-encryption-storage, https://registry.terraform.io/providers/hashicorp/google/8.12.0/docs/resources/logging_project_bucket_config |
| A sink whose destination is a log bucket in its own project needs no grant: "Cloud Logging automatically authorizes the sink without a service account". For any other destination the sink's writer identity needs the right to write there. A sink's destination is a Pub/Sub topic, a Cloud Storage bucket, a BigQuery dataset or a log bucket (checked 2026-12-15) | https://docs.cloud.google.com/logging/docs/export/configure_export_v2, https://registry.terraform.io/providers/hashicorp/google/8.12.0/docs/resources/logging_project_sink |
| The `_Required` bucket gets the Admin Activity logs whatever else is configured: "You can't modify or delete the _Required log sink", and its retention cannot be changed (checked 2026-12-15) | https://docs.cloud.google.com/logging/docs/routing/overview, https://docs.cloud.google.com/logging/docs/buckets |

## Encryption keys

| Claim | Source |
|---|---|
| A bucket's key ring must be in the bucket's location: "You must create the Cloud KMS key ring in the same location as the data you intend to encrypt." The agents' staging bucket is in `agent_region`, so its key has a ring there. The Cloud Storage service agent does the encrypting and needs the Encrypter/Decrypter role on the key (checked 2026-12-15) | https://docs.cloud.google.com/storage/docs/encryption/customer-managed-keys |
| Artifact Registry: "You assign a CMEK key when you create a repository. You cannot change the encryption mechanism of an existing repository." The key's location must match the repository's, and the Artifact Registry service agent (`service-PROJECT-NUMBER@gcp-sa-artifactregistry.iam.gserviceaccount.com`) needs the Encrypter/Decrypter role on it. Standard, remote and virtual repositories all take a key (checked 2026-12-15) | https://docs.cloud.google.com/artifact-registry/docs/cmek |
| Secret Manager: with user-managed replication each replica names its own key, which "must be in the same Google Cloud location as the secret version replica it encrypts". The service identity (`service-PROJECT_NUMBER@gcp-sa-secretmanager.iam.gserviceaccount.com`, made with `gcloud beta services identity create`) needs the Encrypter/Decrypter role (checked 2026-12-15) | https://docs.cloud.google.com/secret-manager/docs/cmek |
| The provider's arguments: `kms_key_name` on `google_artifact_registry_repository`, and `replication.user_managed.replicas.customer_managed_encryption.kms_key_name` on `google_secret_manager_secret` (provider 8.12.0 schema, read with `terraform providers schema -json`, 2026-12-15) | https://registry.terraform.io/providers/hashicorp/google/8.12.0/docs/resources/artifact_registry_repository, https://registry.terraform.io/providers/hashicorp/google/8.12.0/docs/resources/secret_manager_secret |

## Toolchain and versions

| Claim | Source |
|---|---|
| Terraform 1.17.3 (SHA256-checked download); providers `google` and `google-beta` 8.12.0 | https://releases.hashicorp.com/terraform/1.17.3/, https://registry.terraform.io/v1/providers/hashicorp/google/versions, https://registry.terraform.io/v1/providers/hashicorp/google-beta/versions |
| PyPI pins: google-cloud-aiplatform 2.12.0, google-adk 2.16.1, google-genai 2.34.0, google-auth 2.63.6, httpx 0.29.0 | https://pypi.org/pypi/&lt;name&gt;/json for each package |
| NuGet pins of the source gateway's readers: AngleSharp 1.11.1 (MIT) and PdfPig 0.1.16 (Apache-2.0), licences as each package's own `.nuspec` states them. `dotnet list package --vulnerable --include-transitive` reported no vulnerable package in either project (checked 2026-12-15) | https://api.nuget.org/v3/index.json, the restored packages |
| Trivy 0.70.0 reads an ignore file that ends in `.yaml` as YAML with the fields `id`, `paths`, `statement` and `expired_at` under `misconfigurations`. A path is matched against the path Trivy reports, which is relative to the scanned folder: `network.tf` matches and `infra/gcp/network.tf` does not (tried with the pinned binary, 2026-12-15) | https://github.com/aquasecurity/trivy/blob/v0.70.0/docs/guide/configuration/filtering.md |
| GitHub Actions commit SHAs: actions/setup-dotnet v6.1.0, hashicorp/setup-terraform v4.0.1, google-github-actions/auth v3.0.0, google-github-actions/setup-gcloud v3.0.1, actions/setup-python v7.1.0. actions/checkout v7.0.1 is as pinned in ci.yml | `git ls-remote https://github.com/<repo>.git refs/tags/<tag>` |
| Workload identity federation from GitHub: issuer `https://token.actions.githubusercontent.com/`, `google.subject=assertion.sub`, an attribute condition is mandatory. Name-based claims such as `repository` can be re-registered after a deletion, while the numeric `repository_id` cannot, so the condition and the binding use the ID. GitHub's token carries `environment` when the job uses one | https://docs.cloud.google.com/iam/docs/workload-identity-federation-with-deployment-pipelines, https://docs.github.com/en/actions/reference/security/oidc |

## Cloud SQL server certificate (checked 2026-12-15)

- Per-instance CA: "verifying the CA also verifies the server identity since each instance has a unique CA", and DNS name verification is possible "only for instances that are configured with Private Service Connect". Hence `VerifyCA`. https://docs.cloud.google.com/sql/docs/postgres/configure-ssl-instance
- The SAN field "contains the hostname (DNS name of the instance) only for instances enabled with Private Service Connect"; rotation is user-initiated, and before it the downloaded `server-ca.pem` holds "both the current and the new server certificates". https://docs.cloud.google.com/sql/docs/postgres/authorize-ssl
- IAM database authentication "can only be performed over an SSL connection". https://docs.cloud.google.com/sql/docs/postgres/iam-authentication
- `google_sql_ca_certs` exposes `certs[*].cert` (provider hashicorp/google 8.12.0 schema, read with `terraform providers schema -json`).
