-- The outbox waits between two deliveries of an event whose handler failed (playbook 4.3, 4.7).
-- next_attempt_at is delivery state, like attempts and last_error, so cw_outbox_guard lets
-- the worker change it. Null means the event may be delivered now.
ALTER TABLE outbox_event ADD COLUMN next_attempt_at timestamp with time zone;
