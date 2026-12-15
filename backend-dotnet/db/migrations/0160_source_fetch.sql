-- The source gateway (AGT-07, D-157, ADR 0077): every page a research agent reads from the
-- outside is asked for here and fetched by the worker's fetcher, which has no model in it.
-- An operational queue and a short cache, not a ledger: a row moves queued -> fetching -> done,
-- refused or failed, and whole rows older than FETCH_RETENTION_DAYS are deleted by the daily
-- job. What must last is in audit_event (source_fetch.requested, source_fetch.finished), which
-- names the address and the outcome and never the page. The text is public regulator content.
CREATE TABLE source_fetch (
    id uuid PRIMARY KEY,
    agent_run_id uuid NOT NULL REFERENCES agent_run (id),
    machine_principal_id uuid NOT NULL REFERENCES machine_principal (id),
    -- The address asked for, normalised (https, lower-case host, no fragment); for a refused
    -- address, what was sent with any credentials removed.
    url character varying(2000) NOT NULL,
    -- The address the page came from after redirects; null until one answered.
    final_url character varying(2000),
    status character varying(16) NOT NULL,
    -- Why a fetch was refused or failed: a stable code, never a message or a trace.
    reason_code character varying(64) NOT NULL DEFAULT '',
    http_status integer,
    content_type character varying(200) NOT NULL DEFAULT '',
    -- SHA-256 of the body as received, in hex.
    sha256 character varying(64) NOT NULL DEFAULT '',
    -- The visible text, normalised and cut at FETCH_MAX_CHARS.
    text text NOT NULL DEFAULT '',
    -- Schema SourceFetchLinks: a JSON array of strings, each an https address on the allowlist.
    links jsonb NOT NULL DEFAULT '[]',
    risk_flags character varying(40)[] NOT NULL DEFAULT '{}',
    truncated boolean NOT NULL DEFAULT false,
    -- The earlier fetch this one was answered from without going out.
    served_from_id uuid REFERENCES source_fetch (id) ON DELETE SET NULL,
    idempotency_key character varying(64) NOT NULL DEFAULT '',
    requested_at timestamp with time zone NOT NULL,
    started_at timestamp with time zone,
    finished_at timestamp with time zone,
    CONSTRAINT source_fetch_status_kind CHECK (status IN ('queued', 'fetching', 'done', 'refused', 'failed')),
    CONSTRAINT source_fetch_links_array CHECK (jsonb_typeof(links) = 'array'),
    CONSTRAINT source_fetch_reason_when_stopped CHECK ((status IN ('refused', 'failed')) = (reason_code <> '')),
    CONSTRAINT source_fetch_finished_when_ended CHECK ((status IN ('done', 'refused', 'failed')) = (finished_at IS NOT NULL))
);
-- The queue, oldest first.
CREATE INDEX source_fetch_queue_idx ON source_fetch (requested_at, id) WHERE status = 'queued';
-- Fetches under way, for the fetcher's check on ones that never came back.
CREATE INDEX source_fetch_fetching_idx ON source_fetch (started_at) WHERE status = 'fetching';
-- The cache: the newest fetch of an address that went out and ended done.
CREATE INDEX source_fetch_cache_idx ON source_fetch (url, finished_at DESC) WHERE status = 'done' AND served_from_id IS NULL;
-- A run's fetches, counted against its budget.
CREATE INDEX source_fetch_run_idx ON source_fetch (agent_run_id);
-- The daily deletion.
CREATE INDEX source_fetch_requested_idx ON source_fetch (requested_at);
-- A retried request answers the fetch it already asked for.
CREATE UNIQUE INDEX source_fetch_idempotency_unique ON source_fetch (machine_principal_id, idempotency_key) WHERE idempotency_key <> '';
CREATE INDEX source_fetch_served_from_idx ON source_fetch (served_from_id) WHERE served_from_id IS NOT NULL;

GRANT SELECT, INSERT, UPDATE, DELETE ON source_fetch TO cw_app;
