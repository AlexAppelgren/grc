-- A retried model-call log answers the row its first attempt wrote (AGT-01, AUD-02): an agent
-- sends one Idempotency-Key per model call, the same on every retry of that call, and the key
-- is unique within its run. Empty on every row logged without one: the app's own model calls
-- and the call behind an agent's decision. ai_generation is not append-only (a person reviews
-- a row), and cw_app already holds its privileges on both tables.
ALTER TABLE ai_generation ADD COLUMN idempotency_key character varying(200) NOT NULL DEFAULT '';
CREATE UNIQUE INDEX ai_generation_idempotency_unique ON ai_generation (agent_run_id, idempotency_key) WHERE idempotency_key <> '';
-- One principal's fetches by when they were asked for: the flags of the pages it read, for
-- a write of its own that names no run (AGT-07).
CREATE INDEX source_fetch_principal_idx ON source_fetch (machine_principal_id, requested_at);
