-- One regulatory scope change waits for a decision at a time (FP-02, FP-S6). The Django
-- edition held this as a partial unique constraint per tenant; with one organisation it is
-- one pending row in the table. Two requests filed at once: the second is refused as 409
-- request_pending by the constraint's name.
CREATE UNIQUE INDEX footprint_change_request_one_pending ON footprint_change_request ((true)) WHERE status = 'pending';
