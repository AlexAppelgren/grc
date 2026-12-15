-- Approve all (PRO-02, D-128): one reviewer's run, read by the API and written by the worker,
-- which run as separate processes. Django kept this in its shared cache; here it is one row
-- per reviewer, replaced by the next run. Progress, not a ledger: nothing else reads it.
CREATE TABLE proposal_approve_all_run (
    user_id uuid PRIMARY KEY REFERENCES app_user(id),
    status character varying(16) NOT NULL CHECK (status IN ('running', 'finished')),
    total integer NOT NULL CHECK (total >= 0),
    approved integer NOT NULL CHECK (approved >= 0),
    refused integer NOT NULL CHECK (refused >= 0),
    refusals jsonb NOT NULL DEFAULT '[]',
    started_at timestamp with time zone NOT NULL,
    updated_at timestamp with time zone NOT NULL
);
