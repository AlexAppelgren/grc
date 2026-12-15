# ADR 0073 — The SEB edition runs on Google Cloud, and its models are Gemini through the EU endpoint

**Date:** 2026-12-15 · **Status:** accepted (Alex, in chat, 2026-12-15: "Agents will be hosted and working on Gemini Enterprise Agent Platform, the app will also be hosted on GCP, and we can use postgresql and pgvector data bases"; D-153, `docs/seb/SPEC.md` sections 3, 8 and 10; supersedes ADR 0016 and amends D-07, D-08, D-09 and D-147 for the SEB edition)

## Context

The multi-bank product runs on Railway with Redis and Celery, Sentry for errors, and
Anthropic's API for models. SEB wants the app, its data and its agents in its own Google
Cloud project.

## Decision

1. **Cloud Run** runs `web`, `api` and `worker` with internal ingress, and a `migrate`
   job, behind an internal Application Load Balancer reachable only from SEB's network.
   ClamAV runs as a sidecar container of the worker, because a Cloud Run service takes no
   raw TCP from another service (O-17). One image runs `api`, `worker` or `migrate`.
2. **Cloud SQL for PostgreSQL 16 with pgvector**, private IP, IAM database authentication
   for the API and the worker and a password for the migrator (O-16), CMEK, backups and
   point-in-time recovery. **Cloud Storage** with CMEK for evidence and exports. **Cloud
   KMS**, **Secret Manager**, **Artifact Registry**, **Cloud Logging** and **Cloud
   Monitoring**. Error Reporting is not used: alerts match the severity of log lines.
   Redis, Celery and Sentry are gone: the worker dispatches the outbox and runs the
   schedules from PostgreSQL.
3. **Agents run on Agent Runtime** of Gemini Enterprise Agent Platform, built with the
   Agent Development Kit, one service account each. The worker stays the scheduler of record
   and starts runs through `IAgentRunner`.
4. **Models are Gemini through Vertex AI's EU multi-region endpoint**, so machine-learning
   processing stays in the EU. The model id is a setting that production requires, because
   which Gemini versions the EU endpoint serves changes by model. Embeddings are
   `gemini-embedding-001` truncated to 1024 dimensions, matching `vector(1024)`. Every model
   call is logged and every rule about which text may reach a model stays.
5. **Egress** to regulator and register sites goes through a Secure Web Proxy with host
   lists. The proxy's own Cloud NAT is the only NAT, and no service uses it directly.

## Consequences

- Inference moves from Anthropic's US or global processing (D-147) to the EU.
- SEB must confirm the model per use against the live data-residency table (O-03).
- The calendar feed cannot be subscribed from outside SEB's network. The code keeps the
  subscription by a token address and offers no download; whether it becomes a download or
  SEB publishes it is open (O-06).

**Amended 2026-12-15.** The review of the edition
(`docs/reviews/SEB_EDITION_REVIEW_2026-12-15.md`) changed these details of the hosting,
all in `infra/gcp/`. No service account holds `roles/aiplatform.user`. Two custom roles
replace it: `cwModelCaller` holds `aiplatform.endpoints.predict` alone, for the API, the
worker and each agent; `cwAgentStarter` holds `aiplatform.reasoningEngines.query` alone,
for the worker, which is the only starter of a run. The agents' network attachment is
`ACCEPT_MANUAL`, so only a project on its list may put an interface on the agents'
subnet. Cloud Run reads the migrator's connection string and the Entra ID client secret
at a version number that a variable names, and the variable refuses `latest`. Customer
keys now also cover the image registry, the secrets, the audit log bucket and the
agents' staging bucket. Data Access audit logs go to a bucket of their own, with an
optional sink to SEB's SIEM. A firewall lets the Cloud Run subnets reach the proxy, the
database and the mail relay's ranges only. Alert policies and a private uptime check
exist. A deploy takes only a commit that passed the "SEB edition" workflow and names
each image by its digest. Not built: a second region, image signing with Binary
Authorization, VPC Service Controls and a customer key for the agents (O-18 to O-21).
