-- The SEB edition's own tables (docs/seb/SPEC.md sections 6, 7 and 9; ADRs 0072 to 0076).

-- People are Entra ID accounts. The object id is the stable key; the email can change.
ALTER TABLE app_user ADD COLUMN entra_oid uuid;
ALTER TABLE app_user ADD CONSTRAINT app_user_entra_oid_unique UNIQUE (entra_oid);

-- Roles stay rows with permission sets (ID-09). Entra ID assigns them: each role names the
-- app role value in SEB's Entra app registration that grants it.
ALTER TABLE tenant_role ADD COLUMN entra_app_role character varying(120);
ALTER TABLE tenant_role ADD CONSTRAINT tenant_role_entra_app_role_unique UNIQUE (entra_app_role);
ALTER TABLE platform_role ADD COLUMN entra_app_role character varying(120);
ALTER TABLE platform_role ADD CONSTRAINT platform_role_entra_app_role_unique UNIQUE (entra_app_role);
UPDATE tenant_role SET entra_app_role = 'ComplianceWatch.' || key WHERE is_system;
UPDATE platform_role SET entra_app_role = 'ComplianceWatch.' || key WHERE is_system;

-- A browser session after an Entra ID sign-in. The cookie carries only the id; the
-- authentication ticket is stored here, encrypted by ASP.NET Core data protection.
CREATE TABLE user_session (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES app_user (id),
    ticket bytea NOT NULL,
    created_at timestamp with time zone NOT NULL,
    last_seen_at timestamp with time zone NOT NULL,
    expires_at timestamp with time zone NOT NULL,
    revoked_at timestamp with time zone,
    revoked_reason character varying(64) NOT NULL DEFAULT '',
    ip inet,
    user_agent character varying(400) NOT NULL DEFAULT ''
);
CREATE INDEX user_session_user_idx ON user_session (user_id) WHERE revoked_at IS NULL;

-- A completed step-up: Entra ID proved the person again under the Conditional Access
-- authentication context named in `acrs` (ID-06 as amended). The audit event of a
-- sensitive action references it.
CREATE TABLE step_up_event (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES app_user (id),
    session_id uuid NOT NULL REFERENCES user_session (id),
    acrs character varying(40) NOT NULL,
    auth_time timestamp with time zone NOT NULL,
    created timestamp with time zone NOT NULL
);
CREATE TRIGGER step_up_event_append_only BEFORE UPDATE OR DELETE ON step_up_event
    FOR EACH ROW EXECUTE FUNCTION cw_append_only_guard();
ALTER TABLE audit_event RENAME COLUMN step_up_assertion_id TO step_up_event_id;
ALTER TABLE footprint_history RENAME COLUMN step_up_assertion_id TO step_up_event_id;

-- A machine that calls the API: an agent on Gemini Enterprise Agent Platform, an agent
-- access entry's workload, or an integration. No shared secret exists: the caller presents
-- a token its own platform signed (a Google ID token or an Entra ID access token), and this
-- row binds that issuer and subject to what it may do (ID-10, ACC-03 as amended).
CREATE TABLE machine_principal (
    id uuid PRIMARY KEY,
    kind character varying(16) NOT NULL,           -- kind: agent | agent_access | integration
    name character varying(200) NOT NULL,
    issuer character varying(16) NOT NULL,         -- kind: google | entra
    subject character varying(320) NOT NULL,       -- service account email, or Entra app id
    scopes character varying(32)[] NOT NULL,
    agent_id uuid REFERENCES agent (id),
    agent_access_id uuid REFERENCES agent_access (id),
    created_at timestamp with time zone NOT NULL,
    created_by_id uuid REFERENCES app_user (id),
    revoked_at timestamp with time zone,
    last_used_at timestamp with time zone,
    CONSTRAINT machine_principal_kind CHECK (kind IN ('agent', 'agent_access', 'integration')),
    CONSTRAINT machine_principal_issuer CHECK (issuer IN ('google', 'entra')),
    CONSTRAINT machine_principal_subject_unique UNIQUE (issuer, subject),
    CONSTRAINT machine_principal_agent_bound CHECK ((kind = 'agent') = (agent_id IS NOT NULL)),
    CONSTRAINT machine_principal_entry_bound CHECK ((kind = 'agent_access') = (agent_access_id IS NOT NULL)),
    CONSTRAINT machine_principal_entry_reads_only CHECK (
        kind <> 'agent_access' OR scopes <@ ARRAY['library:read', 'search:read', 'tenant:read', 'upcoming:read']::character varying(32)[])
);
ALTER TABLE login_event ADD COLUMN machine_principal_id uuid REFERENCES machine_principal (id);
ALTER TABLE login_event DROP COLUMN api_key_id;
-- The columns that named an API key now name the machine principal that called.
ALTER TABLE agent_run RENAME COLUMN api_key_id TO machine_principal_id;
ALTER TABLE agent_run ADD CONSTRAINT agent_run_machine_principal_fk FOREIGN KEY (machine_principal_id) REFERENCES machine_principal (id);
ALTER TABLE agent_access_call RENAME COLUMN api_key_id TO machine_principal_id;
ALTER TABLE agent_access_call ADD CONSTRAINT agent_access_call_machine_principal_fk FOREIGN KEY (machine_principal_id) REFERENCES machine_principal (id);

-- Feedback from the people who use the app (FBK-01 to FBK-04). Category and status are
-- vocabularies an admin manages, like every other list (VOC-01).
CREATE TABLE feedback_category (LIKE gap_source INCLUDING ALL);
CREATE TABLE feedback_category_label (LIKE gap_source_label INCLUDING ALL);
ALTER TABLE feedback_category_label ADD CONSTRAINT feedback_category_label_vocabulary_fk
    FOREIGN KEY (vocabulary_id) REFERENCES feedback_category (id) DEFERRABLE INITIALLY DEFERRED;
CREATE TABLE feedback_status (LIKE gap_status INCLUDING ALL);
CREATE TABLE feedback_status_label (LIKE gap_status_label INCLUDING ALL);
ALTER TABLE feedback_status_label ADD CONSTRAINT feedback_status_label_vocabulary_fk
    FOREIGN KEY (vocabulary_id) REFERENCES feedback_status (id) DEFERRABLE INITIALLY DEFERRED;

CREATE TABLE feedback (
    id uuid PRIMARY KEY,
    number integer GENERATED ALWAYS AS IDENTITY UNIQUE,
    category_id uuid NOT NULL REFERENCES feedback_category (id),
    status_id uuid NOT NULL REFERENCES feedback_status (id),
    title character varying(200) NOT NULL,
    description text NOT NULL,
    page_path character varying(500) NOT NULL DEFAULT '',
    app_version character varying(64) NOT NULL DEFAULT '',
    user_agent character varying(400) NOT NULL DEFAULT '',
    created_by_id uuid NOT NULL REFERENCES app_user (id),
    created_at timestamp with time zone NOT NULL,
    response text NOT NULL DEFAULT '',
    responded_by_id uuid REFERENCES app_user (id),
    responded_at timestamp with time zone,
    version integer NOT NULL DEFAULT 1,
    CONSTRAINT feedback_title_not_blank CHECK (btrim(title) <> ''),
    CONSTRAINT feedback_description_length CHECK (char_length(description) BETWEEN 1 AND 5000)
);
CREATE INDEX feedback_created_by_idx ON feedback (created_by_id, created_at DESC);
CREATE INDEX feedback_status_idx ON feedback (status_id, created_at DESC);

INSERT INTO feedback_category (id, key, kind, usage_note, sort_order, active, is_system, is_default, created, version) VALUES
 ('f0000000-0000-4000-8000-000000000101', 'idea', NULL, 'Something new the app could do.', 0, true, true, true, now(), 1),
 ('f0000000-0000-4000-8000-000000000102', 'improvement', NULL, 'Something the app does that could work better.', 1, true, true, false, now(), 1),
 ('f0000000-0000-4000-8000-000000000103', 'bug', NULL, 'Something that looks wrong or does not work.', 2, true, true, false, now(), 1);
INSERT INTO feedback_category_label (id, language, text, is_original, is_machine, vocabulary_id) VALUES
 ('f0000000-0000-4000-8000-000000000111', 'en', 'Idea', true, false, 'f0000000-0000-4000-8000-000000000101'),
 ('f0000000-0000-4000-8000-000000000112', 'sv', 'Idé', false, false, 'f0000000-0000-4000-8000-000000000101'),
 ('f0000000-0000-4000-8000-000000000113', 'en', 'Improvement', true, false, 'f0000000-0000-4000-8000-000000000102'),
 ('f0000000-0000-4000-8000-000000000114', 'sv', 'Förbättring', false, false, 'f0000000-0000-4000-8000-000000000102'),
 ('f0000000-0000-4000-8000-000000000115', 'en', 'Something looks wrong', true, false, 'f0000000-0000-4000-8000-000000000103'),
 ('f0000000-0000-4000-8000-000000000116', 'sv', 'Något ser fel ut', false, false, 'f0000000-0000-4000-8000-000000000103');
-- The status kinds are fixed categories (open, closed); the statuses inside them are rows.
INSERT INTO feedback_status (id, key, kind, usage_note, sort_order, active, is_system, is_default, created, version) VALUES
 ('f0000000-0000-4000-8000-000000000201', 'new', 'open', 'Sent and not looked at yet.', 0, true, true, true, now(), 1),
 ('f0000000-0000-4000-8000-000000000202', 'under_review', 'open', 'The product team is looking at it.', 1, true, true, false, now(), 1),
 ('f0000000-0000-4000-8000-000000000203', 'planned', 'open', 'Accepted and planned for a release.', 2, true, true, false, now(), 1),
 ('f0000000-0000-4000-8000-000000000204', 'done', 'closed', 'Released or fixed.', 3, true, true, false, now(), 1),
 ('f0000000-0000-4000-8000-000000000205', 'declined', 'closed', 'Not planned, with a reason in the response.', 4, true, true, false, now(), 1);
INSERT INTO feedback_status_label (id, language, text, is_original, is_machine, vocabulary_id) VALUES
 ('f0000000-0000-4000-8000-000000000211', 'en', 'New', true, false, 'f0000000-0000-4000-8000-000000000201'),
 ('f0000000-0000-4000-8000-000000000212', 'sv', 'Ny', false, false, 'f0000000-0000-4000-8000-000000000201'),
 ('f0000000-0000-4000-8000-000000000213', 'en', 'Under review', true, false, 'f0000000-0000-4000-8000-000000000202'),
 ('f0000000-0000-4000-8000-000000000214', 'sv', 'Granskas', false, false, 'f0000000-0000-4000-8000-000000000202'),
 ('f0000000-0000-4000-8000-000000000215', 'en', 'Planned', true, false, 'f0000000-0000-4000-8000-000000000203'),
 ('f0000000-0000-4000-8000-000000000216', 'sv', 'Planerad', false, false, 'f0000000-0000-4000-8000-000000000203'),
 ('f0000000-0000-4000-8000-000000000217', 'en', 'Done', true, false, 'f0000000-0000-4000-8000-000000000204'),
 ('f0000000-0000-4000-8000-000000000218', 'sv', 'Klar', false, false, 'f0000000-0000-4000-8000-000000000204'),
 ('f0000000-0000-4000-8000-000000000219', 'en', 'Declined', true, false, 'f0000000-0000-4000-8000-000000000205'),
 ('f0000000-0000-4000-8000-00000000021a', 'sv', 'Avböjd', false, false, 'f0000000-0000-4000-8000-000000000205');

-- One bank with many people: the single-role mode (D-136) ends and the PRD's matrix of seven
-- system roles applies, each assigned through its Entra app role. Reader is the default.
UPDATE tenant_role SET active = true, is_default = (key = 'reader') WHERE is_system;
UPDATE tenant_role SET permissions = '{agent_access.manage,agents.manage,ai_log.read,audit.read,cases.read,comments.write,exports.create,footprint.approve,footprint.request,integrations.manage,library.read,members.manage,problems.report,register.read,reports.read,roadmap.read,roles.manage,search.use,security.manage,vocab.manage,watch.read,workflow.manage}'
    WHERE is_system AND key = 'admin';
-- Personal access tokens are gone: a person's own Entra ID token replaces them (ACC-03 as amended).
UPDATE tenant_role SET permissions = array_remove(permissions, 'tokens.create');
-- No tenants to manage and no vendor support access to grant inside SEB.
UPDATE platform_role SET permissions = array_remove(array_remove(permissions, 'support_access.grant'), 'tenants.manage');

-- Everyone sends feedback; the admin role triages it (section 6 of the PRD as amended).
UPDATE tenant_role SET permissions = array_append(permissions, 'feedback.create') WHERE is_system;
UPDATE tenant_role SET permissions = array_append(permissions, 'feedback.manage') WHERE is_system AND key = 'admin';

-- The organisation row exists from the start; an admin edits its settings.
INSERT INTO organisation (id, name, timezone, ai_enabled, reminder_days_before, review_reminder_days_before,
    escalate_after_days, escalate_to_role, digest_weekday, triage_target_hours, created)
VALUES ('5eb00000-0000-4000-8000-000000000001', 'SEB', 'Europe/Stockholm', true, '{30,7,1}', '{30,7}', 3,
    'department_head', 'monday', 48, now());

-- cw_app reads and writes rows; it owns nothing (playbook 14).
GRANT USAGE ON SCHEMA public TO cw_app;
GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO cw_app;
GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO cw_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO cw_app;
ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO cw_app;

-- ASP.NET Core data protection keys: they encrypt the session tickets. Every API instance
-- reads the same ring. In production each key's XML is encrypted by Cloud KMS before it is
-- stored here, so a database reader cannot decrypt a session (ADR 0072).
CREATE TABLE data_protection_key (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    friendly_name text,
    xml text
);
GRANT SELECT, INSERT ON data_protection_key TO cw_app;
