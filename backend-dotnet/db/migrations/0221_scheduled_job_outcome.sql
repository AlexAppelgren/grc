-- What each scheduled job's runs did, for the system health read: outbox_cursor holds one
-- row per job by name, and `updated` is when its last run started. A success leaves the last
-- error in place, so the row says when the job last worked and how it last failed.
ALTER TABLE outbox_cursor
    ADD COLUMN last_ok_at timestamp with time zone,
    ADD COLUMN last_error character varying(200) NOT NULL DEFAULT '',
    ADD COLUMN last_error_at timestamp with time zone;
