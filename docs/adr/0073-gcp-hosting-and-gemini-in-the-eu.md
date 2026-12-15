# ADR 0073 — The SEB edition runs on Google Cloud, and its models are Gemini through the EU endpoint

**Date:** 2026-12-15 · **Status:** accepted (Alex, in chat, 2026-12-15: "Agents will be hosted and working on Gemini Enterprise Agent Platform, the app will also be hosted on GCP, and we can use postgresql and pgvector data bases"; D-153, `docs/seb/SPEC.md` sections 3, 8 and 10; supersedes ADR 0016 and amends D-07, D-08, D-09 and D-147 for the SEB edition)

## Context

The multi-bank product runs on Railway with Redis and Celery, Sentry for errors, and
Anthropic's API for models. SEB wants the app, its data and its agents in its own Google
Cloud project.

## Decision

1. **Cloud Run** runs `web`, `api`, `worker` and `clamav` with internal ingress, and a
   `migrate` job, behind an internal Application Load Balancer reachable only from SEB's
   network. One image runs `api`, `worker` or `migrate`.
2. **Cloud SQL for PostgreSQL 16 with pgvector**, private IP, IAM database authentication,
   CMEK, backups and point-in-time recovery. **Cloud Storage** with CMEK for evidence and
   exports. **Cloud KMS**, **Secret Manager**, **Artifact Registry**, **Cloud Logging** and
   **Error Reporting**. Redis, Celery and Sentry are gone: the worker dispatches the outbox
   and runs the schedules from PostgreSQL.
3. **Agents run on Agent Runtime** of Gemini Enterprise Agent Platform, built with the
   Agent Development Kit, one service account each. The worker stays the scheduler of record
   and starts runs through `IAgentRunner`.
4. **Models are Gemini through Vertex AI's EU multi-region endpoint**, so machine-learning
   processing stays in the EU. The model id is a setting that production requires, because
   which Gemini versions the EU endpoint serves changes by model. Embeddings are
   `gemini-embedding-001` truncated to 1024 dimensions, matching `vector(1024)`. Every model
   call is logged and every rule about which text may reach a model stays.
5. **Egress** to regulator and register sites goes through Cloud NAT and an allowlist.

## Consequences

- Inference moves from Anthropic's US or global processing (D-147) to the EU.
- SEB must confirm the model per use against the live data-residency table (O-03).
- The calendar feed cannot be subscribed from outside SEB's network; it becomes a download
  unless SEB publishes it (O-06).
