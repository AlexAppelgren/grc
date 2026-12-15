-- Where a person's "Decide all" run stands (REG-01, D-42): one row per person, replaced by
-- their next run. Django held this in the Redis cache; the SEB edition has no Redis, so it
-- lives here and commits with each chunk of answers it reports. It is a working state, not
-- a record: every answer the run sets is audited on its own, and the run's start and any
-- stop are audit events. The reason is held only while the run is running.
CREATE TABLE register_decide_all_run (
    user_id uuid PRIMARY KEY REFERENCES app_user (id),
    run_id uuid NOT NULL,
    state jsonb NOT NULL,
    reason text NOT NULL DEFAULT '',
    remaining uuid[] NOT NULL DEFAULT '{}',
    updated_at timestamp with time zone NOT NULL
);
