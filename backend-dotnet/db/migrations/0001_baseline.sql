-- Baseline schema of the SEB edition, derived from the Django schema by
-- db/tools/derive_baseline.py (ADR 0071). Review changes here, never in the tool output alone.
SET check_function_bodies = false;
CREATE EXTENSION IF NOT EXISTS citext;
CREATE EXTENSION IF NOT EXISTS pg_trgm;
CREATE EXTENSION IF NOT EXISTS vector;
CREATE FUNCTION public.cw_agent_key_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF NEW.key IS DISTINCT FROM OLD.key THEN
        RAISE EXCEPTION 'agent.key never changes: % refused', NEW.key USING ERRCODE = 'raise_exception';
    END IF;
    IF NEW.scope IS DISTINCT FROM OLD.scope THEN
        RAISE EXCEPTION 'agent.scope never changes: % refused', NEW.key USING ERRCODE = 'raise_exception';
    END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION public.cw_agent_run_version_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF NEW.agent_version_id IS DISTINCT FROM OLD.agent_version_id THEN
        RAISE EXCEPTION 'agent_run.agent_version_id is written when the run opens and never changes'
            USING ERRCODE = 'raise_exception';
    END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION public.cw_agent_version_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF current_setting('cw.maintenance', true) = 'on' AND session_user = 'cw_migrator' THEN
        IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
        RETURN NEW;
    END IF;
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'agent_version is append-only: DELETE refused' USING ERRCODE = 'raise_exception';
    END IF;
    IF OLD.retired_at IS NOT NULL OR to_jsonb(NEW) - 'retired_at' IS DISTINCT FROM to_jsonb(OLD) - 'retired_at' THEN
        RAISE EXCEPTION 'agent_version is append-only: only retiring a version, once, is allowed'
            USING ERRCODE = 'raise_exception';
    END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION public.cw_append_only_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF current_setting('cw.maintenance', true) = 'on' AND session_user = 'cw_migrator' THEN
        IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
        RETURN NEW;
    END IF;
    RAISE EXCEPTION '% is append-only: % refused (only a migration may set cw.maintenance to state a conscious fix)',
        TG_TABLE_NAME, TG_OP USING ERRCODE = 'raise_exception';
END;
$$;
CREATE FUNCTION public.cw_gap_accepted_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF NEW.accepted_by_id IS NULL AND EXISTS (
        SELECT 1 FROM gap_status s WHERE s.id = NEW.status_id AND s.kind = 'risk_accepted'
    ) THEN
        RAISE EXCEPTION 'gap: a risk_accepted status needs an acceptance by a second person'
            USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END $$;
CREATE FUNCTION public.cw_instrument_level_kind_not_standard_with_provisions() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF NEW.kind = 'standard' AND OLD.kind IS DISTINCT FROM 'standard' AND EXISTS (
        SELECT 1 FROM provision JOIN instrument ON instrument.id = provision.instrument_id
        WHERE instrument.level_id = NEW.id
    ) THEN
        RAISE EXCEPTION 'provision_not_under_standard: level % refused the kind standard, because provisions sit under it', NEW.key
            USING ERRCODE = 'check_violation', CONSTRAINT = 'provision_not_under_standard';
    END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION public.cw_instrument_level_not_standard_with_provisions() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF NEW.level_id IS DISTINCT FROM OLD.level_id
        AND EXISTS (SELECT 1 FROM instrument_level WHERE id = NEW.level_id AND kind = 'standard')
        AND EXISTS (SELECT 1 FROM provision WHERE instrument_id = NEW.id) THEN
        RAISE EXCEPTION 'provision_not_under_standard: % refused the standard level, because it holds provisions', NEW.stable_key
            USING ERRCODE = 'check_violation', CONSTRAINT = 'provision_not_under_standard';
    END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION public.cw_library_door_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
DECLARE
    door text := current_setting('cw.library_door', true);
BEGIN
    IF session_user = 'cw_migrator' OR door = ANY (TG_ARGV) THEN
        RETURN NULL;
    END IF;
    RAISE EXCEPTION 'library door: % on % refused: the door open is %, and % accepts only %. A library row changes only through a door (PRO-01, ADR 0058).',
        TG_OP, TG_TABLE_NAME, coalesce(nullif(door, ''), 'none'), TG_TABLE_NAME, array_to_string(TG_ARGV, ', ')
        USING ERRCODE = 'insufficient_privilege';
END;
$$;
CREATE FUNCTION public.cw_org_unit_entity_term_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF NEW.entity_term_id IS NOT NULL AND NOT EXISTS (
        SELECT 1 FROM taxonomy_term t JOIN term_dimension d ON d.id = t.dimension_id
        WHERE t.id = NEW.entity_term_id AND d.key = 'legal_entity'
    ) THEN
        RAISE EXCEPTION 'org_unit.entity_term must be a term of the legal_entity dimension'
            USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END $$;
CREATE FUNCTION public.cw_outbox_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF current_setting('cw.maintenance', true) = 'on' AND session_user = 'cw_migrator' THEN
        IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
        RETURN NEW;
    END IF;
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'outbox_event is append-only: DELETE refused' USING ERRCODE = 'raise_exception';
    END IF;
    IF NEW.id IS DISTINCT FROM OLD.id
       OR NEW.audit_event_id IS DISTINCT FROM OLD.audit_event_id
       OR NEW.topic IS DISTINCT FROM OLD.topic
       OR NEW.payload IS DISTINCT FROM OLD.payload
       OR NEW.created IS DISTINCT FROM OLD.created THEN
        RAISE EXCEPTION 'outbox_event payload is append-only: only delivery state may change'
            USING ERRCODE = 'raise_exception';
    END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION public.cw_proposal_batch_row_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF current_setting('cw.maintenance', true) = 'on' AND session_user = 'cw_migrator' THEN
        IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
        RETURN NEW;
    END IF;
    IF TG_OP = 'DELETE' THEN
        RAISE EXCEPTION 'proposal_batch_row is append-only: DELETE refused' USING ERRCODE = 'raise_exception';
    END IF;
    IF NEW.id IS DISTINCT FROM OLD.id
       OR NEW.proposal_id IS DISTINCT FROM OLD.proposal_id
       OR NEW.subject_type IS DISTINCT FROM OLD.subject_type
       OR NEW.subject_id IS DISTINCT FROM OLD.subject_id
       OR NEW.before IS DISTINCT FROM OLD.before
       OR NEW.after IS DISTINCT FROM OLD.after
       OR NEW.created_at IS DISTINCT FROM OLD.created_at THEN
        RAISE EXCEPTION 'proposal_batch_row is written once: only its decision may change'
            USING ERRCODE = 'raise_exception';
    END IF;
    IF OLD.decision <> 'pending' OR NEW.decision = 'pending' THEN
        RAISE EXCEPTION 'proposal_batch_row % is already decided or not being decided: a decision is made once', OLD.id
            USING ERRCODE = 'raise_exception';
    END IF;
    IF NEW.decided_by_id IS NOT NULL AND EXISTS (
        SELECT 1 FROM proposal p WHERE p.id = NEW.proposal_id AND p.proposed_by_user_id = NEW.decided_by_id
    ) THEN
        RAISE EXCEPTION 'proposal_batch_row %: four eyes: the batch''s proposer cannot decide its rows', OLD.id
            USING ERRCODE = 'raise_exception';
    END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION public.cw_provision_not_under_standard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
DECLARE
    level_kind text;
BEGIN
    SELECT instrument_level.kind INTO level_kind
    FROM instrument
    JOIN instrument_level ON instrument_level.id = instrument.level_id
    WHERE instrument.id = NEW.instrument_id;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'provision_not_under_standard: % refused, because its instrument is not visible from this zone', NEW.stable_key
            USING ERRCODE = 'check_violation', CONSTRAINT = 'provision_not_under_standard';
    END IF;
    IF level_kind = 'standard' THEN
        RAISE EXCEPTION 'provision_not_under_standard: % refused, because the text of a standard is licensed and never held here', NEW.stable_key
            USING ERRCODE = 'check_violation', CONSTRAINT = 'provision_not_under_standard';
    END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION public.cw_register_entry_legal_entity_guard() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM org_unit u WHERE u.id = NEW.org_unit_id AND u.kind = 'legal_entity'
    ) THEN
        RAISE EXCEPTION 'register_entry.org_unit must be a legal entity'
            USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END $$;
CREATE FUNCTION public.cw_tenant_agent_fence() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
    IF TG_OP = 'DELETE' THEN
        IF current_setting('cw.maintenance', true) = 'on' AND session_user = 'cw_migrator' THEN RETURN OLD; END IF;
        RAISE EXCEPTION 'tenant_agent is paused, never deleted: DELETE refused' USING ERRCODE = 'raise_exception';
    END IF;
    IF (TG_OP = 'INSERT' OR NEW.agent_id IS DISTINCT FROM OLD.agent_id) AND NOT EXISTS (
        SELECT 1 FROM agent a WHERE a.id = NEW.agent_id AND a.scope = 'tenant' AND a.tenant_configurable
    ) THEN
        RAISE EXCEPTION 'tenant_agent refused: agent % is a library agent or not configurable by the organisation', NEW.agent_id
            USING ERRCODE = 'check_violation';
    END IF;
    RETURN NEW;
END;
$$;
CREATE FUNCTION public.taxonomy_entry_admits(p_entry uuid, p_terms uuid[]) RETURNS boolean
    LANGUAGE sql STABLE
    AS $$
    SELECT taxonomy_in_footprint(p_terms)
        AND NOT (s.narrowed AND cardinality(s.terms) = 0)
        AND taxonomy_scope_admits(p_terms, g.terms, g.dimensions, g.allowed)
    FROM taxonomy_entry_scope(p_entry) AS s, taxonomy_term_map_guard(s.terms) AS g
$$;
CREATE FUNCTION public.taxonomy_entry_scope(p_entry uuid, OUT narrowed boolean, OUT terms uuid[]) RETURNS record
    LANGUAGE sql STABLE
    AS $$
    WITH RECURSIVE units AS (
        SELECT u.id FROM agent_access_department ad
        JOIN org_unit u ON u.id = ad.department_id AND u.active
        WHERE ad.agent_access_id = p_entry
        UNION
        SELECT c.id FROM org_unit c JOIN units ON c.parent_id = units.id WHERE c.active
    ),
    products AS (
        SELECT p.id FROM tenant_product p
        WHERE p.status <> 'retired' AND (
            p.org_unit_id IN (SELECT id FROM units)
            OR p.id IN (SELECT ap.product_id FROM agent_access_product ap WHERE ap.agent_access_id = p_entry)
        )
    ),
    named AS (
        SELECT NOT EXISTS (SELECT 1 FROM agent_access a WHERE a.id = p_entry AND a.active)
            OR EXISTS (SELECT 1 FROM agent_access_department ad WHERE ad.agent_access_id = p_entry)
            OR EXISTS (SELECT 1 FROM agent_access_product ap WHERE ap.agent_access_id = p_entry) AS any_named
    )
    SELECT named.any_named, coalesce((
        SELECT array_agg(f.term_id ORDER BY f.term_id) FROM footprint_term f
        WHERE NOT named.any_named OR f.term_id IN (
            SELECT pt.term_id FROM tenant_product_term pt WHERE pt.product_id IN (SELECT id FROM products)
        )
    ), '{}')
    FROM named
$$;
CREATE FUNCTION public.taxonomy_footprint_guard(OUT terms uuid[], OUT dimensions uuid[], OUT allowed uuid[]) RETURNS record
    LANGUAGE sql STABLE
    AS $$
    SELECT
        coalesce(array_agg(t.id ORDER BY t.id), '{}'),
        coalesce(array_agg(t.dimension_id ORDER BY t.id), '{}'),
        coalesce((SELECT array_agg(f.term_id) FROM footprint_term f), '{}')
    FROM term_dimension d
    JOIN taxonomy_term t ON t.dimension_id = d.id
    WHERE d.active AND (d.restricts_footprint OR d.kind = 'opt_in') AND (
        d.kind = 'opt_in' OR EXISTS (
            SELECT 1 FROM footprint_term f
            JOIN taxonomy_term t2 ON t2.id = f.term_id
            WHERE t2.dimension_id = d.id
        )
    )
$$;
CREATE FUNCTION public.taxonomy_in_footprint(p_terms uuid[]) RETURNS boolean
    LANGUAGE sql STABLE
    AS $$
    SELECT taxonomy_scope_admits(p_terms, g.terms, g.dimensions, g.allowed)
    FROM taxonomy_footprint_guard() AS g
$$;
CREATE FUNCTION public.taxonomy_scope_admits(p_terms uuid[], p_guard_terms uuid[], p_guard_dimensions uuid[], p_allowed uuid[]) RETURNS boolean
    LANGUAGE plpgsql IMMUTABLE
    AS $$
DECLARE
    term uuid;
    slot int;
    wanting uuid[] := '{}';  -- guarded dimensions the record carries terms in
    met uuid[] := '{}';      -- those among them where the footprint names one of its terms
BEGIN
    FOREACH term IN ARRAY coalesce(p_terms, '{}') LOOP
        slot := array_position(p_guard_terms, term);
        CONTINUE WHEN slot IS NULL;
        wanting := wanting || p_guard_dimensions[slot];
        IF term = ANY(p_allowed) THEN
            met := met || p_guard_dimensions[slot];
        END IF;
    END LOOP;
    RETURN wanting <@ met;
END
$$;
CREATE FUNCTION public.taxonomy_term_map_guard(p_allowed uuid[], OUT terms uuid[], OUT dimensions uuid[], OUT allowed uuid[]) RETURNS record
    LANGUAGE sql STABLE
    AS $$
    SELECT
        coalesce(array_agg(t.id ORDER BY t.id), '{}'),
        coalesce(array_agg(t.dimension_id ORDER BY t.id), '{}'),
        coalesce(p_allowed, '{}')
    FROM term_dimension d
    JOIN taxonomy_term t ON t.dimension_id = d.id
    WHERE d.active AND (d.restricts_footprint OR d.kind = 'opt_in') AND (
        d.kind = 'opt_in' OR EXISTS (
            SELECT 1 FROM taxonomy_term t2 WHERE t2.id = ANY(p_allowed) AND t2.dimension_id = d.id
        )
    )
$$;
CREATE TABLE public.action (
    id uuid NOT NULL,
    title text NOT NULL,
    due_date date NOT NULL,
    done_at timestamp with time zone,
    created_at timestamp with time zone NOT NULL,
    removed_at timestamp with time zone,
    version integer NOT NULL,
    created_by_id uuid NOT NULL,
    done_by_id uuid,
    owner_id uuid NOT NULL,
    removed_by_id uuid,
    case_id uuid NOT NULL,
    CONSTRAINT action_done_names_a_person CHECK ((((done_at IS NULL) AND (done_by_id IS NULL)) OR ((done_at IS NOT NULL) AND (done_by_id IS NOT NULL)))),
    CONSTRAINT action_has_a_title CHECK ((NOT (title = ''::text))),
    CONSTRAINT action_removal_names_a_person CHECK ((((removed_at IS NULL) AND (removed_by_id IS NULL)) OR ((removed_at IS NOT NULL) AND (removed_by_id IS NOT NULL)))),
    CONSTRAINT action_version_check CHECK ((version >= 0))
);
CREATE TABLE public.agent (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(16) NOT NULL,
    description text NOT NULL,
    active boolean NOT NULL,
    current_version integer NOT NULL,
    scope character varying(16) NOT NULL,
    tenant_configurable boolean NOT NULL,
    runtime character varying(16) NOT NULL,
    default_cadence character varying(16) NOT NULL,
    writes_to character varying(16) NOT NULL,
    platform_scope jsonb,
    platform_monthly_budget numeric(10,2),
    platform_effort character varying(16) NOT NULL,
    platform_model character varying(64) NOT NULL,
    CONSTRAINT agent_current_version_check CHECK ((current_version >= 0)),
    CONSTRAINT agent_platform_not_tenant_configurable CHECK ((NOT (((scope)::text = 'platform'::text) AND tenant_configurable))),
    CONSTRAINT agent_tenant_carries_no_platform_settings CHECK (((NOT ((scope)::text = 'tenant'::text)) OR (((platform_effort)::text = ''::text) AND ((platform_model)::text = ''::text) AND (platform_monthly_budget IS NULL) AND (platform_scope IS NULL) AND ((writes_to)::text = 'tenant'::text))))
);
CREATE TABLE public.agent_access (
    id uuid NOT NULL,
    name character varying(200) NOT NULL,
    purpose text NOT NULL,
    tenant_reach boolean NOT NULL,
    active boolean NOT NULL,
    revoked_at timestamp with time zone,
    created_at timestamp with time zone NOT NULL,
    version integer NOT NULL,
    created_by_id uuid NOT NULL,
    owner_team_id uuid NOT NULL,
    revoked_by_id uuid,
    CONSTRAINT agent_access_revoked_is_inactive CHECK (((active AND (revoked_at IS NULL) AND (revoked_by_id IS NULL)) OR ((NOT active) AND (revoked_at IS NOT NULL)))),
    CONSTRAINT agent_access_version_check CHECK ((version >= 0))
);
CREATE TABLE public.agent_access_call (
    id uuid NOT NULL,
    tool character varying(120) NOT NULL,
    filters jsonb NOT NULL,
    record_count integer,
    scopes character varying(32)[] NOT NULL,
    scope_narrowed boolean NOT NULL,
    scope_terms jsonb NOT NULL,
    duration_ms integer NOT NULL,
    status smallint NOT NULL,
    at timestamp with time zone NOT NULL,
    acting_user_id uuid,
    agent_access_id uuid,
    api_key_id uuid NOT NULL,
    CONSTRAINT agent_access_call_duration_ms_check CHECK ((duration_ms >= 0)),
    CONSTRAINT agent_access_call_record_count_check CHECK ((record_count >= 0)),
    CONSTRAINT agent_access_call_status_check CHECK ((status >= 0))
);
CREATE TABLE public.agent_access_department (
    id uuid NOT NULL,
    agent_access_id uuid NOT NULL,
    department_id uuid NOT NULL
);
CREATE TABLE public.agent_access_product (
    id uuid NOT NULL,
    agent_access_id uuid NOT NULL,
    product_id uuid NOT NULL
);
CREATE TABLE public.agent_run (
    id uuid NOT NULL,
    trigger character varying(16) NOT NULL,
    started_at timestamp with time zone NOT NULL,
    finished_at timestamp with time zone,
    status character varying(16) NOT NULL,
    model character varying(120) NOT NULL,
    pipeline_version character varying(40) NOT NULL,
    stats jsonb NOT NULL,
    output_ref character varying(500) NOT NULL,
    error text NOT NULL,
    idempotency_key character varying(200) NOT NULL,
    external_session_id character varying(200) NOT NULL,
    budget_limit numeric(10,2),
    scope jsonb NOT NULL,
    interrupted_at timestamp with time zone,
    cost numeric(10,4),
    tokens_in bigint,
    tokens_out bigint,
    agent_id uuid NOT NULL,
    agent_version_id uuid,
    research_request_id uuid,
    tenant_agent_id uuid,
    api_key_id uuid,
    interrupted_by_id uuid,
    requested_by_id uuid,
    CONSTRAINT agent_run_api_run_has_a_key CHECK (((api_key_id IS NOT NULL) OR (NOT ((trigger)::text = 'api'::text))))
);
CREATE TABLE public.agent_version (
    id uuid NOT NULL,
    version_number integer NOT NULL,
    model character varying(120) NOT NULL,
    prompt_path character varying(300) NOT NULL,
    tools jsonb NOT NULL,
    change_note text NOT NULL,
    published_at timestamp with time zone NOT NULL,
    retired_at timestamp with time zone,
    agent_id uuid NOT NULL,
    published_by_id uuid,
    CONSTRAINT agent_version_version_number_check CHECK ((version_number >= 0))
);
CREATE TABLE public.ai_generation (
    id uuid NOT NULL,
    purpose character varying(32) NOT NULL,
    subject_type character varying(32) NOT NULL,
    subject_id uuid,
    model character varying(200) NOT NULL,
    model_version character varying(120) NOT NULL,
    model_metadata_reported_by_agent boolean NOT NULL,
    prompt_template character varying(200) NOT NULL,
    prompt_hash character varying(128) NOT NULL,
    output text NOT NULL,
    citations jsonb NOT NULL,
    status character varying(16) NOT NULL,
    reviewed_at timestamp with time zone,
    input_tokens integer NOT NULL,
    output_tokens integer NOT NULL,
    stop_reason character varying(64) NOT NULL,
    cost_minor integer NOT NULL,
    feedback character varying(16) NOT NULL,
    feedback_note text NOT NULL,
    created_at timestamp with time zone NOT NULL,
    agent_run_id uuid,
    asker_id uuid,
    reviewed_by_id uuid,
    CONSTRAINT ai_generation_agent_review_names_its_run CHECK (((NOT ((purpose)::text = 'agent_review'::text)) OR ((agent_run_id IS NOT NULL) AND model_metadata_reported_by_agent AND (subject_id IS NOT NULL) AND (NOT ((subject_type)::text = ''::text))))),
    CONSTRAINT ai_generation_cost_minor_check CHECK ((cost_minor >= 0)),
    CONSTRAINT ai_generation_input_tokens_check CHECK ((input_tokens >= 0)),
    CONSTRAINT ai_generation_output_tokens_check CHECK ((output_tokens >= 0)),
    CONSTRAINT ai_generation_review_names_a_person CHECK ((((reviewed_at IS NULL) AND (reviewed_by_id IS NULL)) OR ((reviewed_at IS NOT NULL) AND (reviewed_by_id IS NOT NULL))))
);
CREATE TABLE public.app_user (
    id uuid NOT NULL,
    email public.citext NOT NULL,
    name character varying(200) NOT NULL,
    status character varying(16) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    last_seen_at timestamp with time zone,
    deactivated_at timestamp with time zone,
    locale_id uuid
);
CREATE TABLE public.audit_event (
    id uuid NOT NULL,
    actor_type character varying(16) NOT NULL,
    actor_id uuid,
    actor_label character varying(200) NOT NULL,
    action character varying(100) NOT NULL,
    subject_type character varying(64) NOT NULL,
    subject_id uuid,
    subject_title character varying(500) NOT NULL,
    summary character varying(1000) NOT NULL,
    before jsonb NOT NULL,
    after jsonb NOT NULL,
    step_up_assertion_id uuid,
    request_id character varying(128) NOT NULL,
    created timestamp with time zone NOT NULL
);
CREATE TABLE public.authority (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    short_name character varying(40) NOT NULL,
    name character varying(200) NOT NULL,
    url character varying(2000) NOT NULL,
    jurisdiction_id uuid NOT NULL
);
CREATE TABLE public.briefing (
    id uuid NOT NULL,
    week_start date NOT NULL,
    generated_at timestamp with time zone NOT NULL,
    email_sent_at timestamp with time zone
);
CREATE TABLE public.briefing_item (
    id uuid NOT NULL,
    rank integer NOT NULL,
    briefing_id uuid NOT NULL,
    case_id uuid NOT NULL,
    CONSTRAINT briefing_item_rank_check CHECK ((rank >= 0))
);
CREATE TABLE public.calendar_feed (
    id uuid NOT NULL,
    token_prefix character varying(16) NOT NULL,
    token_hash character varying(64) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    last_used_at timestamp with time zone,
    revoked_at timestamp with time zone,
    user_id uuid NOT NULL
);
CREATE TABLE public.case_obligation_link (
    id uuid NOT NULL,
    decision character varying(16) NOT NULL,
    decided_at timestamp with time zone NOT NULL,
    decided_by_id uuid,
    obligation_id uuid NOT NULL,
    case_id uuid NOT NULL
);
CREATE TABLE public.case_sub_status (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    CONSTRAINT case_sub_status_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT case_sub_status_version_check CHECK ((version >= 0))
);
CREATE TABLE public.case_sub_status_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.case_transition (
    id uuid NOT NULL,
    from_status character varying(16) NOT NULL,
    to_status character varying(16) NOT NULL,
    at timestamp with time zone NOT NULL,
    note text NOT NULL,
    by_user_id uuid,
    case_id uuid NOT NULL
);
CREATE TABLE public.change_case (
    id uuid NOT NULL,
    status character varying(16) NOT NULL,
    urgency_confirmed boolean NOT NULL,
    footprint_match boolean NOT NULL,
    so_what_text text NOT NULL,
    so_what_confirmed boolean NOT NULL,
    so_what_confirmed_at timestamp with time zone,
    briefing_week date,
    triaged_at timestamp with time zone,
    dismissed_at timestamp with time zone,
    signoff_requested_at timestamp with time zone,
    closed_note text NOT NULL,
    closed_at timestamp with time zone,
    triage_due_at timestamp with time zone,
    version integer NOT NULL,
    created_at timestamp with time zone NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    change_id uuid NOT NULL,
    close_reason_id uuid,
    dismissed_by_id uuid,
    dismissed_reason_id uuid,
    owner_id uuid,
    owner_team_id uuid,
    signed_off_by_id uuid,
    signoff_requested_by_id uuid,
    so_what_confirmed_by_id uuid,
    sub_status_id uuid,
    triaged_by_id uuid,
    urgency_id uuid NOT NULL,
    CONSTRAINT change_case_dismissal_needs_a_reason CHECK (((NOT ((status)::text = 'dismissed'::text)) OR (dismissed_reason_id IS NOT NULL))),
    CONSTRAINT change_case_four_eyes CHECK (((signed_off_by_id IS NULL) OR ((signoff_requested_by_id IS NOT NULL) AND (signed_off_by_id <> signoff_requested_by_id)))),
    CONSTRAINT change_case_so_what_confirmation_names_a_person CHECK ((((NOT so_what_confirmed) AND (so_what_confirmed_at IS NULL) AND (so_what_confirmed_by_id IS NULL)) OR (so_what_confirmed AND (so_what_confirmed_at IS NOT NULL) AND (so_what_confirmed_by_id IS NOT NULL)))),
    CONSTRAINT change_case_version_check CHECK ((version >= 0)),
    CONSTRAINT change_case_worked_case_has_an_owner CHECK (((NOT ((status)::text = ANY ((ARRAY['assigned'::character varying, 'assessing'::character varying, 'implementing'::character varying, 'signoff'::character varying])::text[]))) OR (owner_id IS NOT NULL)))
);
CREATE TABLE public.change_document (
    id uuid NOT NULL,
    url character varying(2000) NOT NULL,
    title character varying(500) NOT NULL,
    publisher character varying(200) NOT NULL,
    fetched_at timestamp with time zone,
    content_hash character varying(128) NOT NULL,
    is_primary boolean NOT NULL,
    is_duplicate boolean NOT NULL,
    risk_flags character varying(40)[] NOT NULL,
    change_id uuid NOT NULL
);
CREATE TABLE public.change_event (
    id uuid NOT NULL,
    label character varying(200) NOT NULL,
    event_date date,
    date_precision character varying(8) NOT NULL,
    occurred boolean NOT NULL,
    sort_order integer NOT NULL,
    source_url character varying(2000) NOT NULL,
    change_id uuid NOT NULL,
    CONSTRAINT change_event_sort_order_check CHECK ((sort_order >= 0))
);
CREATE TABLE public.change_obligation (
    id uuid NOT NULL,
    origin character varying(16) NOT NULL,
    confidence numeric(4,3),
    confirmed_at timestamp with time zone,
    change_id uuid NOT NULL,
    confirmed_by_id uuid,
    confirmed_by_agent_id uuid,
    confirmed_by_api_key_id uuid,
    obligation_id uuid NOT NULL,
    suggested_by_id uuid,
    suggested_by_agent_id uuid,
    suggested_by_api_key_id uuid,
    CONSTRAINT change_obligation_confidence_range CHECK (((confidence IS NULL) OR ((confidence >= (0)::numeric) AND (confidence <= (1)::numeric)))),
    CONSTRAINT change_obligation_confirmation_names_a_person_or_an_agent CHECK ((((confirmed_at IS NULL) AND (confirmed_by_id IS NULL) AND (confirmed_by_api_key_id IS NULL) AND (confirmed_by_agent_id IS NULL)) OR ((confirmed_at IS NOT NULL) AND (confirmed_by_id IS NOT NULL) AND (confirmed_by_api_key_id IS NULL) AND (confirmed_by_agent_id IS NULL)) OR ((confirmed_at IS NOT NULL) AND (confirmed_by_id IS NULL) AND (confirmed_by_api_key_id IS NOT NULL) AND (confirmed_by_agent_id IS NOT NULL)))),
    CONSTRAINT change_obligation_confirmer_is_not_the_suggester CHECK ((((confirmed_by_id IS NULL) OR (suggested_by_id IS NULL) OR (NOT ((confirmed_by_id = suggested_by_id) AND (confirmed_by_id IS NOT NULL) AND (suggested_by_id IS NOT NULL)))) AND ((confirmed_by_agent_id IS NULL) OR (suggested_by_agent_id IS NULL) OR (NOT ((confirmed_by_agent_id = suggested_by_agent_id) AND (confirmed_by_agent_id IS NOT NULL) AND (suggested_by_agent_id IS NOT NULL)))) AND ((confirmed_by_api_key_id IS NULL) OR (suggested_by_api_key_id IS NULL) OR (NOT ((confirmed_by_api_key_id = suggested_by_api_key_id) AND (confirmed_by_api_key_id IS NOT NULL) AND (suggested_by_api_key_id IS NOT NULL))))))
);
CREATE TABLE public.change_term (
    id uuid NOT NULL,
    confidence numeric(4,3),
    suggested boolean NOT NULL,
    confirmed_at timestamp with time zone,
    change_id uuid NOT NULL,
    confirmed_by_id uuid,
    confirmed_by_agent_id uuid,
    confirmed_by_api_key_id uuid,
    flag_id uuid,
    suggested_by_id uuid,
    suggested_by_agent_id uuid,
    suggested_by_api_key_id uuid,
    term_id uuid,
    CONSTRAINT change_term_confidence_range CHECK (((confidence IS NULL) OR ((confidence >= (0)::numeric) AND (confidence <= (1)::numeric)))),
    CONSTRAINT change_term_confirmation_names_a_person_or_an_agent CHECK (((suggested AND (confirmed_at IS NULL) AND (confirmed_by_id IS NULL) AND (confirmed_by_api_key_id IS NULL) AND (confirmed_by_agent_id IS NULL)) OR ((NOT suggested) AND (((confirmed_at IS NOT NULL) AND (confirmed_by_id IS NOT NULL) AND (confirmed_by_api_key_id IS NULL) AND (confirmed_by_agent_id IS NULL)) OR ((confirmed_at IS NOT NULL) AND (confirmed_by_id IS NULL) AND (confirmed_by_api_key_id IS NOT NULL) AND (confirmed_by_agent_id IS NOT NULL)))))),
    CONSTRAINT change_term_confirmer_is_not_the_suggester CHECK ((((confirmed_by_id IS NULL) OR (suggested_by_id IS NULL) OR (NOT ((confirmed_by_id = suggested_by_id) AND (confirmed_by_id IS NOT NULL) AND (suggested_by_id IS NOT NULL)))) AND ((confirmed_by_agent_id IS NULL) OR (suggested_by_agent_id IS NULL) OR (NOT ((confirmed_by_agent_id = suggested_by_agent_id) AND (confirmed_by_agent_id IS NOT NULL) AND (suggested_by_agent_id IS NOT NULL)))) AND ((confirmed_by_api_key_id IS NULL) OR (suggested_by_api_key_id IS NULL) OR (NOT ((confirmed_by_api_key_id = suggested_by_api_key_id) AND (confirmed_by_api_key_id IS NOT NULL) AND (suggested_by_api_key_id IS NOT NULL)))))),
    CONSTRAINT change_term_one_subject CHECK ((((flag_id IS NOT NULL) AND (term_id IS NULL)) OR ((flag_id IS NULL) AND (term_id IS NOT NULL))))
);
CREATE TABLE public.change_type (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT change_type_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT change_type_version_check CHECK ((version >= 0))
);
CREATE TABLE public.change_type_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.close_reason (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    CONSTRAINT close_reason_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT close_reason_version_check CHECK ((version >= 0))
);
CREATE TABLE public.close_reason_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.comment (
    id uuid NOT NULL,
    subject_type character varying(64) NOT NULL,
    subject_id uuid NOT NULL,
    body text NOT NULL,
    created_at timestamp with time zone NOT NULL,
    edited_at timestamp with time zone,
    deleted_at timestamp with time zone,
    author_id uuid NOT NULL
);
CREATE TABLE public.comment_mention (
    id uuid NOT NULL,
    comment_id uuid NOT NULL,
    user_id uuid NOT NULL
);
CREATE TABLE public.comment_revision (
    id uuid NOT NULL,
    body text NOT NULL,
    created_at timestamp with time zone NOT NULL,
    comment_id uuid NOT NULL,
    edited_by_id uuid NOT NULL
);
CREATE TABLE public.compliance_assessment (
    id uuid NOT NULL,
    method character varying(24) NOT NULL,
    rationale text NOT NULL,
    next_review_date date,
    assessed_at timestamp with time zone NOT NULL,
    assessed_by_id uuid NOT NULL,
    risk_rating_id uuid,
    status_id uuid NOT NULL,
    tenant_obligation_id uuid NOT NULL,
    scope_id uuid
);
CREATE TABLE public.compliance_status (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    ordinal integer NOT NULL,
    CONSTRAINT compliance_status_ordinal_check CHECK ((ordinal >= 0)),
    CONSTRAINT compliance_status_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT compliance_status_version_check CHECK ((version >= 0))
);
CREATE TABLE public.compliance_status_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.content_language (
    id uuid NOT NULL,
    sort_order integer NOT NULL,
    language_id uuid NOT NULL,
    CONSTRAINT tenant_content_language_sort_order_check CHECK ((sort_order >= 0))
);
CREATE TABLE public.dismissal_reason (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    CONSTRAINT dismissal_reason_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT dismissal_reason_version_check CHECK ((version >= 0))
);
CREATE TABLE public.dismissal_reason_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.duty_occurrence (
    id uuid NOT NULL,
    due_date date NOT NULL,
    status character varying(16) NOT NULL,
    completed_at timestamp with time zone,
    note text NOT NULL,
    version integer NOT NULL,
    completed_by_id uuid,
    org_unit_id uuid,
    owner_id uuid,
    owner_team_id uuid,
    recurring_duty_id uuid NOT NULL,
    tenant_obligation_id uuid NOT NULL,
    CONSTRAINT duty_occurrence_one_owner_kind CHECK (((owner_id IS NULL) OR (owner_team_id IS NULL))),
    CONSTRAINT duty_occurrence_version_check CHECK ((version >= 0))
);
CREATE TABLE public.duty_type (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT duty_type_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT duty_type_version_check CHECK ((version >= 0))
);
CREATE TABLE public.duty_type_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.effort_size (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    CONSTRAINT effort_size_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT effort_size_version_check CHECK ((version >= 0))
);
CREATE TABLE public.effort_size_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.email_message (
    id uuid NOT NULL,
    to_email public.citext NOT NULL,
    template character varying(64) NOT NULL,
    subject text NOT NULL,
    subject_type character varying(64),
    subject_id uuid,
    status character varying(16) NOT NULL,
    provider_message_id character varying(255) NOT NULL,
    queued_at timestamp with time zone NOT NULL,
    sent_at timestamp with time zone,
    sent_on date NOT NULL,
    error text NOT NULL,
    user_id uuid
);
CREATE TABLE public.entity_scope_exclusion (
    id uuid NOT NULL,
    added_at timestamp with time zone NOT NULL,
    request_id uuid NOT NULL,
    term_id uuid NOT NULL,
    added_by_id uuid,
    org_unit_id uuid NOT NULL
);
CREATE TABLE public.eval_question (
    id uuid NOT NULL,
    key character varying(40) NOT NULL,
    question text NOT NULL,
    expected character varying(200)[] NOT NULL,
    match_kind character varying(10) NOT NULL,
    as_of date,
    via character varying(6) NOT NULL,
    notes text NOT NULL,
    active boolean NOT NULL,
    lang character varying(8) NOT NULL
);
CREATE TABLE public.eval_run (
    id uuid NOT NULL,
    run_at timestamp with time zone NOT NULL,
    config jsonb NOT NULL,
    metrics jsonb NOT NULL,
    results jsonb NOT NULL
);
CREATE TABLE public.evidence (
    id uuid NOT NULL,
    kind character varying(16) NOT NULL,
    name text NOT NULL,
    storage_key text NOT NULL,
    url text NOT NULL,
    content_hash character varying(128) NOT NULL,
    size_bytes bigint,
    mime_type character varying(255) NOT NULL,
    uploaded_at timestamp with time zone NOT NULL,
    removed_at timestamp with time zone,
    scan_state character varying(16) NOT NULL,
    scanned_at timestamp with time zone,
    case_id uuid NOT NULL,
    uploaded_by_id uuid NOT NULL,
    CONSTRAINT evidence_file_is_stored_and_hashed CHECK (((NOT ((kind)::text = 'file'::text)) OR ((NOT (storage_key = ''::text)) AND (NOT ((content_hash)::text = ''::text)) AND (size_bytes IS NOT NULL) AND (NOT ((mime_type)::text = ''::text))))),
    CONSTRAINT evidence_has_a_name CHECK ((NOT (name = ''::text))),
    CONSTRAINT evidence_link_has_a_url CHECK (((NOT ((kind)::text = 'link'::text)) OR ((NOT (url = ''::text)) AND (storage_key = ''::text)))),
    CONSTRAINT evidence_reference_has_no_file CHECK (((NOT ((kind)::text = 'reference'::text)) OR (storage_key = ''::text))),
    CONSTRAINT evidence_scan_names_a_time CHECK ((((scan_state)::text = 'pending'::text) OR (scanned_at IS NOT NULL)))
);
CREATE TABLE public.export_job (
    id uuid NOT NULL,
    kind character varying(32) NOT NULL,
    subject_id uuid,
    format character varying(8) NOT NULL,
    filters jsonb NOT NULL,
    status character varying(16) NOT NULL,
    storage_key character varying(255),
    content_hash character varying(64),
    created_at timestamp with time zone NOT NULL,
    completed_at timestamp with time zone,
    expires_at timestamp with time zone,
    downloaded_at timestamp with time zone,
    error text NOT NULL,
    requested_by_id uuid NOT NULL,
    CONSTRAINT export_job_succeeded_has_a_file CHECK (((NOT ((status)::text = 'succeeded'::text)) OR ((completed_at IS NOT NULL) AND (content_hash IS NOT NULL) AND (expires_at IS NOT NULL) AND (storage_key IS NOT NULL))))
);
CREATE TABLE public.flag (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT flag_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT flag_version_check CHECK ((version >= 0))
);
CREATE TABLE public.flag_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.footprint_change_add (
    id uuid NOT NULL,
    created_at timestamp with time zone NOT NULL,
    request_id uuid NOT NULL,
    term_id uuid NOT NULL
);
CREATE TABLE public.footprint_change_entity_term (
    id uuid NOT NULL,
    action character varying(16) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    request_id uuid NOT NULL,
    term_id uuid NOT NULL,
    org_unit_id uuid NOT NULL
);
CREATE TABLE public.footprint_change_remove (
    id uuid NOT NULL,
    created_at timestamp with time zone NOT NULL,
    request_id uuid NOT NULL,
    term_id uuid NOT NULL
);
CREATE TABLE public.footprint_change_request (
    id uuid NOT NULL,
    requested_at timestamp with time zone NOT NULL,
    preview jsonb NOT NULL,
    status character varying(16) NOT NULL,
    decided_at timestamp with time zone,
    decision_note text NOT NULL,
    sole_approver boolean NOT NULL,
    version integer NOT NULL,
    decided_by_id uuid,
    requested_by_id uuid NOT NULL,
    requester_sole_approver boolean NOT NULL,
    CONSTRAINT footprint_change_request_four_eyes CHECK (((decided_by_id IS NULL) OR (decided_by_id <> requested_by_id) OR (sole_approver AND requester_sole_approver))),
    CONSTRAINT footprint_change_request_version_check CHECK ((version >= 0))
);
CREATE TABLE public.footprint_change_scope_item (
    id uuid NOT NULL,
    action character varying(16) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    request_id uuid NOT NULL,
    scope_item_id uuid NOT NULL
);
CREATE TABLE public.footprint_history (
    id bigint NOT NULL,
    action character varying(16) NOT NULL,
    changed_at timestamp with time zone NOT NULL,
    step_up_assertion_id uuid,
    reason text NOT NULL,
    request_id uuid,
    scope_item_id uuid,
    term_id uuid,
    changed_by_id uuid,
    org_unit_id uuid,
    CONSTRAINT footprint_history_term_or_scope_item CHECK ((((scope_item_id IS NULL) AND (term_id IS NOT NULL)) OR ((scope_item_id IS NOT NULL) AND (term_id IS NULL))))
);
ALTER TABLE public.footprint_history ALTER COLUMN id ADD GENERATED BY DEFAULT AS IDENTITY (
    SEQUENCE NAME public.footprint_history_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);
CREATE TABLE public.footprint_term (
    id uuid NOT NULL,
    added_at timestamp with time zone NOT NULL,
    term_id uuid NOT NULL,
    added_by_id uuid
);
CREATE TABLE public.gap (
    id uuid NOT NULL,
    title character varying(200) NOT NULL,
    description text NOT NULL,
    identified_at timestamp with time zone NOT NULL,
    target_date date,
    remediation text NOT NULL,
    acceptance_note text NOT NULL,
    acceptance_requested_at timestamp with time zone,
    accepted_at timestamp with time zone,
    closed_at timestamp with time zone,
    version integer NOT NULL,
    acceptance_reason_id uuid,
    acceptance_requested_by_id uuid,
    accepted_by_id uuid,
    closed_by_id uuid,
    identified_by_id uuid NOT NULL,
    org_unit_id uuid,
    owner_id uuid,
    owner_team_id uuid,
    severity_id uuid NOT NULL,
    source_id uuid NOT NULL,
    status_id uuid NOT NULL,
    unit_id uuid,
    tenant_obligation_id uuid NOT NULL,
    CONSTRAINT gap_acceptance_complete CHECK (((accepted_by_id IS NULL) OR ((acceptance_reason_id IS NOT NULL) AND (acceptance_requested_by_id IS NOT NULL) AND (accepted_at IS NOT NULL)))),
    CONSTRAINT gap_four_eyes CHECK (((accepted_by_id IS NULL) OR (accepted_by_id <> acceptance_requested_by_id))),
    CONSTRAINT gap_one_owner_kind CHECK (((owner_id IS NULL) OR (owner_team_id IS NULL))),
    CONSTRAINT gap_version_check CHECK ((version >= 0))
);
CREATE TABLE public.gap_source (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    CONSTRAINT gap_source_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT gap_source_version_check CHECK ((version >= 0))
);
CREATE TABLE public.gap_source_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.gap_status (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    CONSTRAINT gap_status_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT gap_status_version_check CHECK ((version >= 0))
);
CREATE TABLE public.gap_status_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.impact_assessment (
    id uuid NOT NULL,
    applies character varying(16) NOT NULL,
    why text NOT NULL,
    what_must_change text NOT NULL,
    internal_deadline date,
    saved boolean NOT NULL,
    saved_at timestamp with time zone,
    version integer NOT NULL,
    case_id uuid NOT NULL,
    effort_id uuid,
    saved_by_id uuid,
    CONSTRAINT impact_assessment_saved_names_a_person CHECK ((((NOT saved) AND (saved_at IS NULL) AND (saved_by_id IS NULL)) OR (saved AND (saved_at IS NOT NULL) AND (saved_by_id IS NOT NULL)))),
    CONSTRAINT impact_assessment_saved_says_why CHECK (((NOT saved) OR (NOT (why = ''::text)))),
    CONSTRAINT impact_assessment_version_check CHECK ((version >= 0))
);
CREATE TABLE public.instrument (
    id uuid NOT NULL,
    stable_key character varying(120) NOT NULL,
    short_name character varying(120) NOT NULL,
    official_ref character varying(200) NOT NULL,
    eli_uri character varying(2000) NOT NULL,
    source_url character varying(2000) NOT NULL,
    binding boolean NOT NULL,
    in_force_from date,
    in_force_from_precision character varying(8) NOT NULL,
    in_force_to date,
    in_force_to_precision character varying(8) NOT NULL,
    implements_note text NOT NULL,
    status character varying(16) NOT NULL,
    created_origin character varying(16) NOT NULL,
    created_by_agent_run uuid,
    last_verified_at timestamp with time zone,
    verified_origin character varying(16) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    authority_id uuid,
    jurisdiction_id uuid NOT NULL,
    level_id uuid NOT NULL,
    regime_id uuid NOT NULL,
    verified_by_id uuid,
    verified_by_agent_id uuid,
    private boolean DEFAULT false NOT NULL,
    CONSTRAINT instrument_in_force_order CHECK (((in_force_to IS NULL) OR (in_force_from IS NULL) OR (in_force_to > in_force_from)))
);
CREATE TABLE public.instrument_level (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    binding_default boolean NOT NULL,
    rank integer NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT instrument_level_rank_check CHECK ((rank >= 0)),
    CONSTRAINT instrument_level_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT instrument_level_version_check CHECK ((version >= 0))
);
CREATE TABLE public.instrument_level_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.instrument_relation (
    id uuid NOT NULL,
    from_ref character varying(200) NOT NULL,
    to_ref character varying(200) NOT NULL,
    note text NOT NULL,
    from_instrument_id uuid NOT NULL,
    to_instrument_id uuid NOT NULL,
    relation_type_id uuid NOT NULL,
    CONSTRAINT instrument_relation_not_self CHECK ((NOT (from_instrument_id = to_instrument_id)))
);
CREATE TABLE public.instrument_summary (
    id uuid NOT NULL,
    text text NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    instrument_id uuid NOT NULL,
    language_id character varying(8) NOT NULL
);
CREATE TABLE public.instrument_title (
    id uuid NOT NULL,
    text text NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    instrument_id uuid NOT NULL,
    language_id character varying(8) NOT NULL
);
CREATE TABLE public.internal_item (
    id uuid NOT NULL,
    name character varying(200) NOT NULL,
    reference character varying(200) NOT NULL,
    url character varying(2000) NOT NULL,
    external_system character varying(100) NOT NULL,
    external_ref character varying(200) NOT NULL,
    last_reviewed_on date,
    next_review_on date,
    active boolean NOT NULL,
    org_unit_id uuid,
    kind_id uuid NOT NULL,
    owner_team_id uuid,
    owner_user_id uuid,
    CONSTRAINT internal_item_one_owner CHECK (((owner_user_id IS NULL) OR (owner_team_id IS NULL)))
);
CREATE TABLE public.internal_link (
    id uuid NOT NULL,
    label character varying(200) NOT NULL,
    url character varying(2000) NOT NULL,
    external_ref character varying(200) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    removed_at timestamp with time zone,
    created_by_id uuid NOT NULL,
    internal_item_id uuid,
    removed_by_id uuid,
    tenant_obligation_id uuid NOT NULL
);
CREATE TABLE public.interpretation (
    id uuid NOT NULL,
    version_number integer NOT NULL,
    body text NOT NULL,
    created_at timestamp with time zone NOT NULL,
    superseded_at timestamp with time zone,
    author_id uuid NOT NULL,
    tenant_obligation_id uuid NOT NULL,
    CONSTRAINT interpretation_version_number_check CHECK ((version_number >= 0))
);
CREATE TABLE public.jurisdiction (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    parent_id uuid,
    default_language_id uuid NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT jurisdiction_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT jurisdiction_version_check CHECK ((version >= 0))
);
CREATE TABLE public.jurisdiction_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.language (
    id uuid NOT NULL,
    key character varying(8) NOT NULL,
    name character varying(80) NOT NULL,
    text_search_config character varying(40) NOT NULL,
    active boolean NOT NULL,
    created timestamp with time zone NOT NULL
);
CREATE TABLE public.library_tag (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT library_tag_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT library_tag_version_check CHECK ((version >= 0))
);
CREATE TABLE public.library_tag_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.licence (
    id uuid NOT NULL,
    reference character varying(200) NOT NULL,
    granted_on date,
    withdrawn_on date,
    scope_note text NOT NULL,
    issuer character varying(200) NOT NULL,
    number character varying(100) NOT NULL,
    scope_statement text NOT NULL,
    issued_on date,
    valid_until date,
    next_audit_on date,
    version integer NOT NULL,
    org_unit_id uuid NOT NULL,
    authority_id uuid,
    licence_type_id uuid NOT NULL,
    owner_team_id uuid,
    owner_user_id uuid,
    CONSTRAINT licence_one_owner CHECK (((owner_user_id IS NULL) OR (owner_team_id IS NULL))),
    CONSTRAINT licence_version_check CHECK ((version >= 0))
);
CREATE TABLE public.licence_service_term (
    id uuid NOT NULL,
    licence_id uuid NOT NULL,
    term_id uuid NOT NULL
);
CREATE TABLE public.link_kind (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    CONSTRAINT link_kind_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT link_kind_version_check CHECK ((version >= 0))
);
CREATE TABLE public.link_kind_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.login_event (
    id bigint NOT NULL,
    occurred_at timestamp with time zone NOT NULL,
    email public.citext NOT NULL,
    method character varying(16) NOT NULL,
    event character varying(32) NOT NULL,
    success boolean NOT NULL,
    failure_reason character varying(100) NOT NULL,
    ip inet,
    user_agent character varying(500) NOT NULL,
    api_key_id uuid,
    user_id uuid
);
ALTER TABLE public.login_event ALTER COLUMN id ADD GENERATED BY DEFAULT AS IDENTITY (
    SEQUENCE NAME public.login_event_id_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);
CREATE TABLE public.membership (
    id uuid NOT NULL,
    title character varying(200) NOT NULL,
    notification_prefs jsonb NOT NULL,
    last_visit_at timestamp with time zone,
    deactivated_at timestamp with time zone,
    out_of_office_until date,
    created_at timestamp with time zone NOT NULL,
    delegate_id uuid,
    invited_by_id uuid,
    user_id uuid NOT NULL
);
CREATE TABLE public.membership_role (
    id uuid NOT NULL,
    created_at timestamp with time zone NOT NULL,
    membership_id uuid NOT NULL,
    role_id uuid NOT NULL
);
CREATE TABLE public.notification (
    id uuid NOT NULL,
    kind character varying(32) NOT NULL,
    subject_type character varying(64) NOT NULL,
    subject_id uuid NOT NULL,
    title text NOT NULL,
    created_at timestamp with time zone NOT NULL,
    read_at timestamp with time zone,
    emailed_at timestamp with time zone,
    on_behalf_of_id uuid,
    user_id uuid NOT NULL
);
CREATE TABLE public.obligation (
    id uuid NOT NULL,
    stable_key character varying(120) NOT NULL,
    ref_label character varying(200) NOT NULL,
    product_scope text NOT NULL,
    trigger_frequency text NOT NULL,
    retention text NOT NULL,
    sanction_exposure text NOT NULL,
    status character varying(16) NOT NULL,
    created_origin character varying(16) NOT NULL,
    created_by_agent_run uuid,
    created_model character varying(200) NOT NULL,
    source_url character varying(2000) NOT NULL,
    source_label character varying(500) NOT NULL,
    last_verified_at timestamp with time zone,
    verified_origin character varying(16) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    instrument_id uuid NOT NULL,
    duty_type_id uuid NOT NULL,
    verified_by_id uuid,
    verified_by_agent_id uuid,
    private boolean DEFAULT false NOT NULL
);
CREATE TABLE public.obligation_provision (
    id uuid NOT NULL,
    obligation_id uuid NOT NULL,
    provision_id uuid NOT NULL
);
CREATE TABLE public.obligation_relation (
    id uuid NOT NULL,
    from_obligation_id uuid NOT NULL,
    to_obligation_id uuid NOT NULL,
    relation_type_id uuid NOT NULL,
    CONSTRAINT obligation_relation_not_self CHECK ((NOT (from_obligation_id = to_obligation_id)))
);
CREATE TABLE public.obligation_summary (
    id uuid NOT NULL,
    text text NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    language_id character varying(8) NOT NULL,
    version_id uuid NOT NULL
);
CREATE TABLE public.obligation_tag (
    id uuid NOT NULL,
    obligation_id uuid NOT NULL,
    tag_id uuid NOT NULL
);
CREATE TABLE public.obligation_term (
    id uuid NOT NULL,
    obligation_id uuid NOT NULL,
    term_id uuid NOT NULL
);
CREATE TABLE public.obligation_title (
    id uuid NOT NULL,
    text text NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    language_id character varying(8) NOT NULL,
    obligation_id uuid NOT NULL
);
CREATE TABLE public.obligation_version (
    id uuid NOT NULL,
    version_number integer NOT NULL,
    effective_from date,
    effective_from_precision character varying(8) NOT NULL,
    caused_by_change uuid,
    approved_at timestamp with time zone,
    verified_origin character varying(16) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    obligation_id uuid NOT NULL,
    applied_by_proposal_id uuid,
    approved_by_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT obligation_version_version_number_check CHECK ((version_number >= 0))
);
CREATE TABLE public.org_unit (
    id uuid NOT NULL,
    kind character varying(16) NOT NULL,
    name character varying(200) NOT NULL,
    org_number character varying(40) NOT NULL,
    lei character varying(20) NOT NULL,
    country_code character varying(2) NOT NULL,
    active boolean NOT NULL,
    version integer NOT NULL,
    parent_id uuid,
    entity_term_id uuid,
    head_user_id uuid,
    CONSTRAINT org_unit_entity_term_on_legal_entity CHECK (((entity_term_id IS NULL) OR ((kind)::text = 'legal_entity'::text))),
    CONSTRAINT org_unit_not_own_parent CHECK ((NOT ((parent_id = id) AND (parent_id IS NOT NULL)))),
    CONSTRAINT org_unit_version_check CHECK ((version >= 0))
);
CREATE TABLE public.organisation (
    id uuid NOT NULL,
    name character varying(200) NOT NULL,
    timezone character varying(64) NOT NULL,
    ai_enabled boolean NOT NULL,
    reminder_days_before smallint[] NOT NULL,
    review_reminder_days_before smallint[] NOT NULL,
    escalate_after_days smallint NOT NULL,
    escalate_to_role character varying(80) NOT NULL,
    digest_weekday character varying(16) NOT NULL,
    triage_target_hours smallint NOT NULL,
    created timestamp with time zone NOT NULL,
    default_language_id uuid,
    CONSTRAINT tenant_digest_weekday_valid CHECK (((digest_weekday)::text = ANY ((ARRAY['monday'::character varying, 'tuesday'::character varying, 'wednesday'::character varying, 'thursday'::character varying, 'friday'::character varying, 'saturday'::character varying, 'sunday'::character varying])::text[]))),
    CONSTRAINT tenant_escalate_after_days_check CHECK ((escalate_after_days >= 0)),
    CONSTRAINT tenant_escalate_after_days_valid CHECK (((escalate_after_days >= 1) AND (escalate_after_days <= 90))),
    CONSTRAINT tenant_reminder_days_before_valid CHECK (((reminder_days_before <@ ARRAY[(1)::smallint, (2)::smallint, (3)::smallint, (4)::smallint, (5)::smallint, (6)::smallint, (7)::smallint, (8)::smallint, (9)::smallint, (10)::smallint, (11)::smallint, (12)::smallint, (13)::smallint, (14)::smallint, (15)::smallint, (16)::smallint, (17)::smallint, (18)::smallint, (19)::smallint, (20)::smallint, (21)::smallint, (22)::smallint, (23)::smallint, (24)::smallint, (25)::smallint, (26)::smallint, (27)::smallint, (28)::smallint, (29)::smallint, (30)::smallint, (31)::smallint, (32)::smallint, (33)::smallint, (34)::smallint, (35)::smallint, (36)::smallint, (37)::smallint, (38)::smallint, (39)::smallint, (40)::smallint, (41)::smallint, (42)::smallint, (43)::smallint, (44)::smallint, (45)::smallint, (46)::smallint, (47)::smallint, (48)::smallint, (49)::smallint, (50)::smallint, (51)::smallint, (52)::smallint, (53)::smallint, (54)::smallint, (55)::smallint, (56)::smallint, (57)::smallint, (58)::smallint, (59)::smallint, (60)::smallint, (61)::smallint, (62)::smallint, (63)::smallint, (64)::smallint, (65)::smallint, (66)::smallint, (67)::smallint, (68)::smallint, (69)::smallint, (70)::smallint, (71)::smallint, (72)::smallint, (73)::smallint, (74)::smallint, (75)::smallint, (76)::smallint, (77)::smallint, (78)::smallint, (79)::smallint, (80)::smallint, (81)::smallint, (82)::smallint, (83)::smallint, (84)::smallint, (85)::smallint, (86)::smallint, (87)::smallint, (88)::smallint, (89)::smallint, (90)::smallint]) AND (
CASE
    WHEN (reminder_days_before IS NULL) THEN NULL::integer
    ELSE COALESCE(array_length(reminder_days_before, 1), 0)
END >= 1) AND (
CASE
    WHEN (reminder_days_before IS NULL) THEN NULL::integer
    ELSE COALESCE(array_length(reminder_days_before, 1), 0)
END <= 5))),
    CONSTRAINT tenant_review_reminder_days_before_valid CHECK (((review_reminder_days_before <@ ARRAY[(1)::smallint, (2)::smallint, (3)::smallint, (4)::smallint, (5)::smallint, (6)::smallint, (7)::smallint, (8)::smallint, (9)::smallint, (10)::smallint, (11)::smallint, (12)::smallint, (13)::smallint, (14)::smallint, (15)::smallint, (16)::smallint, (17)::smallint, (18)::smallint, (19)::smallint, (20)::smallint, (21)::smallint, (22)::smallint, (23)::smallint, (24)::smallint, (25)::smallint, (26)::smallint, (27)::smallint, (28)::smallint, (29)::smallint, (30)::smallint, (31)::smallint, (32)::smallint, (33)::smallint, (34)::smallint, (35)::smallint, (36)::smallint, (37)::smallint, (38)::smallint, (39)::smallint, (40)::smallint, (41)::smallint, (42)::smallint, (43)::smallint, (44)::smallint, (45)::smallint, (46)::smallint, (47)::smallint, (48)::smallint, (49)::smallint, (50)::smallint, (51)::smallint, (52)::smallint, (53)::smallint, (54)::smallint, (55)::smallint, (56)::smallint, (57)::smallint, (58)::smallint, (59)::smallint, (60)::smallint, (61)::smallint, (62)::smallint, (63)::smallint, (64)::smallint, (65)::smallint, (66)::smallint, (67)::smallint, (68)::smallint, (69)::smallint, (70)::smallint, (71)::smallint, (72)::smallint, (73)::smallint, (74)::smallint, (75)::smallint, (76)::smallint, (77)::smallint, (78)::smallint, (79)::smallint, (80)::smallint, (81)::smallint, (82)::smallint, (83)::smallint, (84)::smallint, (85)::smallint, (86)::smallint, (87)::smallint, (88)::smallint, (89)::smallint, (90)::smallint]) AND (
CASE
    WHEN (review_reminder_days_before IS NULL) THEN NULL::integer
    ELSE COALESCE(array_length(review_reminder_days_before, 1), 0)
END >= 1) AND (
CASE
    WHEN (review_reminder_days_before IS NULL) THEN NULL::integer
    ELSE COALESCE(array_length(review_reminder_days_before, 1), 0)
END <= 5))),
    CONSTRAINT tenant_triage_target_hours_check CHECK ((triage_target_hours >= 0)),
    CONSTRAINT tenant_triage_target_hours_valid CHECK (((triage_target_hours >= 1) AND (triage_target_hours <= 720)))
);
CREATE TABLE public.outbox_cursor (
    id uuid NOT NULL,
    name character varying(50) NOT NULL,
    last_created timestamp with time zone,
    last_id uuid,
    retry_not_before timestamp with time zone,
    updated timestamp with time zone NOT NULL
);
CREATE TABLE public.outbox_event (
    id uuid NOT NULL,
    topic character varying(100) NOT NULL,
    payload jsonb NOT NULL,
    created timestamp with time zone NOT NULL,
    published_at timestamp with time zone,
    attempts integer NOT NULL,
    last_error character varying(500) NOT NULL,
    audit_event_id uuid NOT NULL,
    CONSTRAINT outbox_event_attempts_check CHECK ((attempts >= 0))
);
CREATE TABLE public.participant (
    id uuid NOT NULL,
    added_at timestamp with time zone NOT NULL,
    removed_at timestamp with time zone,
    added_by_id uuid NOT NULL,
    case_id uuid,
    removed_by_id uuid,
    team_id uuid,
    tenant_obligation_id uuid,
    user_id uuid,
    CONSTRAINT participant_one_member CHECK ((num_nonnulls(user_id, team_id) = 1)),
    CONSTRAINT participant_one_subject CHECK ((num_nonnulls(tenant_obligation_id, case_id) = 1))
);
CREATE TABLE public.platform_role (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    permissions character varying(64)[] NOT NULL,
    CONSTRAINT platform_role_sort_order_check CHECK ((sort_order >= 0))
);
CREATE TABLE public.platform_role_assignment (
    id uuid NOT NULL,
    created_at timestamp with time zone NOT NULL,
    role_id uuid NOT NULL,
    user_id uuid NOT NULL
);
CREATE TABLE public.platform_role_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.problem_report (
    id uuid NOT NULL,
    subject_type character varying(32) NOT NULL,
    subject_id uuid NOT NULL,
    text text NOT NULL,
    version_number integer,
    status character varying(16) NOT NULL,
    resolution_note text NOT NULL,
    closed_at timestamp with time zone,
    created_at timestamp with time zone NOT NULL,
    language_id character varying(8),
    closed_by_id uuid,
    reporter_id uuid NOT NULL,
    CONSTRAINT problem_report_closed_with_note CHECK ((((closed_at IS NULL) AND (closed_by_id IS NULL) AND (resolution_note = ''::text) AND ((status)::text = 'open'::text)) OR ((NOT ((status)::text = 'open'::text)) AND (NOT (resolution_note = ''::text)) AND (closed_at IS NOT NULL) AND (closed_by_id IS NOT NULL)))),
    CONSTRAINT problem_report_version_number_check CHECK ((version_number >= 0))
);
CREATE TABLE public.proposal (
    id uuid NOT NULL,
    kind character varying(40) NOT NULL,
    target_type character varying(64) NOT NULL,
    target_id uuid,
    change_id uuid,
    title character varying(500) NOT NULL,
    payload jsonb NOT NULL,
    field_sources jsonb NOT NULL,
    source_label character varying(500) NOT NULL,
    source_url character varying(2000) NOT NULL,
    risk_flags character varying(40)[] NOT NULL,
    effective_from date,
    origin character varying(16) NOT NULL,
    agent_run_id uuid,
    model character varying(200) NOT NULL,
    idempotency_key character varying(200),
    status character varying(16) NOT NULL,
    reviewed_at timestamp with time zone,
    rejection_code character varying(64) NOT NULL,
    review_note text NOT NULL,
    corrected_payload jsonb,
    corrected_at timestamp with time zone,
    applied_at timestamp with time zone,
    is_batch boolean NOT NULL,
    row_count integer NOT NULL,
    created_at timestamp with time zone NOT NULL,
    corrected_by_id uuid,
    proposed_by_agent_id uuid,
    proposed_by_api_key_id uuid,
    proposed_by_user_id uuid,
    reviewed_by_id uuid,
    reviewed_by_agent_id uuid,
    reviewed_by_api_key_id uuid,
    private boolean DEFAULT false NOT NULL,
    CONSTRAINT proposal_batch_row_count CHECK (((is_batch AND (row_count > 0)) OR ((NOT is_batch) AND (row_count = 0)))),
    CONSTRAINT proposal_four_eyes CHECK ((((reviewed_by_id IS NULL) OR (proposed_by_user_id IS NULL) OR (reviewed_by_id <> proposed_by_user_id)) AND ((reviewed_by_api_key_id IS NULL) OR (proposed_by_api_key_id IS NULL) OR (reviewed_by_api_key_id <> proposed_by_api_key_id)) AND ((reviewed_by_agent_id IS NULL) OR (proposed_by_agent_id IS NULL) OR (reviewed_by_agent_id <> proposed_by_agent_id)) AND ((reviewed_by_api_key_id IS NULL) OR (reviewed_by_agent_id IS NOT NULL)))),
    CONSTRAINT proposal_row_count_check CHECK ((row_count >= 0))
);
CREATE TABLE public.proposal_batch_row (
    id uuid NOT NULL,
    subject_type character varying(64) NOT NULL,
    subject_id uuid NOT NULL,
    before jsonb NOT NULL,
    after jsonb NOT NULL,
    decision character varying(16) NOT NULL,
    decided_at timestamp with time zone,
    created_at timestamp with time zone NOT NULL,
    proposal_id uuid NOT NULL,
    decided_by_id uuid,
    rejection_reason_id uuid,
    CONSTRAINT proposal_batch_row_decided CHECK ((((decided_at IS NULL) AND (decided_by_id IS NULL) AND ((decision)::text = 'pending'::text) AND (rejection_reason_id IS NULL)) OR ((decided_at IS NOT NULL) AND ((decision)::text = 'approved'::text) AND (rejection_reason_id IS NULL)) OR ((decided_at IS NOT NULL) AND ((decision)::text = 'rejected'::text) AND (rejection_reason_id IS NOT NULL))))
);
CREATE TABLE public.provision (
    id uuid NOT NULL,
    stable_key character varying(200) NOT NULL,
    ref_label character varying(200) NOT NULL,
    heading text NOT NULL,
    path character varying(500) NOT NULL,
    sort_order integer NOT NULL,
    status character varying(16) NOT NULL,
    instrument_id uuid NOT NULL,
    parent_id uuid,
    kind_id uuid NOT NULL
);
CREATE TABLE public.provision_kind (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    applied_by_proposal_id uuid,
    jurisdiction_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT provision_kind_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT provision_kind_version_check CHECK ((version >= 0))
);
CREATE TABLE public.provision_kind_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.provision_text (
    id uuid NOT NULL,
    text text NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    language_id character varying(8) NOT NULL,
    version_id uuid NOT NULL
);
CREATE TABLE public.provision_version (
    id uuid NOT NULL,
    version_number integer NOT NULL,
    effective_from date,
    effective_from_precision character varying(8) NOT NULL,
    effective_to date,
    effective_to_precision character varying(8) NOT NULL,
    transitional_note text NOT NULL,
    created_at timestamp with time zone NOT NULL,
    provision_id uuid NOT NULL,
    applied_by_proposal_id uuid,
    CONSTRAINT provision_version_effective_order CHECK (((effective_to IS NULL) OR (effective_from IS NULL) OR (effective_to > effective_from))),
    CONSTRAINT provision_version_version_number_check CHECK ((version_number >= 0))
);
CREATE TABLE public.recurring_duty (
    id uuid NOT NULL,
    title character varying(300) NOT NULL,
    recurrence_rule character varying(500) NOT NULL,
    due_rule_note text NOT NULL,
    lead_days integer NOT NULL,
    status character varying(16) NOT NULL,
    created_origin character varying(16) NOT NULL,
    verified_origin character varying(16) NOT NULL,
    approved_at timestamp with time zone,
    created_at timestamp with time zone NOT NULL,
    obligation_id uuid NOT NULL,
    recipient_authority_id uuid,
    applied_by_proposal_id uuid,
    approved_by_id uuid,
    created_by_agent_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT recurring_duty_agent_confirmation_named CHECK (((NOT ((verified_origin)::text = 'agent'::text)) OR (verified_by_agent_id IS NOT NULL))),
    CONSTRAINT recurring_duty_agent_proposal_named CHECK (((NOT ((created_origin)::text = 'agent'::text)) OR (created_by_agent_id IS NOT NULL))),
    CONSTRAINT recurring_duty_confirmer_independent CHECK (((verified_by_agent_id IS NULL) OR (created_by_agent_id IS NULL) OR (NOT ((verified_by_agent_id = created_by_agent_id) AND (verified_by_agent_id IS NOT NULL) AND (created_by_agent_id IS NOT NULL))))),
    CONSTRAINT recurring_duty_lead_days_check CHECK ((lead_days >= 0)),
    CONSTRAINT recurring_duty_person_confirmation_named CHECK (((NOT ((verified_origin)::text = 'user'::text)) OR (approved_by_id IS NOT NULL)))
);
CREATE TABLE public.register_entry (
    id uuid NOT NULL,
    facts jsonb NOT NULL,
    source_url character varying(500) NOT NULL,
    read_at timestamp with time zone NOT NULL,
    changed_at timestamp with time zone NOT NULL,
    version integer NOT NULL,
    org_unit_id uuid NOT NULL,
    authority_id uuid NOT NULL,
    CONSTRAINT register_entry_version_check CHECK ((version >= 0))
);
CREATE TABLE public.register_lookup (
    id uuid NOT NULL,
    query character varying(40) NOT NULL,
    status character varying(16) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    completed_at timestamp with time zone,
    error character varying(40) NOT NULL,
    result jsonb NOT NULL,
    requested_by_id uuid NOT NULL
);
CREATE TABLE public.regulatory_change (
    id uuid NOT NULL,
    stable_key character varying(120) NOT NULL,
    title character varying(500) NOT NULL,
    change_type_suggested boolean NOT NULL,
    change_type_confidence numeric(4,3),
    change_type_confirmed_at timestamp with time zone,
    authority_label character varying(200) NOT NULL,
    published_on date,
    published_precision character varying(8) NOT NULL,
    summary text NOT NULL,
    so_what_draft text NOT NULL,
    key_date date,
    key_date_precision character varying(8) NOT NULL,
    key_date_label character varying(200) NOT NULL,
    recurrence_rule character varying(500) NOT NULL,
    source_label character varying(500) NOT NULL,
    source_url character varying(2000) NOT NULL,
    status character varying(16) NOT NULL,
    origin character varying(16) NOT NULL,
    model character varying(200) NOT NULL,
    first_seen_at timestamp with time zone NOT NULL,
    superseded_by_id uuid,
    agent_run_id uuid,
    authority_id uuid,
    change_type_id uuid NOT NULL,
    change_type_confirmed_by_id uuid,
    change_type_confirmed_by_agent_id uuid,
    change_type_confirmed_by_api_key_id uuid,
    change_type_suggested_by_id uuid,
    change_type_suggested_by_agent_id uuid,
    change_type_suggested_by_api_key_id uuid,
    suggested_urgency_id uuid,
    CONSTRAINT regulatory_change_not_self_superseded CHECK ((NOT ((superseded_by_id = id) AND (superseded_by_id IS NOT NULL)))),
    CONSTRAINT regulatory_change_type_confidence_range CHECK (((change_type_confidence IS NULL) OR ((change_type_confidence >= (0)::numeric) AND (change_type_confidence <= (1)::numeric)))),
    CONSTRAINT regulatory_change_type_confirmation_names_a_person_or_an_agent CHECK (((change_type_suggested AND (change_type_confirmed_at IS NULL) AND (change_type_confirmed_by_id IS NULL) AND (change_type_confirmed_by_api_key_id IS NULL) AND (change_type_confirmed_by_agent_id IS NULL)) OR ((NOT change_type_suggested) AND (((change_type_confirmed_at IS NOT NULL) AND (change_type_confirmed_by_id IS NOT NULL) AND (change_type_confirmed_by_api_key_id IS NULL) AND (change_type_confirmed_by_agent_id IS NULL)) OR ((change_type_confirmed_at IS NOT NULL) AND (change_type_confirmed_by_id IS NULL) AND (change_type_confirmed_by_api_key_id IS NOT NULL) AND (change_type_confirmed_by_agent_id IS NOT NULL)))))),
    CONSTRAINT regulatory_change_type_confirmer_is_not_the_suggester CHECK ((((change_type_confirmed_by_id IS NULL) OR (change_type_suggested_by_id IS NULL) OR (NOT ((change_type_confirmed_by_id = change_type_suggested_by_id) AND (change_type_confirmed_by_id IS NOT NULL) AND (change_type_suggested_by_id IS NOT NULL)))) AND ((change_type_confirmed_by_agent_id IS NULL) OR (change_type_suggested_by_agent_id IS NULL) OR (NOT ((change_type_confirmed_by_agent_id = change_type_suggested_by_agent_id) AND (change_type_confirmed_by_agent_id IS NOT NULL) AND (change_type_suggested_by_agent_id IS NOT NULL)))) AND ((change_type_confirmed_by_api_key_id IS NULL) OR (change_type_suggested_by_api_key_id IS NULL) OR (NOT ((change_type_confirmed_by_api_key_id = change_type_suggested_by_api_key_id) AND (change_type_confirmed_by_api_key_id IS NOT NULL) AND (change_type_suggested_by_api_key_id IS NOT NULL))))))
);
CREATE TABLE public.rejection_reason (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT rejection_reason_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT rejection_reason_version_check CHECK ((version >= 0))
);
CREATE TABLE public.rejection_reason_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.relation_type (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT relation_type_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT relation_type_version_check CHECK ((version >= 0))
);
CREATE TABLE public.relation_type_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.research_request (
    id uuid NOT NULL,
    kind character varying(16) NOT NULL,
    topic text NOT NULL,
    url character varying(2000) NOT NULL,
    status character varying(16) NOT NULL,
    result_summary text NOT NULL,
    fetched_text text NOT NULL,
    risk_flags character varying(40)[] NOT NULL,
    batch_proposal_id uuid,
    created_at timestamp with time zone NOT NULL,
    completed_at timestamp with time zone,
    tenant_agent_id uuid,
    requested_by_id uuid NOT NULL,
    scope_item_id uuid,
    source_id uuid,
    CONSTRAINT research_request_scope_item_kind CHECK (((((kind)::text = 'scope_item'::text) AND (scope_item_id IS NOT NULL)) OR ((NOT ((kind)::text = 'scope_item'::text)) AND (scope_item_id IS NULL)))),
    CONSTRAINT research_request_zone CHECK (((((kind)::text = 'retag'::text) AND (tenant_agent_id IS NULL)) OR (((kind)::text <> 'retag'::text) AND (tenant_agent_id IS NOT NULL))))
);
CREATE TABLE public.risk_acceptance_reason (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    CONSTRAINT risk_acceptance_reason_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT risk_acceptance_reason_version_check CHECK ((version >= 0))
);
CREATE TABLE public.risk_acceptance_reason_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.risk_rating (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    ordinal integer NOT NULL,
    CONSTRAINT risk_rating_ordinal_check CHECK ((ordinal >= 0)),
    CONSTRAINT risk_rating_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT risk_rating_version_check CHECK ((version >= 0))
);
CREATE TABLE public.risk_rating_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.scope_item (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    name character varying(200) NOT NULL,
    description text NOT NULL,
    official_reference character varying(200) NOT NULL,
    source_url character varying(2000) NOT NULL,
    status character varying(16) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    regime_term_id uuid NOT NULL,
    jurisdiction_id uuid NOT NULL,
    CONSTRAINT scope_item_source_https CHECK (((source_url)::text ~~ 'https://%'::text))
);
CREATE TABLE public.search_chunk (
    id uuid NOT NULL,
    source_type character varying(20) NOT NULL,
    source_id uuid NOT NULL,
    title text NOT NULL,
    body text NOT NULL,
    hierarchy_path text NOT NULL,
    valid_from date,
    valid_to date,
    metadata jsonb NOT NULL,
    embedding public.vector(1024),
    embedding_model character varying(120) NOT NULL,
    embedding_version character varying(40) NOT NULL,
    embedded_at timestamp with time zone,
    lang character varying(8) NOT NULL,
    tsv tsvector GENERATED ALWAYS AS (
CASE
    WHEN ((lang)::text = 'en'::text) THEN (setweight(to_tsvector('english'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('english'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    WHEN ((lang)::text = 'sv'::text) THEN (setweight(to_tsvector('swedish'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('swedish'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    WHEN ((lang)::text = 'da'::text) THEN (setweight(to_tsvector('danish'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('danish'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    WHEN ((lang)::text = 'nb'::text) THEN (setweight(to_tsvector('norwegian'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('norwegian'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    WHEN ((lang)::text = 'fi'::text) THEN (setweight(to_tsvector('finnish'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('finnish'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    WHEN ((lang)::text = 'et'::text) THEN (setweight(to_tsvector('simple'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('simple'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    WHEN ((lang)::text = 'lv'::text) THEN (setweight(to_tsvector('simple'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('simple'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    WHEN ((lang)::text = 'lt'::text) THEN (setweight(to_tsvector('lithuanian'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('lithuanian'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    WHEN ((lang)::text = 'de'::text) THEN (setweight(to_tsvector('german'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('german'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    WHEN ((lang)::text = 'nl'::text) THEN (setweight(to_tsvector('dutch'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('dutch'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
    ELSE (setweight(to_tsvector('english'::regconfig, COALESCE(title, ''::text)), 'A'::"char") || setweight(to_tsvector('english'::regconfig, COALESCE(body, ''::text)), 'B'::"char"))
END) STORED,
    private boolean DEFAULT false NOT NULL
);
CREATE TABLE public.security_policy (
    id uuid NOT NULL,
    credential_policy character varying(16) NOT NULL,
    allowed_authenticators jsonb NOT NULL,
    device_bound_from date,
    session_idle_minutes integer,
    session_absolute_hours integer,
    updated_at timestamp with time zone NOT NULL,
    updated_by_id uuid,
    CONSTRAINT security_policy_absolute_positive CHECK (((session_absolute_hours IS NULL) OR (session_absolute_hours > 0))),
    CONSTRAINT security_policy_idle_positive CHECK (((session_idle_minutes IS NULL) OR (session_idle_minutes > 0))),
    CONSTRAINT security_policy_session_absolute_hours_check CHECK ((session_absolute_hours >= 0)),
    CONSTRAINT security_policy_session_idle_minutes_check CHECK ((session_idle_minutes >= 0))
);
CREATE TABLE public.soa_unit (
    id uuid NOT NULL,
    reference character varying(64) NOT NULL,
    title character varying(300) NOT NULL,
    applicability character varying(16) NOT NULL,
    applicability_reason text NOT NULL,
    applicability_decided_at timestamp with time zone,
    status_note text NOT NULL,
    version integer NOT NULL,
    removed_at timestamp with time zone,
    applicability_decided_by_id uuid,
    compliance_status_id uuid NOT NULL,
    removed_by_id uuid,
    scope_id uuid NOT NULL,
    CONSTRAINT soa_unit_version_check CHECK ((version >= 0))
);
CREATE TABLE public.source (
    id uuid NOT NULL,
    name character varying(200) NOT NULL,
    url character varying(2000) NOT NULL,
    check_frequency character varying(16) NOT NULL,
    active boolean NOT NULL,
    authority_id uuid,
    kind_id uuid NOT NULL,
    private boolean DEFAULT false NOT NULL
);
CREATE TABLE public.source_check (
    id uuid NOT NULL,
    checked_at timestamp with time zone NOT NULL,
    status character varying(16) NOT NULL,
    items_found integer NOT NULL,
    error text NOT NULL,
    kind character varying(16) NOT NULL,
    subject_type character varying(16) NOT NULL,
    subject_id uuid,
    source_id uuid NOT NULL,
    agent_run_id uuid,
    CONSTRAINT source_check_items_found_check CHECK ((items_found >= 0)),
    CONSTRAINT source_check_recheck_names_a_subject CHECK (((((kind)::text = 'recheck'::text) AND (NOT ((subject_type)::text = ''::text)) AND (subject_id IS NOT NULL)) OR ((NOT ((kind)::text = 'recheck'::text)) AND ((subject_type)::text = ''::text) AND (subject_id IS NULL))))
);
CREATE TABLE public.source_kind (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT source_kind_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT source_kind_version_check CHECK ((version >= 0))
);
CREATE TABLE public.source_kind_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.tagging (
    id uuid NOT NULL,
    subject_type character varying(64) NOT NULL,
    subject_id uuid NOT NULL,
    created_at timestamp with time zone NOT NULL,
    tag_id uuid NOT NULL
);
CREATE TABLE public.taxonomy_term (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    created timestamp with time zone NOT NULL,
    parent_id uuid,
    dimension_id uuid NOT NULL,
    applied_by_proposal_id uuid,
    jurisdiction_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT taxonomy_term_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT taxonomy_term_version_check CHECK ((version >= 0))
);
CREATE TABLE public.taxonomy_term_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    term_id uuid NOT NULL
);
CREATE TABLE public.team (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    email character varying(254) NOT NULL,
    org_unit_id uuid,
    CONSTRAINT team_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT team_version_check CHECK ((version >= 0))
);
CREATE TABLE public.team_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.team_member (
    id uuid NOT NULL,
    team_id uuid NOT NULL,
    user_id uuid NOT NULL
);
CREATE TABLE public.tenant_agent (
    id uuid NOT NULL,
    enabled boolean NOT NULL,
    cadence character varying(16) NOT NULL,
    run_weekday smallint,
    run_hour smallint,
    next_run_at timestamp with time zone,
    scope jsonb NOT NULL,
    paused_at timestamp with time zone,
    pause_reason text NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    agent_id uuid NOT NULL,
    paused_by_id uuid,
    updated_by_id uuid,
    CONSTRAINT tenant_agent_run_hour_check CHECK ((run_hour >= 0)),
    CONSTRAINT tenant_agent_run_hour_range CHECK (((run_hour IS NULL) OR (run_hour <= 23))),
    CONSTRAINT tenant_agent_run_weekday_check CHECK ((run_weekday >= 0)),
    CONSTRAINT tenant_agent_run_weekday_range CHECK (((run_weekday IS NULL) OR ((run_weekday >= 1) AND (run_weekday <= 7))))
);
CREATE TABLE public.tenant_agent_budget (
    id uuid NOT NULL,
    monthly_cap numeric(10,2) NOT NULL,
    currency character varying(3) NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    updated_by_id uuid,
    CONSTRAINT tenant_agent_budget_not_negative CHECK ((monthly_cap >= (0)::numeric))
);
CREATE TABLE public.tenant_obligation (
    id uuid NOT NULL,
    applicability character varying(16) NOT NULL,
    applicability_reason text NOT NULL,
    applicability_decided_at timestamp with time zone,
    status_note text NOT NULL,
    process character varying(200) NOT NULL,
    system character varying(200) NOT NULL,
    evidence_location character varying(500) NOT NULL,
    next_review_date date,
    version integer NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    applicability_decided_by_id uuid,
    compliance_contact_id uuid,
    compliance_status_id uuid NOT NULL,
    first_line_owner_id uuid,
    obligation_id uuid NOT NULL,
    owner_team_id uuid,
    risk_rating_id uuid,
    CONSTRAINT tenant_obligation_version_check CHECK ((version >= 0))
);
CREATE TABLE public.tenant_obligation_scope (
    id uuid NOT NULL,
    applicability character varying(16) NOT NULL,
    applicability_reason text NOT NULL,
    applicability_decided_at timestamp with time zone,
    status_note text NOT NULL,
    process character varying(200) NOT NULL,
    system character varying(200) NOT NULL,
    evidence_location character varying(500) NOT NULL,
    next_review_date date,
    version integer NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    applicability_decided_by_id uuid,
    compliance_status_id uuid NOT NULL,
    org_unit_id uuid NOT NULL,
    owner_id uuid,
    owner_team_id uuid,
    product_id uuid,
    risk_rating_id uuid,
    tenant_obligation_id uuid NOT NULL,
    CONSTRAINT tenant_obligation_scope_one_owner_kind CHECK (((owner_id IS NULL) OR (owner_team_id IS NULL))),
    CONSTRAINT tenant_obligation_scope_version_check CHECK ((version >= 0))
);
CREATE TABLE public.tenant_product (
    id uuid NOT NULL,
    name character varying(200) NOT NULL,
    description text NOT NULL,
    status character varying(8) NOT NULL,
    launch_date date,
    version integer NOT NULL,
    org_unit_id uuid,
    owner_user_id uuid,
    CONSTRAINT tenant_product_version_check CHECK ((version >= 0))
);
CREATE TABLE public.tenant_product_term (
    id uuid NOT NULL,
    product_id uuid NOT NULL,
    term_id uuid NOT NULL
);
CREATE TABLE public.tenant_reach (
    id uuid NOT NULL,
    enabled boolean NOT NULL,
    changed_at timestamp with time zone,
    changed_by_id uuid,
    request_id uuid
);
CREATE TABLE public.tenant_reach_request (
    id uuid NOT NULL,
    requested_at timestamp with time zone NOT NULL,
    status character varying(16) NOT NULL,
    decided_at timestamp with time zone,
    version integer NOT NULL,
    decided_by_id uuid,
    requested_by_id uuid NOT NULL,
    CONSTRAINT tenant_reach_request_decision_names_a_person CHECK ((((decided_at IS NULL) AND (decided_by_id IS NULL)) OR ((decided_at IS NOT NULL) AND (decided_by_id IS NOT NULL)))),
    CONSTRAINT tenant_reach_request_four_eyes CHECK (((decided_by_id IS NULL) OR (decided_by_id <> requested_by_id))),
    CONSTRAINT tenant_reach_request_version_check CHECK ((version >= 0))
);
CREATE TABLE public.tenant_role (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    permissions character varying(64)[] NOT NULL,
    CONSTRAINT tenant_role_sort_order_check CHECK ((sort_order >= 0))
);
CREATE TABLE public.tenant_role_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.tenant_tag (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    CONSTRAINT tenant_tag_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT tenant_tag_version_check CHECK ((version >= 0))
);
CREATE TABLE public.tenant_tag_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.term_dimension (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    restricts_footprint boolean NOT NULL,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT term_dimension_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT term_dimension_version_check CHECK ((version >= 0))
);
CREATE TABLE public.term_dimension_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.urgency (
    id uuid NOT NULL,
    key character varying(80) NOT NULL,
    kind character varying(40),
    usage_note text NOT NULL,
    sort_order integer NOT NULL,
    active boolean NOT NULL,
    is_system boolean NOT NULL,
    is_default boolean NOT NULL,
    created timestamp with time zone NOT NULL,
    version integer NOT NULL,
    verified_origin character varying(16) NOT NULL,
    ordinal integer NOT NULL,
    sla_days integer,
    applied_by_proposal_id uuid,
    verified_by_agent_id uuid,
    CONSTRAINT urgency_ordinal_check CHECK ((ordinal >= 0)),
    CONSTRAINT urgency_sla_days_check CHECK ((sla_days >= 0)),
    CONSTRAINT urgency_sort_order_check CHECK ((sort_order >= 0)),
    CONSTRAINT urgency_version_check CHECK ((version >= 0))
);
CREATE TABLE public.urgency_label (
    id uuid NOT NULL,
    language character varying(8) NOT NULL,
    text character varying(200) NOT NULL,
    is_original boolean NOT NULL,
    is_machine boolean NOT NULL,
    vocabulary_id uuid NOT NULL
);
CREATE TABLE public.verification (
    id uuid NOT NULL,
    subject_type character varying(32) NOT NULL,
    subject_id uuid NOT NULL,
    verified_at timestamp with time zone NOT NULL,
    outcome character varying(32) NOT NULL,
    note text NOT NULL,
    verified_by_id uuid
);
CREATE TABLE public.vocabulary_suggestion (
    id uuid NOT NULL,
    list_name character varying(40) NOT NULL,
    key character varying(80) NOT NULL,
    labels jsonb NOT NULL,
    usage_note text NOT NULL,
    created_at timestamp with time zone NOT NULL,
    resolved_at timestamp with time zone,
    status character varying(16) NOT NULL,
    suggested_by_id uuid NOT NULL
);
CREATE TABLE public.watched_market (
    id uuid NOT NULL,
    added_at timestamp with time zone NOT NULL,
    added_by_id uuid,
    jurisdiction_id uuid NOT NULL
);
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.agent_access_call
    ADD CONSTRAINT agent_access_call_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.agent_access_department
    ADD CONSTRAINT agent_access_department_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.agent_access_department
    ADD CONSTRAINT agent_access_department_unique UNIQUE (agent_access_id, department_id);
ALTER TABLE ONLY public.agent_access
    ADD CONSTRAINT agent_access_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.agent_access_product
    ADD CONSTRAINT agent_access_product_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.agent_access_product
    ADD CONSTRAINT agent_access_product_unique UNIQUE (agent_access_id, product_id);
ALTER TABLE ONLY public.agent
    ADD CONSTRAINT agent_key_key UNIQUE (key);
ALTER TABLE ONLY public.agent
    ADD CONSTRAINT agent_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.agent_run
    ADD CONSTRAINT agent_run_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.agent_version
    ADD CONSTRAINT agent_version_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.agent_version
    ADD CONSTRAINT agent_version_unique UNIQUE (agent_id, version_number);
ALTER TABLE ONLY public.ai_generation
    ADD CONSTRAINT ai_generation_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.app_user
    ADD CONSTRAINT app_user_email_key UNIQUE (email);
ALTER TABLE ONLY public.app_user
    ADD CONSTRAINT app_user_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.audit_event
    ADD CONSTRAINT audit_event_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.authority
    ADD CONSTRAINT authority_key_key UNIQUE (key);
ALTER TABLE ONLY public.authority
    ADD CONSTRAINT authority_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.briefing_item
    ADD CONSTRAINT briefing_item_one_per_case UNIQUE (briefing_id, case_id);
ALTER TABLE ONLY public.briefing_item
    ADD CONSTRAINT briefing_item_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.briefing
    ADD CONSTRAINT briefing_one_per_week UNIQUE (week_start);
ALTER TABLE ONLY public.briefing
    ADD CONSTRAINT briefing_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.calendar_feed
    ADD CONSTRAINT calendar_feed_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.calendar_feed
    ADD CONSTRAINT calendar_feed_token_prefix_key UNIQUE (token_prefix);
ALTER TABLE ONLY public.case_obligation_link
    ADD CONSTRAINT case_obligation_link_one_decision UNIQUE (case_id, obligation_id);
ALTER TABLE ONLY public.case_obligation_link
    ADD CONSTRAINT case_obligation_link_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.case_sub_status
    ADD CONSTRAINT case_sub_status_key_unique UNIQUE (key);
ALTER TABLE ONLY public.case_sub_status_label
    ADD CONSTRAINT case_sub_status_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.case_sub_status_label
    ADD CONSTRAINT case_sub_status_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.case_sub_status
    ADD CONSTRAINT case_sub_status_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.case_transition
    ADD CONSTRAINT case_transition_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_one_per_tenant UNIQUE (change_id);
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.change_document
    ADD CONSTRAINT change_document_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.change_document
    ADD CONSTRAINT change_document_url_unique UNIQUE (change_id, url);
ALTER TABLE ONLY public.change_event
    ADD CONSTRAINT change_event_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.change_obligation
    ADD CONSTRAINT change_obligation_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.change_obligation
    ADD CONSTRAINT change_obligation_unique UNIQUE (change_id, obligation_id);
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_flag_unique UNIQUE (change_id, flag_id);
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_term_unique UNIQUE (change_id, term_id);
ALTER TABLE ONLY public.change_type
    ADD CONSTRAINT change_type_key_unique UNIQUE (key);
ALTER TABLE ONLY public.change_type_label
    ADD CONSTRAINT change_type_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.change_type_label
    ADD CONSTRAINT change_type_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.change_type
    ADD CONSTRAINT change_type_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.close_reason
    ADD CONSTRAINT close_reason_key_unique UNIQUE (key);
ALTER TABLE ONLY public.close_reason_label
    ADD CONSTRAINT close_reason_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.close_reason_label
    ADD CONSTRAINT close_reason_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.close_reason
    ADD CONSTRAINT close_reason_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.comment_mention
    ADD CONSTRAINT comment_mention_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.comment_mention
    ADD CONSTRAINT comment_mention_unique UNIQUE (comment_id, user_id);
ALTER TABLE ONLY public.comment
    ADD CONSTRAINT comment_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.comment_revision
    ADD CONSTRAINT comment_revision_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.compliance_assessment
    ADD CONSTRAINT compliance_assessment_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.compliance_status
    ADD CONSTRAINT compliance_status_key_unique UNIQUE (key);
ALTER TABLE ONLY public.compliance_status_label
    ADD CONSTRAINT compliance_status_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.compliance_status_label
    ADD CONSTRAINT compliance_status_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.compliance_status
    ADD CONSTRAINT compliance_status_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.dismissal_reason
    ADD CONSTRAINT dismissal_reason_key_unique UNIQUE (key);
ALTER TABLE ONLY public.dismissal_reason_label
    ADD CONSTRAINT dismissal_reason_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.dismissal_reason_label
    ADD CONSTRAINT dismissal_reason_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.dismissal_reason
    ADD CONSTRAINT dismissal_reason_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_unique UNIQUE (recurring_duty_id, org_unit_id, due_date);
ALTER TABLE ONLY public.duty_type
    ADD CONSTRAINT duty_type_key_unique UNIQUE (key);
ALTER TABLE ONLY public.duty_type_label
    ADD CONSTRAINT duty_type_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.duty_type_label
    ADD CONSTRAINT duty_type_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.duty_type
    ADD CONSTRAINT duty_type_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.effort_size
    ADD CONSTRAINT effort_size_key_unique UNIQUE (key);
ALTER TABLE ONLY public.effort_size_label
    ADD CONSTRAINT effort_size_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.effort_size_label
    ADD CONSTRAINT effort_size_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.effort_size
    ADD CONSTRAINT effort_size_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.email_message
    ADD CONSTRAINT email_message_once_a_day UNIQUE (user_id, template, subject_type, subject_id, sent_on);
ALTER TABLE ONLY public.email_message
    ADD CONSTRAINT email_message_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.entity_scope_exclusion
    ADD CONSTRAINT entity_scope_exclusion_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.entity_scope_exclusion
    ADD CONSTRAINT entity_scope_exclusion_unique UNIQUE (org_unit_id, term_id);
ALTER TABLE ONLY public.eval_question
    ADD CONSTRAINT eval_question_key_key UNIQUE (key);
ALTER TABLE ONLY public.eval_question
    ADD CONSTRAINT eval_question_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.eval_run
    ADD CONSTRAINT eval_run_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.evidence
    ADD CONSTRAINT evidence_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.export_job
    ADD CONSTRAINT export_job_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.flag
    ADD CONSTRAINT flag_key_unique UNIQUE (key);
ALTER TABLE ONLY public.flag_label
    ADD CONSTRAINT flag_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.flag_label
    ADD CONSTRAINT flag_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.flag
    ADD CONSTRAINT flag_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.footprint_change_add
    ADD CONSTRAINT footprint_change_add_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.footprint_change_add
    ADD CONSTRAINT footprint_change_add_unique UNIQUE (request_id, term_id);
ALTER TABLE ONLY public.footprint_change_entity_term
    ADD CONSTRAINT footprint_change_entity_term_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.footprint_change_entity_term
    ADD CONSTRAINT footprint_change_entity_term_unique UNIQUE (request_id, org_unit_id, term_id);
ALTER TABLE ONLY public.footprint_change_remove
    ADD CONSTRAINT footprint_change_remove_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.footprint_change_remove
    ADD CONSTRAINT footprint_change_remove_unique UNIQUE (request_id, term_id);
ALTER TABLE ONLY public.footprint_change_request
    ADD CONSTRAINT footprint_change_request_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.footprint_change_scope_item
    ADD CONSTRAINT footprint_change_scope_item_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.footprint_change_scope_item
    ADD CONSTRAINT footprint_change_scope_item_unique UNIQUE (request_id, scope_item_id);
ALTER TABLE ONLY public.footprint_history
    ADD CONSTRAINT footprint_history_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.footprint_term
    ADD CONSTRAINT footprint_term_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.footprint_term
    ADD CONSTRAINT footprint_term_unique UNIQUE (term_id);
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.gap_source
    ADD CONSTRAINT gap_source_key_unique UNIQUE (key);
ALTER TABLE ONLY public.gap_source_label
    ADD CONSTRAINT gap_source_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.gap_source_label
    ADD CONSTRAINT gap_source_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.gap_source
    ADD CONSTRAINT gap_source_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.gap_status
    ADD CONSTRAINT gap_status_key_unique UNIQUE (key);
ALTER TABLE ONLY public.gap_status_label
    ADD CONSTRAINT gap_status_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.gap_status_label
    ADD CONSTRAINT gap_status_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.gap_status
    ADD CONSTRAINT gap_status_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.impact_assessment
    ADD CONSTRAINT impact_assessment_case_id_key UNIQUE (case_id);
ALTER TABLE ONLY public.impact_assessment
    ADD CONSTRAINT impact_assessment_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.instrument_level
    ADD CONSTRAINT instrument_level_key_unique UNIQUE (key);
ALTER TABLE ONLY public.instrument_level_label
    ADD CONSTRAINT instrument_level_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.instrument_level_label
    ADD CONSTRAINT instrument_level_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.instrument_level
    ADD CONSTRAINT instrument_level_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.instrument
    ADD CONSTRAINT instrument_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.instrument_relation
    ADD CONSTRAINT instrument_relation_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.instrument_relation
    ADD CONSTRAINT instrument_relation_unique UNIQUE (from_instrument_id, to_instrument_id, relation_type_id);
ALTER TABLE ONLY public.instrument
    ADD CONSTRAINT instrument_stable_key_key UNIQUE (stable_key);
ALTER TABLE ONLY public.instrument_summary
    ADD CONSTRAINT instrument_summary_language_unique UNIQUE (instrument_id, language_id);
ALTER TABLE ONLY public.instrument_summary
    ADD CONSTRAINT instrument_summary_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.instrument_title
    ADD CONSTRAINT instrument_title_language_unique UNIQUE (instrument_id, language_id);
ALTER TABLE ONLY public.instrument_title
    ADD CONSTRAINT instrument_title_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.internal_item
    ADD CONSTRAINT internal_item_kind_name_unique UNIQUE (kind_id, name);
ALTER TABLE ONLY public.internal_item
    ADD CONSTRAINT internal_item_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.internal_link
    ADD CONSTRAINT internal_link_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.interpretation
    ADD CONSTRAINT interpretation_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.interpretation
    ADD CONSTRAINT interpretation_version_unique UNIQUE (tenant_obligation_id, version_number);
ALTER TABLE ONLY public.jurisdiction
    ADD CONSTRAINT jurisdiction_key_unique UNIQUE (key);
ALTER TABLE ONLY public.jurisdiction_label
    ADD CONSTRAINT jurisdiction_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.jurisdiction_label
    ADD CONSTRAINT jurisdiction_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.jurisdiction
    ADD CONSTRAINT jurisdiction_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.language
    ADD CONSTRAINT language_key_key UNIQUE (key);
ALTER TABLE ONLY public.language
    ADD CONSTRAINT language_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.library_tag
    ADD CONSTRAINT library_tag_key_unique UNIQUE (key);
ALTER TABLE ONLY public.library_tag_label
    ADD CONSTRAINT library_tag_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.library_tag_label
    ADD CONSTRAINT library_tag_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.library_tag
    ADD CONSTRAINT library_tag_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.licence
    ADD CONSTRAINT licence_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.licence_service_term
    ADD CONSTRAINT licence_service_term_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.licence_service_term
    ADD CONSTRAINT licence_service_term_unique UNIQUE (licence_id, term_id);
ALTER TABLE ONLY public.link_kind
    ADD CONSTRAINT link_kind_key_unique UNIQUE (key);
ALTER TABLE ONLY public.link_kind_label
    ADD CONSTRAINT link_kind_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.link_kind_label
    ADD CONSTRAINT link_kind_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.link_kind
    ADD CONSTRAINT link_kind_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.login_event
    ADD CONSTRAINT login_event_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.membership
    ADD CONSTRAINT membership_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.membership_role
    ADD CONSTRAINT membership_role_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.membership_role
    ADD CONSTRAINT membership_role_unique UNIQUE (membership_id, role_id);
ALTER TABLE ONLY public.membership
    ADD CONSTRAINT membership_tenant_user_unique UNIQUE (user_id);
ALTER TABLE ONLY public.notification
    ADD CONSTRAINT notification_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.obligation
    ADD CONSTRAINT obligation_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.obligation_provision
    ADD CONSTRAINT obligation_provision_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.obligation_provision
    ADD CONSTRAINT obligation_provision_unique UNIQUE (obligation_id, provision_id);
ALTER TABLE ONLY public.obligation_relation
    ADD CONSTRAINT obligation_relation_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.obligation_relation
    ADD CONSTRAINT obligation_relation_unique UNIQUE (from_obligation_id, to_obligation_id);
ALTER TABLE ONLY public.obligation
    ADD CONSTRAINT obligation_stable_key_key UNIQUE (stable_key);
ALTER TABLE ONLY public.obligation_summary
    ADD CONSTRAINT obligation_summary_language_unique UNIQUE (version_id, language_id);
ALTER TABLE ONLY public.obligation_summary
    ADD CONSTRAINT obligation_summary_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.obligation_tag
    ADD CONSTRAINT obligation_tag_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.obligation_tag
    ADD CONSTRAINT obligation_tag_unique UNIQUE (obligation_id, tag_id);
ALTER TABLE ONLY public.obligation_term
    ADD CONSTRAINT obligation_term_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.obligation_term
    ADD CONSTRAINT obligation_term_unique UNIQUE (obligation_id, term_id);
ALTER TABLE ONLY public.obligation_title
    ADD CONSTRAINT obligation_title_language_unique UNIQUE (obligation_id, language_id);
ALTER TABLE ONLY public.obligation_title
    ADD CONSTRAINT obligation_title_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.obligation_version
    ADD CONSTRAINT obligation_version_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.obligation_version
    ADD CONSTRAINT obligation_version_unique UNIQUE (obligation_id, version_number);
ALTER TABLE ONLY public.org_unit
    ADD CONSTRAINT org_unit_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.outbox_cursor
    ADD CONSTRAINT outbox_cursor_name_key UNIQUE (name);
ALTER TABLE ONLY public.outbox_cursor
    ADD CONSTRAINT outbox_cursor_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.outbox_event
    ADD CONSTRAINT outbox_event_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.platform_role_assignment
    ADD CONSTRAINT platform_role_assignment_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.platform_role_assignment
    ADD CONSTRAINT platform_role_assignment_unique UNIQUE (user_id, role_id);
ALTER TABLE ONLY public.platform_role
    ADD CONSTRAINT platform_role_key_unique UNIQUE (key);
ALTER TABLE ONLY public.platform_role_label
    ADD CONSTRAINT platform_role_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.platform_role_label
    ADD CONSTRAINT platform_role_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.platform_role
    ADD CONSTRAINT platform_role_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.problem_report
    ADD CONSTRAINT problem_report_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.proposal_batch_row
    ADD CONSTRAINT proposal_batch_row_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.proposal_batch_row
    ADD CONSTRAINT proposal_batch_row_unique UNIQUE (proposal_id, subject_type, subject_id);
ALTER TABLE ONLY public.proposal
    ADD CONSTRAINT proposal_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.provision_kind
    ADD CONSTRAINT provision_kind_key_unique UNIQUE (key);
ALTER TABLE ONLY public.provision_kind_label
    ADD CONSTRAINT provision_kind_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.provision_kind_label
    ADD CONSTRAINT provision_kind_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.provision_kind
    ADD CONSTRAINT provision_kind_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.provision
    ADD CONSTRAINT provision_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.provision
    ADD CONSTRAINT provision_stable_key_key UNIQUE (stable_key);
ALTER TABLE ONLY public.provision_text
    ADD CONSTRAINT provision_text_language_unique UNIQUE (version_id, language_id);
ALTER TABLE ONLY public.provision_text
    ADD CONSTRAINT provision_text_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.provision_version
    ADD CONSTRAINT provision_version_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.provision_version
    ADD CONSTRAINT provision_version_unique UNIQUE (provision_id, version_number);
ALTER TABLE ONLY public.recurring_duty
    ADD CONSTRAINT recurring_duty_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.register_entry
    ADD CONSTRAINT register_entry_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.register_entry
    ADD CONSTRAINT register_entry_unique UNIQUE (org_unit_id, authority_id);
ALTER TABLE ONLY public.register_lookup
    ADD CONSTRAINT register_lookup_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_stable_key_key UNIQUE (stable_key);
ALTER TABLE ONLY public.rejection_reason
    ADD CONSTRAINT rejection_reason_key_unique UNIQUE (key);
ALTER TABLE ONLY public.rejection_reason_label
    ADD CONSTRAINT rejection_reason_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.rejection_reason_label
    ADD CONSTRAINT rejection_reason_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.rejection_reason
    ADD CONSTRAINT rejection_reason_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.relation_type
    ADD CONSTRAINT relation_type_key_unique UNIQUE (key);
ALTER TABLE ONLY public.relation_type_label
    ADD CONSTRAINT relation_type_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.relation_type_label
    ADD CONSTRAINT relation_type_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.relation_type
    ADD CONSTRAINT relation_type_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.research_request
    ADD CONSTRAINT research_request_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.risk_acceptance_reason
    ADD CONSTRAINT risk_acceptance_reason_key_unique UNIQUE (key);
ALTER TABLE ONLY public.risk_acceptance_reason_label
    ADD CONSTRAINT risk_acceptance_reason_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.risk_acceptance_reason_label
    ADD CONSTRAINT risk_acceptance_reason_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.risk_acceptance_reason
    ADD CONSTRAINT risk_acceptance_reason_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.risk_rating
    ADD CONSTRAINT risk_rating_key_unique UNIQUE (key);
ALTER TABLE ONLY public.risk_rating_label
    ADD CONSTRAINT risk_rating_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.risk_rating_label
    ADD CONSTRAINT risk_rating_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.risk_rating
    ADD CONSTRAINT risk_rating_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.scope_item
    ADD CONSTRAINT scope_item_key_unique UNIQUE (key);
ALTER TABLE ONLY public.scope_item
    ADD CONSTRAINT scope_item_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.search_chunk
    ADD CONSTRAINT search_chunk_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.search_chunk
    ADD CONSTRAINT search_chunk_source_unique UNIQUE (source_type, source_id, lang);
ALTER TABLE ONLY public.security_policy
    ADD CONSTRAINT security_policy_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.soa_unit
    ADD CONSTRAINT soa_unit_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.source_check
    ADD CONSTRAINT source_check_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.source_kind
    ADD CONSTRAINT source_kind_key_unique UNIQUE (key);
ALTER TABLE ONLY public.source_kind_label
    ADD CONSTRAINT source_kind_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.source_kind_label
    ADD CONSTRAINT source_kind_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.source_kind
    ADD CONSTRAINT source_kind_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.source
    ADD CONSTRAINT source_name_key UNIQUE (name);
ALTER TABLE ONLY public.source
    ADD CONSTRAINT source_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tagging
    ADD CONSTRAINT tagging_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tagging
    ADD CONSTRAINT tagging_unique UNIQUE (tag_id, subject_type, subject_id);
ALTER TABLE ONLY public.taxonomy_term
    ADD CONSTRAINT taxonomy_term_dimension_key_unique UNIQUE (dimension_id, key);
ALTER TABLE ONLY public.taxonomy_term
    ADD CONSTRAINT taxonomy_term_jurisdiction_id_key UNIQUE (jurisdiction_id);
ALTER TABLE ONLY public.taxonomy_term_label
    ADD CONSTRAINT taxonomy_term_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.taxonomy_term_label
    ADD CONSTRAINT taxonomy_term_label_unique UNIQUE (term_id, language);
ALTER TABLE ONLY public.taxonomy_term
    ADD CONSTRAINT taxonomy_term_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.team
    ADD CONSTRAINT team_key_unique UNIQUE (key);
ALTER TABLE ONLY public.team_label
    ADD CONSTRAINT team_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.team_label
    ADD CONSTRAINT team_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.team_member
    ADD CONSTRAINT team_member_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.team_member
    ADD CONSTRAINT team_member_unique UNIQUE (team_id, user_id);
ALTER TABLE ONLY public.team
    ADD CONSTRAINT team_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_agent_budget
    ADD CONSTRAINT tenant_agent_budget_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_agent
    ADD CONSTRAINT tenant_agent_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_agent
    ADD CONSTRAINT tenant_agent_unique UNIQUE (agent_id);
ALTER TABLE ONLY public.content_language
    ADD CONSTRAINT tenant_content_language_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_scope_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_scope_unique UNIQUE NULLS NOT DISTINCT (tenant_obligation_id, org_unit_id, product_id);
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_unique UNIQUE (obligation_id);
ALTER TABLE ONLY public.organisation
    ADD CONSTRAINT tenant_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_product
    ADD CONSTRAINT tenant_product_name_unique UNIQUE (name);
ALTER TABLE ONLY public.tenant_product
    ADD CONSTRAINT tenant_product_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_product_term
    ADD CONSTRAINT tenant_product_term_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_product_term
    ADD CONSTRAINT tenant_product_term_unique UNIQUE (product_id, term_id);
ALTER TABLE ONLY public.tenant_reach
    ADD CONSTRAINT tenant_reach_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_reach_request
    ADD CONSTRAINT tenant_reach_request_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_role
    ADD CONSTRAINT tenant_role_key_unique UNIQUE (key);
ALTER TABLE ONLY public.tenant_role_label
    ADD CONSTRAINT tenant_role_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_role_label
    ADD CONSTRAINT tenant_role_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.tenant_role
    ADD CONSTRAINT tenant_role_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_tag
    ADD CONSTRAINT tenant_tag_key_unique UNIQUE (key);
ALTER TABLE ONLY public.tenant_tag_label
    ADD CONSTRAINT tenant_tag_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.tenant_tag_label
    ADD CONSTRAINT tenant_tag_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.tenant_tag
    ADD CONSTRAINT tenant_tag_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.term_dimension
    ADD CONSTRAINT term_dimension_key_unique UNIQUE (key);
ALTER TABLE ONLY public.term_dimension_label
    ADD CONSTRAINT term_dimension_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.term_dimension_label
    ADD CONSTRAINT term_dimension_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.term_dimension
    ADD CONSTRAINT term_dimension_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.urgency
    ADD CONSTRAINT urgency_key_unique UNIQUE (key);
ALTER TABLE ONLY public.urgency_label
    ADD CONSTRAINT urgency_label_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.urgency_label
    ADD CONSTRAINT urgency_label_unique UNIQUE (vocabulary_id, language);
ALTER TABLE ONLY public.urgency
    ADD CONSTRAINT urgency_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.verification
    ADD CONSTRAINT verification_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.vocabulary_suggestion
    ADD CONSTRAINT vocabulary_suggestion_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.watched_market
    ADD CONSTRAINT watched_market_pkey PRIMARY KEY (id);
ALTER TABLE ONLY public.watched_market
    ADD CONSTRAINT watched_market_unique UNIQUE (jurisdiction_id);
CREATE INDEX action_case_id_e901a59c ON public.action USING btree (case_id);
CREATE INDEX action_created_by_id_1ccc6e3d ON public.action USING btree (created_by_id);
CREATE INDEX action_done_by_id_729bd03b ON public.action USING btree (done_by_id);
CREATE INDEX action_open_due_idx ON public.action USING btree (due_date) WHERE ((done_at IS NULL) AND (removed_at IS NULL));
CREATE INDEX action_owner_id_72db5059 ON public.action USING btree (owner_id);
CREATE INDEX action_removed_by_id_80182509 ON public.action USING btree (removed_by_id);
CREATE INDEX agent_access_call_acting_user_id_84034b55 ON public.agent_access_call USING btree (acting_user_id);
CREATE INDEX agent_access_call_agent_access_id_445520d8 ON public.agent_access_call USING btree (agent_access_id);
CREATE INDEX agent_access_call_api_key_id_61d8e4d2 ON public.agent_access_call USING btree (api_key_id);
CREATE INDEX agent_access_call_entry_idx ON public.agent_access_call USING btree (agent_access_id, at DESC);
CREATE INDEX agent_access_created_by_id_b8c98d5e ON public.agent_access USING btree (created_by_id);
CREATE INDEX agent_access_department_agent_access_id_97024cb8 ON public.agent_access_department USING btree (agent_access_id);
CREATE INDEX agent_access_department_department_id_cd57b2e8 ON public.agent_access_department USING btree (department_id);
CREATE INDEX agent_access_owner_team_id_73da4e8c ON public.agent_access USING btree (owner_team_id);
CREATE INDEX agent_access_product_agent_access_id_39e0d7c7 ON public.agent_access_product USING btree (agent_access_id);
CREATE INDEX agent_access_product_product_id_458b29c3 ON public.agent_access_product USING btree (product_id);
CREATE INDEX agent_access_revoked_by_id_4c9f09d5 ON public.agent_access USING btree (revoked_by_id);
CREATE UNIQUE INDEX agent_access_tenant_id_id_unique ON public.agent_access USING btree (id);
CREATE INDEX agent_key_f3071720_like ON public.agent USING btree (key varchar_pattern_ops);
CREATE INDEX agent_run_agent_id_c7f96759 ON public.agent_run USING btree (agent_id);
CREATE INDEX agent_run_agent_version_id_47ed4757 ON public.agent_run USING btree (agent_version_id);
CREATE INDEX agent_run_api_key_id_062c457d ON public.agent_run USING btree (api_key_id);
CREATE UNIQUE INDEX agent_run_idempotency_unique ON public.agent_run USING btree (api_key_id, idempotency_key) WHERE (NOT ((idempotency_key)::text = ''::text));
CREATE INDEX agent_run_interrupted_by_id_78465308 ON public.agent_run USING btree (interrupted_by_id);
CREATE INDEX agent_run_requested_by_id_659d3fa3 ON public.agent_run USING btree (requested_by_id);
CREATE INDEX agent_run_research_request_id_85ab8df9 ON public.agent_run USING btree (research_request_id);
CREATE INDEX agent_run_tenant_agent_id_6c15a3fe ON public.agent_run USING btree (tenant_agent_id);
CREATE INDEX agent_run_tenant_idx ON public.agent_run USING btree (started_at DESC);
CREATE INDEX agent_version_agent_id_fe40f9d7 ON public.agent_version USING btree (agent_id);
CREATE INDEX agent_version_published_by_id_608316f8 ON public.agent_version USING btree (published_by_id);
CREATE INDEX ai_generation_agent_run_id_87170f00 ON public.ai_generation USING btree (agent_run_id);
CREATE INDEX ai_generation_asker_id_fce8d1cb ON public.ai_generation USING btree (asker_id);
CREATE INDEX ai_generation_reviewed_by_id_3d7b687f ON public.ai_generation USING btree (reviewed_by_id);
CREATE INDEX ai_generation_subject_idx ON public.ai_generation USING btree (subject_type, subject_id);
CREATE INDEX ai_generation_tenant_idx ON public.ai_generation USING btree (created_at DESC);
CREATE INDEX app_user_locale_id_a804377a ON public.app_user USING btree (locale_id);
CREATE INDEX audit_event_subject ON public.audit_event USING btree (subject_type, subject_id);
CREATE INDEX audit_event_tenant_created ON public.audit_event USING btree (created);
CREATE INDEX authority_jurisdiction_id_1e3cc62c ON public.authority USING btree (jurisdiction_id);
CREATE INDEX authority_key_ec97f097_like ON public.authority USING btree (key varchar_pattern_ops);
CREATE INDEX briefing_item_briefing_id_92006d48 ON public.briefing_item USING btree (briefing_id);
CREATE INDEX briefing_item_case_id_c8be87dc ON public.briefing_item USING btree (case_id);
CREATE INDEX calendar_feed_owner_idx ON public.calendar_feed USING btree (user_id);
CREATE INDEX calendar_feed_token_prefix_962118e0_like ON public.calendar_feed USING btree (token_prefix varchar_pattern_ops);
CREATE INDEX calendar_feed_user_id_36b0262f ON public.calendar_feed USING btree (user_id);
CREATE INDEX case_obligation_link_case_id_ba20141c ON public.case_obligation_link USING btree (case_id);
CREATE INDEX case_obligation_link_decided_by_id_8529ec3e ON public.case_obligation_link USING btree (decided_by_id);
CREATE INDEX case_obligation_link_obligation_id_20e10b68 ON public.case_obligation_link USING btree (obligation_id);
CREATE INDEX case_sub_status_key_2402e4e8 ON public.case_sub_status USING btree (key);
CREATE INDEX case_sub_status_key_2402e4e8_like ON public.case_sub_status USING btree (key varchar_pattern_ops);
CREATE INDEX case_sub_status_label_vocabulary_id_96f63602 ON public.case_sub_status_label USING btree (vocabulary_id);
CREATE INDEX case_transition_by_user_id_96bbef20 ON public.case_transition USING btree (by_user_id);
CREATE INDEX case_transition_case_id_13a4c49a ON public.case_transition USING btree (case_id);
CREATE INDEX case_transition_idx ON public.case_transition USING btree (case_id, at);
CREATE INDEX change_case_change_id_ce77bacb ON public.change_case USING btree (change_id);
CREATE INDEX change_case_close_reason_id_79640caf ON public.change_case USING btree (close_reason_id);
CREATE INDEX change_case_dismissed_by_id_eac35138 ON public.change_case USING btree (dismissed_by_id);
CREATE INDEX change_case_dismissed_reason_id_d0d58e42 ON public.change_case USING btree (dismissed_reason_id);
CREATE INDEX change_case_owner_id_7fe1660f ON public.change_case USING btree (owner_id);
CREATE INDEX change_case_owner_idx ON public.change_case USING btree (owner_id) WHERE (NOT ((status)::text = ANY (ARRAY[('closed'::character varying)::text, ('dismissed'::character varying)::text])));
CREATE INDEX change_case_owner_team_id_c5667b72 ON public.change_case USING btree (owner_team_id);
CREATE INDEX change_case_queue_idx ON public.change_case USING btree (status, urgency_id);
CREATE INDEX change_case_signed_off_by_id_265b081a ON public.change_case USING btree (signed_off_by_id);
CREATE INDEX change_case_signoff_requested_by_id_8fccff8b ON public.change_case USING btree (signoff_requested_by_id);
CREATE INDEX change_case_so_what_confirmed_by_id_91904138 ON public.change_case USING btree (so_what_confirmed_by_id);
CREATE INDEX change_case_sub_status_id_e7ab2e37 ON public.change_case USING btree (sub_status_id);
CREATE UNIQUE INDEX change_case_tenant_id_unique ON public.change_case USING btree (id);
CREATE INDEX change_case_triaged_by_id_b59a2ee9 ON public.change_case USING btree (triaged_by_id);
CREATE INDEX change_case_urgency_id_17f302cf ON public.change_case USING btree (urgency_id);
CREATE INDEX change_document_change_id_9c47700f ON public.change_document USING btree (change_id);
CREATE INDEX change_event_change_id_844210a8 ON public.change_event USING btree (change_id);
CREATE INDEX change_event_change_idx ON public.change_event USING btree (change_id, sort_order);
CREATE INDEX change_obligation_change_id_44c07721 ON public.change_obligation USING btree (change_id);
CREATE INDEX change_obligation_confirmed_by_agent_id_5557b602 ON public.change_obligation USING btree (confirmed_by_agent_id);
CREATE INDEX change_obligation_confirmed_by_api_key_id_2ed7f13c ON public.change_obligation USING btree (confirmed_by_api_key_id);
CREATE INDEX change_obligation_confirmed_by_id_93d0acb9 ON public.change_obligation USING btree (confirmed_by_id);
CREATE INDEX change_obligation_obligation_id_e3418d06 ON public.change_obligation USING btree (obligation_id);
CREATE INDEX change_obligation_suggested_by_agent_id_8fe626cd ON public.change_obligation USING btree (suggested_by_agent_id);
CREATE INDEX change_obligation_suggested_by_api_key_id_e3ee2ba3 ON public.change_obligation USING btree (suggested_by_api_key_id);
CREATE INDEX change_obligation_suggested_by_id_fdd4007f ON public.change_obligation USING btree (suggested_by_id);
CREATE INDEX change_term_change_id_e7a74c79 ON public.change_term USING btree (change_id);
CREATE INDEX change_term_confirmed_by_agent_id_085c2f6f ON public.change_term USING btree (confirmed_by_agent_id);
CREATE INDEX change_term_confirmed_by_api_key_id_7e9b6167 ON public.change_term USING btree (confirmed_by_api_key_id);
CREATE INDEX change_term_confirmed_by_id_4c8c3d58 ON public.change_term USING btree (confirmed_by_id);
CREATE INDEX change_term_flag_id_45af71f8 ON public.change_term USING btree (flag_id);
CREATE INDEX change_term_suggested_by_agent_id_29b9a868 ON public.change_term USING btree (suggested_by_agent_id);
CREATE INDEX change_term_suggested_by_api_key_id_891c49e7 ON public.change_term USING btree (suggested_by_api_key_id);
CREATE INDEX change_term_suggested_by_id_27f61c73 ON public.change_term USING btree (suggested_by_id);
CREATE INDEX change_term_term_id_f5492d94 ON public.change_term USING btree (term_id);
CREATE INDEX change_type_applied_by_proposal_id_04b57b05 ON public.change_type USING btree (applied_by_proposal_id);
CREATE INDEX change_type_key_eca98835 ON public.change_type USING btree (key);
CREATE INDEX change_type_key_eca98835_like ON public.change_type USING btree (key varchar_pattern_ops);
CREATE INDEX change_type_label_vocabulary_id_949164d5 ON public.change_type_label USING btree (vocabulary_id);
CREATE INDEX change_type_verified_by_agent_id_702d698c ON public.change_type USING btree (verified_by_agent_id);
CREATE INDEX close_reason_key_1a452f43 ON public.close_reason USING btree (key);
CREATE INDEX close_reason_key_1a452f43_like ON public.close_reason USING btree (key varchar_pattern_ops);
CREATE INDEX close_reason_label_vocabulary_id_73f075c0 ON public.close_reason_label USING btree (vocabulary_id);
CREATE INDEX comment_author_id_36cf9cf3 ON public.comment USING btree (author_id);
CREATE INDEX comment_mention_comment_id_34094d5b ON public.comment_mention USING btree (comment_id);
CREATE INDEX comment_mention_user_id_3fabeafb ON public.comment_mention USING btree (user_id);
CREATE INDEX comment_revision_comment_id_9ec83f48 ON public.comment_revision USING btree (comment_id);
CREATE INDEX comment_revision_edited_by_id_f0ed1048 ON public.comment_revision USING btree (edited_by_id);
CREATE INDEX comment_subject_idx ON public.comment USING btree (subject_type, subject_id, created_at);
CREATE UNIQUE INDEX comment_tenant_id_unique ON public.comment USING btree (id);
CREATE INDEX compliance_assessment_assessed_by_id_f16849f9 ON public.compliance_assessment USING btree (assessed_by_id);
CREATE INDEX compliance_assessment_risk_rating_id_6e2708dc ON public.compliance_assessment USING btree (risk_rating_id);
CREATE INDEX compliance_assessment_scope_id_db7d2891 ON public.compliance_assessment USING btree (scope_id);
CREATE INDEX compliance_assessment_status_id_a055a68a ON public.compliance_assessment USING btree (status_id);
CREATE INDEX compliance_assessment_tenant_obligation_id_11f4c37a ON public.compliance_assessment USING btree (tenant_obligation_id);
CREATE INDEX compliance_status_key_a427fc73 ON public.compliance_status USING btree (key);
CREATE INDEX compliance_status_key_a427fc73_like ON public.compliance_status USING btree (key varchar_pattern_ops);
CREATE INDEX compliance_status_label_vocabulary_id_8daadd3d ON public.compliance_status_label USING btree (vocabulary_id);
CREATE UNIQUE INDEX compliance_status_tenant_id_id_unique ON public.compliance_status USING btree (id);
CREATE INDEX dismissal_reason_key_92486a67 ON public.dismissal_reason USING btree (key);
CREATE INDEX dismissal_reason_key_92486a67_like ON public.dismissal_reason USING btree (key varchar_pattern_ops);
CREATE INDEX dismissal_reason_label_vocabulary_id_04318d3c ON public.dismissal_reason_label USING btree (vocabulary_id);
CREATE INDEX duty_occurrence_completed_by_id_3e9b68e0 ON public.duty_occurrence USING btree (completed_by_id);
CREATE INDEX duty_occurrence_org_unit_id_91e2f402 ON public.duty_occurrence USING btree (org_unit_id);
CREATE INDEX duty_occurrence_owner_id_719301bf ON public.duty_occurrence USING btree (owner_id);
CREATE INDEX duty_occurrence_owner_team_id_68c2c448 ON public.duty_occurrence USING btree (owner_team_id);
CREATE INDEX duty_occurrence_recurring_duty_id_e1bb3a48 ON public.duty_occurrence USING btree (recurring_duty_id);
CREATE INDEX duty_occurrence_tenant_obligation_id_e97165c1 ON public.duty_occurrence USING btree (tenant_obligation_id);
CREATE INDEX duty_type_applied_by_proposal_id_b7c29917 ON public.duty_type USING btree (applied_by_proposal_id);
CREATE INDEX duty_type_key_aa691425 ON public.duty_type USING btree (key);
CREATE INDEX duty_type_key_aa691425_like ON public.duty_type USING btree (key varchar_pattern_ops);
CREATE INDEX duty_type_label_vocabulary_id_6439ba70 ON public.duty_type_label USING btree (vocabulary_id);
CREATE INDEX duty_type_verified_by_agent_id_431a36b4 ON public.duty_type USING btree (verified_by_agent_id);
CREATE INDEX effort_size_key_f746bdaf ON public.effort_size USING btree (key);
CREATE INDEX effort_size_key_f746bdaf_like ON public.effort_size USING btree (key varchar_pattern_ops);
CREATE INDEX effort_size_label_vocabulary_id_508e623b ON public.effort_size_label USING btree (vocabulary_id);
CREATE INDEX email_message_user_id_c0129e0a ON public.email_message USING btree (user_id);
CREATE INDEX entity_scope_exclusion_added_by_id_df3f4a18 ON public.entity_scope_exclusion USING btree (added_by_id);
CREATE INDEX entity_scope_exclusion_org_unit_id_316367fe ON public.entity_scope_exclusion USING btree (org_unit_id);
CREATE INDEX entity_scope_exclusion_request_id_a3ff5d01 ON public.entity_scope_exclusion USING btree (request_id);
CREATE INDEX entity_scope_exclusion_term_id_0cc7c54e ON public.entity_scope_exclusion USING btree (term_id);
CREATE INDEX eval_question_key_e40eeeb2_like ON public.eval_question USING btree (key varchar_pattern_ops);
CREATE INDEX eval_question_lang_00009b44 ON public.eval_question USING btree (lang);
CREATE INDEX eval_question_lang_00009b44_like ON public.eval_question USING btree (lang varchar_pattern_ops);
CREATE INDEX evidence_case_id_8efce6ad ON public.evidence USING btree (case_id);
CREATE INDEX evidence_uploaded_by_id_8bc2af6e ON public.evidence USING btree (uploaded_by_id);
CREATE INDEX export_job_requested_by_id_49e47d29 ON public.export_job USING btree (requested_by_id);
CREATE INDEX export_job_tenant_newest_idx ON public.export_job USING btree (created_at DESC);
CREATE INDEX flag_applied_by_proposal_id_a3ac9e46 ON public.flag USING btree (applied_by_proposal_id);
CREATE INDEX flag_key_7367111c ON public.flag USING btree (key);
CREATE INDEX flag_key_7367111c_like ON public.flag USING btree (key varchar_pattern_ops);
CREATE INDEX flag_label_vocabulary_id_14668dc7 ON public.flag_label USING btree (vocabulary_id);
CREATE INDEX flag_verified_by_agent_id_12f5db62 ON public.flag USING btree (verified_by_agent_id);
CREATE INDEX footprint_change_add_request_id_09da2171 ON public.footprint_change_add USING btree (request_id);
CREATE INDEX footprint_change_add_term_id_f3c4518f ON public.footprint_change_add USING btree (term_id);
CREATE INDEX footprint_change_entity_term_org_unit_id_923037f6 ON public.footprint_change_entity_term USING btree (org_unit_id);
CREATE INDEX footprint_change_entity_term_request_id_e434e014 ON public.footprint_change_entity_term USING btree (request_id);
CREATE INDEX footprint_change_entity_term_term_id_2c917d2a ON public.footprint_change_entity_term USING btree (term_id);
CREATE INDEX footprint_change_remove_request_id_711baecd ON public.footprint_change_remove USING btree (request_id);
CREATE INDEX footprint_change_remove_term_id_d6d86b3e ON public.footprint_change_remove USING btree (term_id);
CREATE INDEX footprint_change_request_decided_by_id_c0eb7c4a ON public.footprint_change_request USING btree (decided_by_id);
CREATE INDEX footprint_change_request_requested_by_id_ac8062bc ON public.footprint_change_request USING btree (requested_by_id);
CREATE UNIQUE INDEX footprint_change_request_tenant_id_unique ON public.footprint_change_request USING btree (id);
CREATE INDEX footprint_change_scope_item_request_id_87435d0d ON public.footprint_change_scope_item USING btree (request_id);
CREATE INDEX footprint_change_scope_item_scope_item_id_1a413198 ON public.footprint_change_scope_item USING btree (scope_item_id);
CREATE INDEX footprint_history_changed_by_id_ba7e9043 ON public.footprint_history USING btree (changed_by_id);
CREATE INDEX footprint_history_org_unit_id_5a804779 ON public.footprint_history USING btree (org_unit_id);
CREATE INDEX footprint_history_request_id_27b0829b ON public.footprint_history USING btree (request_id);
CREATE INDEX footprint_history_scope_item_id_e63c3d37 ON public.footprint_history USING btree (scope_item_id);
CREATE INDEX footprint_history_tenant_time ON public.footprint_history USING btree (changed_at);
CREATE INDEX footprint_history_term_id_dbc5a7bb ON public.footprint_history USING btree (term_id);
CREATE INDEX footprint_term_added_by_id_80905cd9 ON public.footprint_term USING btree (added_by_id);
CREATE INDEX footprint_term_term_id_42575ac0 ON public.footprint_term USING btree (term_id);
CREATE INDEX gap_acceptance_reason_id_d561c331 ON public.gap USING btree (acceptance_reason_id);
CREATE INDEX gap_acceptance_requested_by_id_2856faeb ON public.gap USING btree (acceptance_requested_by_id);
CREATE INDEX gap_accepted_by_id_752db397 ON public.gap USING btree (accepted_by_id);
CREATE INDEX gap_closed_by_id_d09694fc ON public.gap USING btree (closed_by_id);
CREATE INDEX gap_identified_by_id_068ba155 ON public.gap USING btree (identified_by_id);
CREATE INDEX gap_org_unit_id_d8766458 ON public.gap USING btree (org_unit_id);
CREATE INDEX gap_owner_id_f65089d9 ON public.gap USING btree (owner_id);
CREATE INDEX gap_owner_team_id_42124fc2 ON public.gap USING btree (owner_team_id);
CREATE INDEX gap_severity_id_792f7979 ON public.gap USING btree (severity_id);
CREATE INDEX gap_source_id_9525dc1d ON public.gap USING btree (source_id);
CREATE INDEX gap_source_key_20e2f6b5 ON public.gap_source USING btree (key);
CREATE INDEX gap_source_key_20e2f6b5_like ON public.gap_source USING btree (key varchar_pattern_ops);
CREATE INDEX gap_source_label_vocabulary_id_2dbcca75 ON public.gap_source_label USING btree (vocabulary_id);
CREATE UNIQUE INDEX gap_source_tenant_id_id_unique ON public.gap_source USING btree (id);
CREATE INDEX gap_status_id_a93652a5 ON public.gap USING btree (status_id);
CREATE INDEX gap_status_key_f29a1135 ON public.gap_status USING btree (key);
CREATE INDEX gap_status_key_f29a1135_like ON public.gap_status USING btree (key varchar_pattern_ops);
CREATE INDEX gap_status_label_vocabulary_id_c2b90415 ON public.gap_status_label USING btree (vocabulary_id);
CREATE UNIQUE INDEX gap_status_tenant_id_id_unique ON public.gap_status USING btree (id);
CREATE INDEX gap_tenant_obligation_id_93bc6409 ON public.gap USING btree (tenant_obligation_id);
CREATE INDEX gap_unit_id_a72db0a4 ON public.gap USING btree (unit_id);
CREATE INDEX impact_assessment_effort_id_99dc19f8 ON public.impact_assessment USING btree (effort_id);
CREATE INDEX impact_assessment_saved_by_id_5b660fdd ON public.impact_assessment USING btree (saved_by_id);
CREATE INDEX instrument_authority_id_9d5880bf ON public.instrument USING btree (authority_id);
CREATE INDEX instrument_jurisdiction_id_1e012fd4 ON public.instrument USING btree (jurisdiction_id);
CREATE INDEX instrument_level_applied_by_proposal_id_776afa8a ON public.instrument_level USING btree (applied_by_proposal_id);
CREATE INDEX instrument_level_id_3749959a ON public.instrument USING btree (level_id);
CREATE INDEX instrument_level_key_c5792410 ON public.instrument_level USING btree (key);
CREATE INDEX instrument_level_key_c5792410_like ON public.instrument_level USING btree (key varchar_pattern_ops);
CREATE INDEX instrument_level_label_vocabulary_id_9a7b3345 ON public.instrument_level_label USING btree (vocabulary_id);
CREATE INDEX instrument_level_verified_by_agent_id_e544a6dc ON public.instrument_level USING btree (verified_by_agent_id);
CREATE INDEX instrument_official_ref_trgm ON public.instrument USING gin (official_ref public.gin_trgm_ops);
CREATE INDEX instrument_regime_id_b358fffa ON public.instrument USING btree (regime_id);
CREATE INDEX instrument_relation_from_instrument_id_3de6ea36 ON public.instrument_relation USING btree (from_instrument_id);
CREATE INDEX instrument_relation_relation_type_id_9a9edffb ON public.instrument_relation USING btree (relation_type_id);
CREATE INDEX instrument_relation_to_instrument_id_b45fca4a ON public.instrument_relation USING btree (to_instrument_id);
CREATE INDEX instrument_stable_key_5da0db97_like ON public.instrument USING btree (stable_key varchar_pattern_ops);
CREATE INDEX instrument_summary_instrument_id_a034530f ON public.instrument_summary USING btree (instrument_id);
CREATE INDEX instrument_summary_language_id_bc7406ec ON public.instrument_summary USING btree (language_id);
CREATE INDEX instrument_summary_language_id_bc7406ec_like ON public.instrument_summary USING btree (language_id varchar_pattern_ops);
CREATE UNIQUE INDEX instrument_summary_one_original ON public.instrument_summary USING btree (instrument_id) WHERE is_original;
CREATE INDEX instrument_title_instrument_id_25c565af ON public.instrument_title USING btree (instrument_id);
CREATE INDEX instrument_title_language_id_73b4410b ON public.instrument_title USING btree (language_id);
CREATE INDEX instrument_title_language_id_73b4410b_like ON public.instrument_title USING btree (language_id varchar_pattern_ops);
CREATE UNIQUE INDEX instrument_title_one_original ON public.instrument_title USING btree (instrument_id) WHERE is_original;
CREATE INDEX instrument_title_trgm ON public.instrument_title USING gin (text public.gin_trgm_ops);
CREATE INDEX instrument_verified_by_agent_id_6da877c8 ON public.instrument USING btree (verified_by_agent_id);
CREATE INDEX instrument_verified_by_id_fe7d89c4 ON public.instrument USING btree (verified_by_id);
CREATE INDEX internal_item_kind_id_4c877c3d ON public.internal_item USING btree (kind_id);
CREATE INDEX internal_item_org_unit_id_0d47fb5a ON public.internal_item USING btree (org_unit_id);
CREATE INDEX internal_item_owner_team_id_073bcc10 ON public.internal_item USING btree (owner_team_id);
CREATE INDEX internal_item_owner_user_id_18413b27 ON public.internal_item USING btree (owner_user_id);
CREATE UNIQUE INDEX internal_item_tenant_id_id_unique ON public.internal_item USING btree (id);
CREATE INDEX internal_link_created_by_id_475381f7 ON public.internal_link USING btree (created_by_id);
CREATE INDEX internal_link_internal_item_id_8386ca62 ON public.internal_link USING btree (internal_item_id);
CREATE UNIQUE INDEX internal_link_live_unique ON public.internal_link USING btree (tenant_obligation_id, internal_item_id) WHERE (removed_at IS NULL);
CREATE INDEX internal_link_removed_by_id_97900ea4 ON public.internal_link USING btree (removed_by_id);
CREATE INDEX internal_link_tenant_obligation_id_c15b321d ON public.internal_link USING btree (tenant_obligation_id);
CREATE INDEX interpretation_author_id_e943034f ON public.interpretation USING btree (author_id);
CREATE INDEX interpretation_tenant_obligation_id_fa73c2ef ON public.interpretation USING btree (tenant_obligation_id);
CREATE INDEX jurisdiction_applied_by_proposal_id_b565280b ON public.jurisdiction USING btree (applied_by_proposal_id);
CREATE INDEX jurisdiction_default_language_id_53b3e251 ON public.jurisdiction USING btree (default_language_id);
CREATE INDEX jurisdiction_key_198edb66 ON public.jurisdiction USING btree (key);
CREATE INDEX jurisdiction_key_198edb66_like ON public.jurisdiction USING btree (key varchar_pattern_ops);
CREATE INDEX jurisdiction_label_vocabulary_id_42190c2e ON public.jurisdiction_label USING btree (vocabulary_id);
CREATE INDEX jurisdiction_parent_id_d988dbcb ON public.jurisdiction USING btree (parent_id);
CREATE INDEX jurisdiction_verified_by_agent_id_541adcb8 ON public.jurisdiction USING btree (verified_by_agent_id);
CREATE INDEX language_key_592290f0_like ON public.language USING btree (key varchar_pattern_ops);
CREATE INDEX library_tag_applied_by_proposal_id_90c4a216 ON public.library_tag USING btree (applied_by_proposal_id);
CREATE INDEX library_tag_key_46fd2ee9 ON public.library_tag USING btree (key);
CREATE INDEX library_tag_key_46fd2ee9_like ON public.library_tag USING btree (key varchar_pattern_ops);
CREATE INDEX library_tag_label_vocabulary_id_77fbc852 ON public.library_tag_label USING btree (vocabulary_id);
CREATE INDEX library_tag_verified_by_agent_id_1b4a7c45 ON public.library_tag USING btree (verified_by_agent_id);
CREATE INDEX licence_authority_id_da9a1000 ON public.licence USING btree (authority_id);
CREATE INDEX licence_licence_type_id_182a291f ON public.licence USING btree (licence_type_id);
CREATE INDEX licence_org_unit_id_f635b8b0 ON public.licence USING btree (org_unit_id);
CREATE INDEX licence_owner_team_id_89732a36 ON public.licence USING btree (owner_team_id);
CREATE INDEX licence_owner_user_id_d7384db4 ON public.licence USING btree (owner_user_id);
CREATE INDEX licence_service_term_licence_id_cffb3e5b ON public.licence_service_term USING btree (licence_id);
CREATE INDEX licence_service_term_term_id_3ff138d8 ON public.licence_service_term USING btree (term_id);
CREATE UNIQUE INDEX licence_tenant_id_id_unique ON public.licence USING btree (id);
CREATE INDEX link_kind_key_c171abed ON public.link_kind USING btree (key);
CREATE INDEX link_kind_key_c171abed_like ON public.link_kind USING btree (key varchar_pattern_ops);
CREATE INDEX link_kind_label_vocabulary_id_1f21bb1f ON public.link_kind_label USING btree (vocabulary_id);
CREATE UNIQUE INDEX link_kind_tenant_id_id_unique ON public.link_kind USING btree (id);
CREATE INDEX login_event_api_key_id_91ebdf65 ON public.login_event USING btree (api_key_id);
CREATE INDEX login_event_tenant_time ON public.login_event USING btree (occurred_at);
CREATE INDEX login_event_user_id_c3410761 ON public.login_event USING btree (user_id);
CREATE INDEX membership_delegate_id_1110721d ON public.membership USING btree (delegate_id);
CREATE INDEX membership_invited_by_id_4be19daa ON public.membership USING btree (invited_by_id);
CREATE INDEX membership_role_membership_id_43aa3268 ON public.membership_role USING btree (membership_id);
CREATE INDEX membership_role_role_id_66293d6b ON public.membership_role USING btree (role_id);
CREATE INDEX membership_user_id_3409a104 ON public.membership USING btree (user_id);
CREATE INDEX notification_inbox_idx ON public.notification USING btree (user_id, created_at DESC) WHERE (read_at IS NULL);
CREATE INDEX notification_on_behalf_of_id_52e9610a ON public.notification USING btree (on_behalf_of_id);
CREATE INDEX notification_user_id_1002fc38 ON public.notification USING btree (user_id);
CREATE INDEX obligation_duty_type_id_15054675 ON public.obligation USING btree (duty_type_id);
CREATE INDEX obligation_instrument_id_4de013bc ON public.obligation USING btree (instrument_id);
CREATE INDEX obligation_provision_obligation_id_323433e5 ON public.obligation_provision USING btree (obligation_id);
CREATE INDEX obligation_provision_provision_id_214a4c62 ON public.obligation_provision USING btree (provision_id);
CREATE INDEX obligation_relation_from_obligation_id_b36ec2c2 ON public.obligation_relation USING btree (from_obligation_id);
CREATE INDEX obligation_relation_relation_type_id_b27b41b8 ON public.obligation_relation USING btree (relation_type_id);
CREATE INDEX obligation_relation_to_obligation_id_985990d0 ON public.obligation_relation USING btree (to_obligation_id);
CREATE INDEX obligation_stable_key_d98ce411_like ON public.obligation USING btree (stable_key varchar_pattern_ops);
CREATE INDEX obligation_summary_language_id_90995887 ON public.obligation_summary USING btree (language_id);
CREATE INDEX obligation_summary_language_id_90995887_like ON public.obligation_summary USING btree (language_id varchar_pattern_ops);
CREATE UNIQUE INDEX obligation_summary_one_original ON public.obligation_summary USING btree (version_id) WHERE is_original;
CREATE INDEX obligation_summary_version_id_ba410b1b ON public.obligation_summary USING btree (version_id);
CREATE INDEX obligation_tag_obligation_id_6097609c ON public.obligation_tag USING btree (obligation_id);
CREATE INDEX obligation_tag_tag_id_1552a966 ON public.obligation_tag USING btree (tag_id);
CREATE INDEX obligation_term_obligation_id_21652fa1 ON public.obligation_term USING btree (obligation_id);
CREATE INDEX obligation_term_term_id_46a83fdb ON public.obligation_term USING btree (term_id);
CREATE INDEX obligation_title_language_id_776e45d4 ON public.obligation_title USING btree (language_id);
CREATE INDEX obligation_title_language_id_776e45d4_like ON public.obligation_title USING btree (language_id varchar_pattern_ops);
CREATE INDEX obligation_title_obligation_id_b2f929b6 ON public.obligation_title USING btree (obligation_id);
CREATE UNIQUE INDEX obligation_title_one_original ON public.obligation_title USING btree (obligation_id) WHERE is_original;
CREATE INDEX obligation_title_trgm ON public.obligation_title USING gin (text public.gin_trgm_ops);
CREATE INDEX obligation_verified_by_agent_id_b39a443b ON public.obligation USING btree (verified_by_agent_id);
CREATE INDEX obligation_verified_by_id_693cd7e8 ON public.obligation USING btree (verified_by_id);
CREATE INDEX obligation_verified_idx ON public.obligation USING btree (last_verified_at);
CREATE INDEX obligation_version_applied_by_proposal_id_9547a7ef ON public.obligation_version USING btree (applied_by_proposal_id);
CREATE INDEX obligation_version_approved_by_id_0673ff17 ON public.obligation_version USING btree (approved_by_id);
CREATE INDEX obligation_version_asof_idx ON public.obligation_version USING btree (obligation_id, effective_from);
CREATE INDEX obligation_version_obligation_id_d30678cb ON public.obligation_version USING btree (obligation_id);
CREATE INDEX obligation_version_verified_by_agent_id_68f996c7 ON public.obligation_version USING btree (verified_by_agent_id);
CREATE INDEX org_unit_entity_term_id_4dfef680 ON public.org_unit USING btree (entity_term_id);
CREATE INDEX org_unit_head_user_id_62df4503 ON public.org_unit USING btree (head_user_id);
CREATE INDEX org_unit_parent_id_6ae0d3ba ON public.org_unit USING btree (parent_id);
CREATE UNIQUE INDEX org_unit_tenant_id_id_unique ON public.org_unit USING btree (id);
CREATE INDEX outbox_cursor_name_4fc1e967_like ON public.outbox_cursor USING btree (name varchar_pattern_ops);
CREATE INDEX outbox_event_audit_event_id_fa169877 ON public.outbox_event USING btree (audit_event_id);
CREATE INDEX outbox_event_pending ON public.outbox_event USING btree (published_at, created);
CREATE INDEX outbox_event_zone_pending ON public.outbox_event USING btree (created, id) WHERE (published_at IS NULL);
CREATE INDEX participant_added_by_id_23e3dd60 ON public.participant USING btree (added_by_id);
CREATE INDEX participant_case_id_049aebc0 ON public.participant USING btree (case_id);
CREATE INDEX participant_live_case_idx ON public.participant USING btree (case_id) WHERE (removed_at IS NULL);
CREATE INDEX participant_live_entry_idx ON public.participant USING btree (tenant_obligation_id) WHERE (removed_at IS NULL);
CREATE INDEX participant_live_team_idx ON public.participant USING btree (team_id) WHERE (removed_at IS NULL);
CREATE UNIQUE INDEX participant_live_unique ON public.participant USING btree (tenant_obligation_id, case_id, user_id, team_id) NULLS NOT DISTINCT WHERE (removed_at IS NULL);
CREATE INDEX participant_live_user_idx ON public.participant USING btree (user_id) WHERE (removed_at IS NULL);
CREATE INDEX participant_removed_by_id_f25f0ac1 ON public.participant USING btree (removed_by_id);
CREATE INDEX participant_team_id_11757b04 ON public.participant USING btree (team_id);
CREATE INDEX participant_tenant_obligation_id_519fb7c3 ON public.participant USING btree (tenant_obligation_id);
CREATE INDEX participant_user_id_8d68cba9 ON public.participant USING btree (user_id);
CREATE INDEX platform_role_assignment_role_id_59c8d410 ON public.platform_role_assignment USING btree (role_id);
CREATE INDEX platform_role_assignment_user_id_e2307df7 ON public.platform_role_assignment USING btree (user_id);
CREATE INDEX platform_role_key_af2141cd ON public.platform_role USING btree (key);
CREATE INDEX platform_role_key_af2141cd_like ON public.platform_role USING btree (key varchar_pattern_ops);
CREATE INDEX platform_role_label_vocabulary_id_61908eab ON public.platform_role_label USING btree (vocabulary_id);
CREATE INDEX problem_report_closed_by_id_58da2a3e ON public.problem_report USING btree (closed_by_id);
CREATE INDEX problem_report_language_id_0f664a43 ON public.problem_report USING btree (language_id);
CREATE INDEX problem_report_language_id_0f664a43_like ON public.problem_report USING btree (language_id varchar_pattern_ops);
CREATE INDEX problem_report_reporter_id_d5afc666 ON public.problem_report USING btree (reporter_id);
CREATE INDEX proposal_batch_row_decided_by_id_749f8fe5 ON public.proposal_batch_row USING btree (decided_by_id);
CREATE INDEX proposal_batch_row_proposal_id_9a9d48da ON public.proposal_batch_row USING btree (proposal_id);
CREATE INDEX proposal_batch_row_rejection_reason_id_ab0b0f5c ON public.proposal_batch_row USING btree (rejection_reason_id);
CREATE INDEX proposal_corrected_by_id_43a141fe ON public.proposal USING btree (corrected_by_id);
CREATE UNIQUE INDEX proposal_idempotency_per_key ON public.proposal USING btree (proposed_by_api_key_id, idempotency_key) WHERE ((idempotency_key IS NOT NULL) AND (proposed_by_api_key_id IS NOT NULL));
CREATE UNIQUE INDEX proposal_idempotency_per_user ON public.proposal USING btree (proposed_by_user_id, idempotency_key) WHERE ((idempotency_key IS NOT NULL) AND (proposed_by_user_id IS NOT NULL));
CREATE INDEX proposal_proposed_by_agent_id_62daab29 ON public.proposal USING btree (proposed_by_agent_id);
CREATE INDEX proposal_proposed_by_api_key_id_20ffe0b4 ON public.proposal USING btree (proposed_by_api_key_id);
CREATE INDEX proposal_proposed_by_user_id_816009f8 ON public.proposal USING btree (proposed_by_user_id);
CREATE INDEX proposal_queue_idx ON public.proposal USING btree (status, created_at);
CREATE INDEX proposal_reviewed_by_agent_id_4f8dd6a9 ON public.proposal USING btree (reviewed_by_agent_id);
CREATE INDEX proposal_reviewed_by_api_key_id_78e791a7 ON public.proposal USING btree (reviewed_by_api_key_id);
CREATE INDEX proposal_reviewed_by_id_65814c56 ON public.proposal USING btree (reviewed_by_id);
CREATE INDEX provision_instrument_id_24b126ac ON public.provision USING btree (instrument_id);
CREATE INDEX provision_instrument_idx ON public.provision USING btree (instrument_id, sort_order);
CREATE INDEX provision_kind_applied_by_proposal_id_33f61302 ON public.provision_kind USING btree (applied_by_proposal_id);
CREATE INDEX provision_kind_id_93249930 ON public.provision USING btree (kind_id);
CREATE INDEX provision_kind_jurisdiction_id_9bf19856 ON public.provision_kind USING btree (jurisdiction_id);
CREATE INDEX provision_kind_key_e378f2cc ON public.provision_kind USING btree (key);
CREATE INDEX provision_kind_key_e378f2cc_like ON public.provision_kind USING btree (key varchar_pattern_ops);
CREATE INDEX provision_kind_label_vocabulary_id_183948dd ON public.provision_kind_label USING btree (vocabulary_id);
CREATE INDEX provision_kind_verified_by_agent_id_fb2208b4 ON public.provision_kind USING btree (verified_by_agent_id);
CREATE INDEX provision_parent_id_f495156e ON public.provision USING btree (parent_id);
CREATE INDEX provision_stable_key_d9ba1e5c_like ON public.provision USING btree (stable_key varchar_pattern_ops);
CREATE INDEX provision_text_language_id_4cbb0da4 ON public.provision_text USING btree (language_id);
CREATE INDEX provision_text_language_id_4cbb0da4_like ON public.provision_text USING btree (language_id varchar_pattern_ops);
CREATE UNIQUE INDEX provision_text_one_original ON public.provision_text USING btree (version_id) WHERE is_original;
CREATE INDEX provision_text_version_id_dcbd7d99 ON public.provision_text USING btree (version_id);
CREATE INDEX provision_version_applied_by_proposal_id_a4aa85b3 ON public.provision_version USING btree (applied_by_proposal_id);
CREATE INDEX provision_version_asof_idx ON public.provision_version USING btree (provision_id, effective_from);
CREATE INDEX provision_version_provision_id_49e7763f ON public.provision_version USING btree (provision_id);
CREATE INDEX recurring_duty_applied_by_proposal_id_3b184f7f ON public.recurring_duty USING btree (applied_by_proposal_id);
CREATE INDEX recurring_duty_approved_by_id_a20fffc5 ON public.recurring_duty USING btree (approved_by_id);
CREATE INDEX recurring_duty_created_by_agent_id_4d020309 ON public.recurring_duty USING btree (created_by_agent_id);
CREATE INDEX recurring_duty_obligation_id_feaa14ce ON public.recurring_duty USING btree (obligation_id);
CREATE INDEX recurring_duty_recipient_authority_id_443280fe ON public.recurring_duty USING btree (recipient_authority_id);
CREATE INDEX recurring_duty_verified_by_agent_id_94f1be55 ON public.recurring_duty USING btree (verified_by_agent_id);
CREATE INDEX register_entry_authority_id_291b8ee7 ON public.register_entry USING btree (authority_id);
CREATE INDEX register_entry_org_unit_id_41756793 ON public.register_entry USING btree (org_unit_id);
CREATE INDEX register_lookup_requested_by_id_75e363bd ON public.register_lookup USING btree (requested_by_id);
CREATE INDEX regulatory_change_agent_run_id_d5bc6fd5 ON public.regulatory_change USING btree (agent_run_id);
CREATE INDEX regulatory_change_authority_id_b43ca910 ON public.regulatory_change USING btree (authority_id);
CREATE INDEX regulatory_change_change_type_confirmed_by_agent_id_c49b1c6c ON public.regulatory_change USING btree (change_type_confirmed_by_agent_id);
CREATE INDEX regulatory_change_change_type_confirmed_by_api_key_id_bba3e1fe ON public.regulatory_change USING btree (change_type_confirmed_by_api_key_id);
CREATE INDEX regulatory_change_change_type_confirmed_by_id_e492022d ON public.regulatory_change USING btree (change_type_confirmed_by_id);
CREATE INDEX regulatory_change_change_type_id_dae12388 ON public.regulatory_change USING btree (change_type_id);
CREATE INDEX regulatory_change_change_type_suggested_by_agent_id_d8cbc0c1 ON public.regulatory_change USING btree (change_type_suggested_by_agent_id);
CREATE INDEX regulatory_change_change_type_suggested_by_api_key_id_c41ec0c1 ON public.regulatory_change USING btree (change_type_suggested_by_api_key_id);
CREATE INDEX regulatory_change_change_type_suggested_by_id_b4ad03c2 ON public.regulatory_change USING btree (change_type_suggested_by_id);
CREATE INDEX regulatory_change_key_date_idx ON public.regulatory_change USING btree (key_date) WHERE ((status)::text = 'active'::text);
CREATE INDEX regulatory_change_stable_key_d7656c2e_like ON public.regulatory_change USING btree (stable_key varchar_pattern_ops);
CREATE INDEX regulatory_change_suggested_urgency_id_b204d8ce ON public.regulatory_change USING btree (suggested_urgency_id);
CREATE INDEX regulatory_change_superseded_by_id_c383defa ON public.regulatory_change USING btree (superseded_by_id);
CREATE INDEX rejection_reason_applied_by_proposal_id_655de8d4 ON public.rejection_reason USING btree (applied_by_proposal_id);
CREATE INDEX rejection_reason_key_e2c0764b ON public.rejection_reason USING btree (key);
CREATE INDEX rejection_reason_key_e2c0764b_like ON public.rejection_reason USING btree (key varchar_pattern_ops);
CREATE INDEX rejection_reason_label_vocabulary_id_7f03f5ea ON public.rejection_reason_label USING btree (vocabulary_id);
CREATE INDEX rejection_reason_verified_by_agent_id_32d6f519 ON public.rejection_reason USING btree (verified_by_agent_id);
CREATE INDEX relation_type_applied_by_proposal_id_8824d1bd ON public.relation_type USING btree (applied_by_proposal_id);
CREATE INDEX relation_type_key_917e88a8 ON public.relation_type USING btree (key);
CREATE INDEX relation_type_key_917e88a8_like ON public.relation_type USING btree (key varchar_pattern_ops);
CREATE INDEX relation_type_label_vocabulary_id_b6dd62fc ON public.relation_type_label USING btree (vocabulary_id);
CREATE INDEX relation_type_verified_by_agent_id_2643f9be ON public.relation_type USING btree (verified_by_agent_id);
CREATE UNIQUE INDEX research_request_one_per_scope_item ON public.research_request USING btree (scope_item_id) WHERE (scope_item_id IS NOT NULL);
CREATE INDEX research_request_requested_by_id_8a9069c2 ON public.research_request USING btree (requested_by_id);
CREATE INDEX research_request_scope_item_id_44594bdc ON public.research_request USING btree (scope_item_id);
CREATE INDEX research_request_source_id_71d43e19 ON public.research_request USING btree (source_id);
CREATE INDEX research_request_tenant_agent_id_17ddd216 ON public.research_request USING btree (tenant_agent_id);
CREATE INDEX research_request_tenant_idx ON public.research_request USING btree (created_at DESC);
CREATE INDEX risk_acceptance_reason_key_5e6dda6a ON public.risk_acceptance_reason USING btree (key);
CREATE INDEX risk_acceptance_reason_key_5e6dda6a_like ON public.risk_acceptance_reason USING btree (key varchar_pattern_ops);
CREATE INDEX risk_acceptance_reason_label_vocabulary_id_4e112ac3 ON public.risk_acceptance_reason_label USING btree (vocabulary_id);
CREATE UNIQUE INDEX risk_acceptance_reason_tenant_id_id_unique ON public.risk_acceptance_reason USING btree (id);
CREATE INDEX risk_rating_key_59556b97 ON public.risk_rating USING btree (key);
CREATE INDEX risk_rating_key_59556b97_like ON public.risk_rating USING btree (key varchar_pattern_ops);
CREATE INDEX risk_rating_label_vocabulary_id_298328c3 ON public.risk_rating_label USING btree (vocabulary_id);
CREATE UNIQUE INDEX risk_rating_tenant_id_id_unique ON public.risk_rating USING btree (id);
CREATE INDEX scope_item_jurisdiction_id_5cec0a37 ON public.scope_item USING btree (jurisdiction_id);
CREATE INDEX scope_item_key_6d4f5a1a ON public.scope_item USING btree (key);
CREATE INDEX scope_item_key_6d4f5a1a_like ON public.scope_item USING btree (key varchar_pattern_ops);
CREATE INDEX scope_item_regime_term_id_15507577 ON public.scope_item USING btree (regime_term_id);
CREATE UNIQUE INDEX scope_item_tenant_id_unique ON public.scope_item USING btree (id);
CREATE INDEX search_chunk_embedding_idx ON public.search_chunk USING hnsw (embedding public.vector_cosine_ops) WITH (m='16', ef_construction='64');
CREATE INDEX search_chunk_lang_bb93edac ON public.search_chunk USING btree (lang);
CREATE INDEX search_chunk_lang_bb93edac_like ON public.search_chunk USING btree (lang varchar_pattern_ops);
CREATE INDEX search_chunk_tsv_idx ON public.search_chunk USING gin (tsv);
CREATE INDEX search_chunk_validity_idx ON public.search_chunk USING btree (valid_from, valid_to);
CREATE INDEX security_policy_updated_by_id_8e50e467 ON public.security_policy USING btree (updated_by_id);
CREATE INDEX soa_unit_applicability_decided_by_id_d88e57ab ON public.soa_unit USING btree (applicability_decided_by_id);
CREATE INDEX soa_unit_compliance_status_id_2d9b7ab8 ON public.soa_unit USING btree (compliance_status_id);
CREATE UNIQUE INDEX soa_unit_live_reference_unique ON public.soa_unit USING btree (scope_id, reference) WHERE (removed_at IS NULL);
CREATE INDEX soa_unit_removed_by_id_6c926c80 ON public.soa_unit USING btree (removed_by_id);
CREATE INDEX soa_unit_scope_id_7445747d ON public.soa_unit USING btree (scope_id);
CREATE UNIQUE INDEX soa_unit_tenant_id_id_unique ON public.soa_unit USING btree (id);
CREATE INDEX source_authority_id_b5f9aba9 ON public.source USING btree (authority_id);
CREATE INDEX source_check_agent_run_id_104fa0a7 ON public.source_check USING btree (agent_run_id);
CREATE INDEX source_check_latest_idx ON public.source_check USING btree (source_id, checked_at DESC);
CREATE INDEX source_check_source_id_d95eb4a7 ON public.source_check USING btree (source_id);
CREATE INDEX source_kind_applied_by_proposal_id_c68ab02a ON public.source_kind USING btree (applied_by_proposal_id);
CREATE INDEX source_kind_id_12698d87 ON public.source USING btree (kind_id);
CREATE INDEX source_kind_key_a02c799f ON public.source_kind USING btree (key);
CREATE INDEX source_kind_key_a02c799f_like ON public.source_kind USING btree (key varchar_pattern_ops);
CREATE INDEX source_kind_label_vocabulary_id_87c54908 ON public.source_kind_label USING btree (vocabulary_id);
CREATE INDEX source_kind_verified_by_agent_id_7624bb8f ON public.source_kind USING btree (verified_by_agent_id);
CREATE INDEX source_name_3e06ccc1_like ON public.source USING btree (name varchar_pattern_ops);
CREATE INDEX tagging_tag_id_d0445a7b ON public.tagging USING btree (tag_id);
CREATE INDEX taxonomy_term_applied_by_proposal_id_ea0765a9 ON public.taxonomy_term USING btree (applied_by_proposal_id);
CREATE INDEX taxonomy_term_dimension_id_478bea1a ON public.taxonomy_term USING btree (dimension_id);
CREATE INDEX taxonomy_term_key_ed6c86d4 ON public.taxonomy_term USING btree (key);
CREATE INDEX taxonomy_term_key_ed6c86d4_like ON public.taxonomy_term USING btree (key varchar_pattern_ops);
CREATE INDEX taxonomy_term_label_term_id_17c5cee7 ON public.taxonomy_term_label USING btree (term_id);
CREATE INDEX taxonomy_term_parent_id_c07ae767 ON public.taxonomy_term USING btree (parent_id);
CREATE INDEX taxonomy_term_verified_by_agent_id_4835349c ON public.taxonomy_term USING btree (verified_by_agent_id);
CREATE INDEX team_key_591f0343 ON public.team USING btree (key);
CREATE INDEX team_key_591f0343_like ON public.team USING btree (key varchar_pattern_ops);
CREATE INDEX team_label_vocabulary_id_edd7f386 ON public.team_label USING btree (vocabulary_id);
CREATE INDEX team_member_team_id_26812b86 ON public.team_member USING btree (team_id);
CREATE INDEX team_member_user_id_9e3ae43b ON public.team_member USING btree (user_id);
CREATE INDEX team_org_unit_id_cece3bb9 ON public.team USING btree (org_unit_id);
CREATE UNIQUE INDEX team_tenant_id_unique ON public.team USING btree (id);
CREATE INDEX tenant_agent_agent_id_44935829 ON public.tenant_agent USING btree (agent_id);
CREATE INDEX tenant_agent_budget_updated_by_id_2b6108b3 ON public.tenant_agent_budget USING btree (updated_by_id);
CREATE INDEX tenant_agent_due_idx ON public.tenant_agent USING btree (next_run_at) WHERE (enabled AND (paused_at IS NULL));
CREATE INDEX tenant_agent_paused_by_id_74e25639 ON public.tenant_agent USING btree (paused_by_id);
CREATE UNIQUE INDEX tenant_agent_tenant_id_id_unique ON public.tenant_agent USING btree (id);
CREATE INDEX tenant_agent_updated_by_id_ef346c74 ON public.tenant_agent USING btree (updated_by_id);
CREATE INDEX tenant_content_language_language_id_f0844329 ON public.content_language USING btree (language_id);
CREATE INDEX tenant_default_language_id_f95c42fc ON public.organisation USING btree (default_language_id);
CREATE INDEX tenant_obligation_applicability_decided_by_id_851f81c2 ON public.tenant_obligation USING btree (applicability_decided_by_id);
CREATE INDEX tenant_obligation_compliance_contact_id_9a5c4de7 ON public.tenant_obligation USING btree (compliance_contact_id);
CREATE INDEX tenant_obligation_compliance_status_id_a03d70bf ON public.tenant_obligation USING btree (compliance_status_id);
CREATE INDEX tenant_obligation_first_line_owner_id_dc08e92d ON public.tenant_obligation USING btree (first_line_owner_id);
CREATE INDEX tenant_obligation_obligation_id_238a01f1 ON public.tenant_obligation USING btree (obligation_id);
CREATE INDEX tenant_obligation_owner_team_id_024d4b5c ON public.tenant_obligation USING btree (owner_team_id);
CREATE INDEX tenant_obligation_risk_rating_id_e5872e5f ON public.tenant_obligation USING btree (risk_rating_id);
CREATE INDEX tenant_obligation_scope_applicability_decided_by_id_e603c2c1 ON public.tenant_obligation_scope USING btree (applicability_decided_by_id);
CREATE INDEX tenant_obligation_scope_compliance_status_id_bb59e6af ON public.tenant_obligation_scope USING btree (compliance_status_id);
CREATE INDEX tenant_obligation_scope_org_unit_id_92f1b5fd ON public.tenant_obligation_scope USING btree (org_unit_id);
CREATE INDEX tenant_obligation_scope_owner_id_9413597d ON public.tenant_obligation_scope USING btree (owner_id);
CREATE INDEX tenant_obligation_scope_owner_team_id_2261c202 ON public.tenant_obligation_scope USING btree (owner_team_id);
CREATE INDEX tenant_obligation_scope_product_id_913c3510 ON public.tenant_obligation_scope USING btree (product_id);
CREATE INDEX tenant_obligation_scope_risk_rating_id_4a0cd956 ON public.tenant_obligation_scope USING btree (risk_rating_id);
CREATE UNIQUE INDEX tenant_obligation_scope_tenant_id_id_unique ON public.tenant_obligation_scope USING btree (id);
CREATE INDEX tenant_obligation_scope_tenant_obligation_id_685b6776 ON public.tenant_obligation_scope USING btree (tenant_obligation_id);
CREATE UNIQUE INDEX tenant_obligation_tenant_id_id_unique ON public.tenant_obligation USING btree (id);
CREATE INDEX tenant_product_org_unit_id_159c6e80 ON public.tenant_product USING btree (org_unit_id);
CREATE INDEX tenant_product_owner_user_id_cc810b39 ON public.tenant_product USING btree (owner_user_id);
CREATE UNIQUE INDEX tenant_product_tenant_id_id_unique ON public.tenant_product USING btree (id);
CREATE INDEX tenant_product_term_product_id_5d378aeb ON public.tenant_product_term USING btree (product_id);
CREATE INDEX tenant_product_term_term_id_9aed82ee ON public.tenant_product_term USING btree (term_id);
CREATE INDEX tenant_reach_changed_by_id_af616704 ON public.tenant_reach USING btree (changed_by_id);
CREATE INDEX tenant_reach_request_decided_by_id_81bf4f55 ON public.tenant_reach_request USING btree (decided_by_id);
CREATE INDEX tenant_reach_request_id_9c34353d ON public.tenant_reach USING btree (request_id);
CREATE INDEX tenant_reach_request_requested_by_id_31bcde93 ON public.tenant_reach_request USING btree (requested_by_id);
CREATE UNIQUE INDEX tenant_reach_request_tenant_id_id_unique ON public.tenant_reach_request USING btree (id);
CREATE INDEX tenant_role_key_4ba6bd80 ON public.tenant_role USING btree (key);
CREATE INDEX tenant_role_key_4ba6bd80_like ON public.tenant_role USING btree (key varchar_pattern_ops);
CREATE INDEX tenant_role_label_vocabulary_id_5e4f6849 ON public.tenant_role_label USING btree (vocabulary_id);
CREATE INDEX tenant_tag_key_7d52fe12 ON public.tenant_tag USING btree (key);
CREATE INDEX tenant_tag_key_7d52fe12_like ON public.tenant_tag USING btree (key varchar_pattern_ops);
CREATE INDEX tenant_tag_label_vocabulary_id_0298648b ON public.tenant_tag_label USING btree (vocabulary_id);
CREATE INDEX term_dimension_applied_by_proposal_id_ae183b95 ON public.term_dimension USING btree (applied_by_proposal_id);
CREATE INDEX term_dimension_key_0bb2460a ON public.term_dimension USING btree (key);
CREATE INDEX term_dimension_key_0bb2460a_like ON public.term_dimension USING btree (key varchar_pattern_ops);
CREATE INDEX term_dimension_label_vocabulary_id_d3dd1e80 ON public.term_dimension_label USING btree (vocabulary_id);
CREATE INDEX term_dimension_verified_by_agent_id_c4c3cb9e ON public.term_dimension USING btree (verified_by_agent_id);
CREATE INDEX urgency_applied_by_proposal_id_34f884a5 ON public.urgency USING btree (applied_by_proposal_id);
CREATE INDEX urgency_key_0d8c5b69 ON public.urgency USING btree (key);
CREATE INDEX urgency_key_0d8c5b69_like ON public.urgency USING btree (key varchar_pattern_ops);
CREATE INDEX urgency_label_vocabulary_id_17762b38 ON public.urgency_label USING btree (vocabulary_id);
CREATE INDEX urgency_verified_by_agent_id_2ed436ff ON public.urgency USING btree (verified_by_agent_id);
CREATE INDEX verification_subject_idx ON public.verification USING btree (subject_type, subject_id, verified_at DESC);
CREATE INDEX verification_verified_by_id_9f93e1ce ON public.verification USING btree (verified_by_id);
CREATE INDEX vocabulary_suggestion_key_aa8d67f8 ON public.vocabulary_suggestion USING btree (key);
CREATE INDEX vocabulary_suggestion_key_aa8d67f8_like ON public.vocabulary_suggestion USING btree (key varchar_pattern_ops);
CREATE INDEX vocabulary_suggestion_suggested_by_id_b0fee2d6 ON public.vocabulary_suggestion USING btree (suggested_by_id);
CREATE INDEX watched_market_added_by_id_de1b85b0 ON public.watched_market USING btree (added_by_id);
CREATE INDEX watched_market_jurisdiction_id_490820fb ON public.watched_market USING btree (jurisdiction_id);
CREATE TRIGGER agent_access_call_append_only BEFORE DELETE OR UPDATE ON public.agent_access_call FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER agent_key_immutable BEFORE UPDATE ON public.agent FOR EACH ROW EXECUTE FUNCTION public.cw_agent_key_guard();
CREATE TRIGGER agent_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.agent FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER agent_run_version_written_once BEFORE UPDATE ON public.agent_run FOR EACH ROW EXECUTE FUNCTION public.cw_agent_run_version_guard();
CREATE TRIGGER agent_version_append_only BEFORE DELETE OR UPDATE ON public.agent_version FOR EACH ROW EXECUTE FUNCTION public.cw_agent_version_guard();
CREATE TRIGGER agent_version_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.agent_version FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER audit_event_append_only BEFORE DELETE OR UPDATE ON public.audit_event FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER authority_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.authority FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER briefing_item_append_only BEFORE DELETE OR UPDATE ON public.briefing_item FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER case_transition_append_only BEFORE DELETE OR UPDATE ON public.case_transition FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER change_document_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.change_document FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('watch');
CREATE TRIGGER change_event_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.change_event FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('watch');
CREATE TRIGGER change_obligation_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.change_obligation FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('watch');
CREATE TRIGGER change_term_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.change_term FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('watch');
CREATE TRIGGER change_type_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.change_type_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER change_type_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.change_type FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER comment_revision_append_only BEFORE DELETE OR UPDATE ON public.comment_revision FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER compliance_assessment_append_only BEFORE DELETE OR UPDATE ON public.compliance_assessment FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER duty_type_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.duty_type_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER duty_type_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.duty_type FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER eval_question_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.eval_question FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('eval');
CREATE TRIGGER eval_run_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.eval_run FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('eval');
CREATE TRIGGER flag_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.flag_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER flag_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.flag FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER footprint_history_append_only BEFORE DELETE OR UPDATE ON public.footprint_history FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER gap_accepted_guard BEFORE INSERT OR UPDATE OF status_id, accepted_by_id ON public.gap FOR EACH ROW EXECUTE FUNCTION public.cw_gap_accepted_guard();
CREATE TRIGGER instrument_level_kind_not_standard_with_provisions BEFORE UPDATE OF kind ON public.instrument_level FOR EACH ROW EXECUTE FUNCTION public.cw_instrument_level_kind_not_standard_with_provisions();
CREATE TRIGGER instrument_level_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.instrument_level_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER instrument_level_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.instrument_level FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER instrument_level_not_standard_with_provisions BEFORE UPDATE OF level_id ON public.instrument FOR EACH ROW EXECUTE FUNCTION public.cw_instrument_level_not_standard_with_provisions();
CREATE TRIGGER instrument_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.instrument FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER instrument_relation_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.instrument_relation FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER instrument_summary_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.instrument_summary FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER instrument_title_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.instrument_title FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER jurisdiction_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.jurisdiction_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER jurisdiction_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.jurisdiction FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER language_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.language FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('seed');
CREATE TRIGGER library_tag_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.library_tag_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER library_tag_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.library_tag FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER login_event_append_only BEFORE DELETE OR UPDATE ON public.login_event FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER obligation_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.obligation FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'reverification', 'seed');
CREATE TRIGGER obligation_provision_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.obligation_provision FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER obligation_relation_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.obligation_relation FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER obligation_summary_append_only BEFORE DELETE OR UPDATE ON public.obligation_summary FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER obligation_summary_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.obligation_summary FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER obligation_tag_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.obligation_tag FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER obligation_term_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.obligation_term FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER obligation_title_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.obligation_title FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER obligation_version_append_only BEFORE DELETE OR UPDATE ON public.obligation_version FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER obligation_version_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.obligation_version FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER org_unit_entity_term_guard BEFORE INSERT OR UPDATE OF entity_term_id ON public.org_unit FOR EACH ROW EXECUTE FUNCTION public.cw_org_unit_entity_term_guard();
CREATE TRIGGER outbox_event_append_only BEFORE DELETE OR UPDATE ON public.outbox_event FOR EACH ROW EXECUTE FUNCTION public.cw_outbox_guard();
CREATE TRIGGER proposal_batch_row_decision_guard BEFORE DELETE OR UPDATE ON public.proposal_batch_row FOR EACH ROW EXECUTE FUNCTION public.cw_proposal_batch_row_guard();
CREATE TRIGGER provision_kind_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.provision_kind_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER provision_kind_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.provision_kind FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER provision_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.provision FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER provision_not_under_standard BEFORE INSERT OR UPDATE OF instrument_id ON public.provision FOR EACH ROW EXECUTE FUNCTION public.cw_provision_not_under_standard();
CREATE TRIGGER provision_text_append_only BEFORE DELETE OR UPDATE ON public.provision_text FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER provision_text_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.provision_text FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER provision_version_append_only BEFORE DELETE OR UPDATE ON public.provision_version FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER provision_version_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.provision_version FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER recurring_duty_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.recurring_duty FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER register_entry_legal_entity_guard BEFORE INSERT OR UPDATE OF org_unit_id ON public.register_entry FOR EACH ROW EXECUTE FUNCTION public.cw_register_entry_legal_entity_guard();
CREATE TRIGGER regulatory_change_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.regulatory_change FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('watch');
CREATE TRIGGER rejection_reason_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.rejection_reason_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER rejection_reason_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.rejection_reason FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER relation_type_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.relation_type_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER relation_type_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.relation_type FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER search_chunk_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.search_chunk FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('index');
CREATE TRIGGER source_check_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.source_check FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('watch');
CREATE TRIGGER source_kind_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.source_kind_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER source_kind_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.source_kind FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER source_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.source FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('watch');
CREATE TRIGGER taxonomy_term_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.taxonomy_term_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER taxonomy_term_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.taxonomy_term FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER tenant_agent_fence BEFORE INSERT OR DELETE OR UPDATE ON public.tenant_agent FOR EACH ROW EXECUTE FUNCTION public.cw_tenant_agent_fence();
CREATE TRIGGER term_dimension_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.term_dimension_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER term_dimension_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.term_dimension FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER urgency_label_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.urgency_label FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER urgency_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.urgency FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'seed');
CREATE TRIGGER verification_append_only BEFORE DELETE OR UPDATE ON public.verification FOR EACH ROW EXECUTE FUNCTION public.cw_append_only_guard();
CREATE TRIGGER verification_library_door BEFORE INSERT OR DELETE OR UPDATE OR TRUNCATE ON public.verification FOR EACH STATEMENT EXECUTE FUNCTION public.cw_library_door_guard('proposal', 'reverification', 'seed');
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_case_id_e901a59c_fk_change_case_id FOREIGN KEY (case_id) REFERENCES public.change_case(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_created_by_id_1ccc6e3d_fk_app_user_id FOREIGN KEY (created_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_created_by_id_same_tenant FOREIGN KEY (created_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_done_by_id_729bd03b_fk_app_user_id FOREIGN KEY (done_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_done_by_id_same_tenant FOREIGN KEY (done_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_owner_id_72db5059_fk_app_user_id FOREIGN KEY (owner_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_owner_id_same_tenant FOREIGN KEY (owner_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_removed_by_id_80182509_fk_app_user_id FOREIGN KEY (removed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.action
    ADD CONSTRAINT action_removed_by_id_same_tenant FOREIGN KEY (removed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.agent_access_call
    ADD CONSTRAINT agent_access_call_acting_user_id_84034b55_fk_app_user_id FOREIGN KEY (acting_user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_access_call
    ADD CONSTRAINT agent_access_call_acting_user_id_same_tenant FOREIGN KEY (acting_user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.agent_access_call
    ADD CONSTRAINT agent_access_call_agent_access_id_445520d8_fk_agent_access_id FOREIGN KEY (agent_access_id) REFERENCES public.agent_access(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_access
    ADD CONSTRAINT agent_access_created_by_id_b8c98d5e_fk_app_user_id FOREIGN KEY (created_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_access
    ADD CONSTRAINT agent_access_created_by_id_same_tenant FOREIGN KEY (created_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.agent_access_department
    ADD CONSTRAINT agent_access_departm_agent_access_id_97024cb8_fk_agent_acc FOREIGN KEY (agent_access_id) REFERENCES public.agent_access(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_access_department
    ADD CONSTRAINT agent_access_department_department_id_cd57b2e8_fk_org_unit_id FOREIGN KEY (department_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_access
    ADD CONSTRAINT agent_access_owner_team_id_73da4e8c_fk_team_id FOREIGN KEY (owner_team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_access_product
    ADD CONSTRAINT agent_access_product_agent_access_id_39e0d7c7_fk_agent_acc FOREIGN KEY (agent_access_id) REFERENCES public.agent_access(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_access_product
    ADD CONSTRAINT agent_access_product_product_id_458b29c3_fk_tenant_product_id FOREIGN KEY (product_id) REFERENCES public.tenant_product(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_access
    ADD CONSTRAINT agent_access_revoked_by_id_4c9f09d5_fk_app_user_id FOREIGN KEY (revoked_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_access
    ADD CONSTRAINT agent_access_revoked_by_id_same_tenant FOREIGN KEY (revoked_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.agent_run
    ADD CONSTRAINT agent_run_agent_id_c7f96759_fk_agent_id FOREIGN KEY (agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_run
    ADD CONSTRAINT agent_run_agent_version_id_47ed4757_fk_agent_version_id FOREIGN KEY (agent_version_id) REFERENCES public.agent_version(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_run
    ADD CONSTRAINT agent_run_interrupted_by_id_78465308_fk_app_user_id FOREIGN KEY (interrupted_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_run
    ADD CONSTRAINT agent_run_requested_by_id_659d3fa3_fk_app_user_id FOREIGN KEY (requested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_run
    ADD CONSTRAINT agent_run_research_request_id_85ab8df9_fk_research_request_id FOREIGN KEY (research_request_id) REFERENCES public.research_request(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_run
    ADD CONSTRAINT agent_run_tenant_agent_id_6c15a3fe_fk_tenant_agent_id FOREIGN KEY (tenant_agent_id) REFERENCES public.tenant_agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_version
    ADD CONSTRAINT agent_version_agent_id_fe40f9d7_fk_agent_id FOREIGN KEY (agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.agent_version
    ADD CONSTRAINT agent_version_published_by_id_608316f8_fk_app_user_id FOREIGN KEY (published_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.ai_generation
    ADD CONSTRAINT ai_generation_agent_run_id_87170f00_fk_agent_run_id FOREIGN KEY (agent_run_id) REFERENCES public.agent_run(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.ai_generation
    ADD CONSTRAINT ai_generation_asker_id_fce8d1cb_fk_app_user_id FOREIGN KEY (asker_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.ai_generation
    ADD CONSTRAINT ai_generation_reviewed_by_id_3d7b687f_fk_app_user_id FOREIGN KEY (reviewed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.app_user
    ADD CONSTRAINT app_user_locale_id_a804377a_fk_language_id FOREIGN KEY (locale_id) REFERENCES public.language(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.authority
    ADD CONSTRAINT authority_jurisdiction_id_1e3cc62c_fk_jurisdiction_id FOREIGN KEY (jurisdiction_id) REFERENCES public.jurisdiction(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.briefing_item
    ADD CONSTRAINT briefing_item_briefing_id_92006d48_fk_briefing_id FOREIGN KEY (briefing_id) REFERENCES public.briefing(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.briefing_item
    ADD CONSTRAINT briefing_item_case_id_c8be87dc_fk_change_case_id FOREIGN KEY (case_id) REFERENCES public.change_case(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.calendar_feed
    ADD CONSTRAINT calendar_feed_user_id_36b0262f_fk_app_user_id FOREIGN KEY (user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.case_obligation_link
    ADD CONSTRAINT case_obligation_link_case_id_ba20141c_fk_change_case_id FOREIGN KEY (case_id) REFERENCES public.change_case(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.case_obligation_link
    ADD CONSTRAINT case_obligation_link_decided_by_id_8529ec3e_fk_app_user_id FOREIGN KEY (decided_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.case_obligation_link
    ADD CONSTRAINT case_obligation_link_decided_by_id_same_tenant FOREIGN KEY (decided_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.case_obligation_link
    ADD CONSTRAINT case_obligation_link_obligation_id_20e10b68_fk_obligation_id FOREIGN KEY (obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.case_sub_status_label
    ADD CONSTRAINT case_sub_status_labe_vocabulary_id_96f63602_fk_case_sub_ FOREIGN KEY (vocabulary_id) REFERENCES public.case_sub_status(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.case_transition
    ADD CONSTRAINT case_transition_by_user_id_96bbef20_fk_app_user_id FOREIGN KEY (by_user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.case_transition
    ADD CONSTRAINT case_transition_by_user_id_same_tenant FOREIGN KEY (by_user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.case_transition
    ADD CONSTRAINT case_transition_case_id_13a4c49a_fk_change_case_id FOREIGN KEY (case_id) REFERENCES public.change_case(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_change_id_ce77bacb_fk_regulatory_change_id FOREIGN KEY (change_id) REFERENCES public.regulatory_change(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_close_reason_id_79640caf_fk_close_reason_id FOREIGN KEY (close_reason_id) REFERENCES public.close_reason(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_dismissed_by_id_eac35138_fk_app_user_id FOREIGN KEY (dismissed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_dismissed_by_id_same_tenant FOREIGN KEY (dismissed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_dismissed_reason_id_d0d58e42_fk_dismissal_reason_id FOREIGN KEY (dismissed_reason_id) REFERENCES public.dismissal_reason(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_owner_id_7fe1660f_fk_app_user_id FOREIGN KEY (owner_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_owner_id_same_tenant FOREIGN KEY (owner_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_owner_team_id_c5667b72_fk_team_id FOREIGN KEY (owner_team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_signed_off_by_id_265b081a_fk_app_user_id FOREIGN KEY (signed_off_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_signed_off_by_id_same_tenant FOREIGN KEY (signed_off_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_signoff_requested_by_id_8fccff8b_fk_app_user_id FOREIGN KEY (signoff_requested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_signoff_requested_by_id_same_tenant FOREIGN KEY (signoff_requested_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_so_what_confirmed_by_id_91904138_fk_app_user_id FOREIGN KEY (so_what_confirmed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_so_what_confirmed_by_id_same_tenant FOREIGN KEY (so_what_confirmed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_sub_status_id_e7ab2e37_fk_case_sub_status_id FOREIGN KEY (sub_status_id) REFERENCES public.case_sub_status(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_triaged_by_id_b59a2ee9_fk_app_user_id FOREIGN KEY (triaged_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_triaged_by_id_same_tenant FOREIGN KEY (triaged_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.change_case
    ADD CONSTRAINT change_case_urgency_id_17f302cf_fk_urgency_id FOREIGN KEY (urgency_id) REFERENCES public.urgency(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_document
    ADD CONSTRAINT change_document_change_id_9c47700f_fk_regulatory_change_id FOREIGN KEY (change_id) REFERENCES public.regulatory_change(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_event
    ADD CONSTRAINT change_event_change_id_844210a8_fk_regulatory_change_id FOREIGN KEY (change_id) REFERENCES public.regulatory_change(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_obligation
    ADD CONSTRAINT change_obligation_change_id_44c07721_fk_regulatory_change_id FOREIGN KEY (change_id) REFERENCES public.regulatory_change(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_obligation
    ADD CONSTRAINT change_obligation_confirmed_by_agent_id_5557b602_fk_agent_id FOREIGN KEY (confirmed_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_obligation
    ADD CONSTRAINT change_obligation_confirmed_by_id_93d0acb9_fk_app_user_id FOREIGN KEY (confirmed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_obligation
    ADD CONSTRAINT change_obligation_obligation_id_e3418d06_fk_obligation_id FOREIGN KEY (obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_obligation
    ADD CONSTRAINT change_obligation_suggested_by_agent_id_8fe626cd_fk_agent_id FOREIGN KEY (suggested_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_obligation
    ADD CONSTRAINT change_obligation_suggested_by_id_fdd4007f_fk_app_user_id FOREIGN KEY (suggested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_change_id_e7a74c79_fk_regulatory_change_id FOREIGN KEY (change_id) REFERENCES public.regulatory_change(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_confirmed_by_agent_id_085c2f6f_fk_agent_id FOREIGN KEY (confirmed_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_confirmed_by_id_4c8c3d58_fk_app_user_id FOREIGN KEY (confirmed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_flag_id_45af71f8_fk_flag_id FOREIGN KEY (flag_id) REFERENCES public.flag(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_suggested_by_agent_id_29b9a868_fk_agent_id FOREIGN KEY (suggested_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_suggested_by_id_27f61c73_fk_app_user_id FOREIGN KEY (suggested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_term
    ADD CONSTRAINT change_term_term_id_f5492d94_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_type
    ADD CONSTRAINT change_type_applied_by_proposal_id_04b57b05_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_type_label
    ADD CONSTRAINT change_type_label_vocabulary_id_949164d5_fk_change_type_id FOREIGN KEY (vocabulary_id) REFERENCES public.change_type(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.change_type
    ADD CONSTRAINT change_type_verified_by_agent_id_702d698c_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.close_reason_label
    ADD CONSTRAINT close_reason_label_vocabulary_id_73f075c0_fk_close_reason_id FOREIGN KEY (vocabulary_id) REFERENCES public.close_reason(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.comment
    ADD CONSTRAINT comment_author_id_36cf9cf3_fk_app_user_id FOREIGN KEY (author_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.comment
    ADD CONSTRAINT comment_author_is_member FOREIGN KEY (author_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.comment_mention
    ADD CONSTRAINT comment_mention_comment_id_34094d5b_fk_comment_id FOREIGN KEY (comment_id) REFERENCES public.comment(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.comment_mention
    ADD CONSTRAINT comment_mention_user_id_3fabeafb_fk_app_user_id FOREIGN KEY (user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.comment_mention
    ADD CONSTRAINT comment_mention_user_is_member FOREIGN KEY (user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.comment_revision
    ADD CONSTRAINT comment_revision_comment_id_9ec83f48_fk_comment_id FOREIGN KEY (comment_id) REFERENCES public.comment(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.comment_revision
    ADD CONSTRAINT comment_revision_edited_by_id_f0ed1048_fk_app_user_id FOREIGN KEY (edited_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.comment_revision
    ADD CONSTRAINT comment_revision_editor_is_member FOREIGN KEY (edited_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.compliance_assessment
    ADD CONSTRAINT compliance_assessmen_scope_id_db7d2891_fk_tenant_ob FOREIGN KEY (scope_id) REFERENCES public.tenant_obligation_scope(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.compliance_assessment
    ADD CONSTRAINT compliance_assessmen_status_id_a055a68a_fk_complianc FOREIGN KEY (status_id) REFERENCES public.compliance_status(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.compliance_assessment
    ADD CONSTRAINT compliance_assessmen_tenant_obligation_id_11f4c37a_fk_tenant_ob FOREIGN KEY (tenant_obligation_id) REFERENCES public.tenant_obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.compliance_assessment
    ADD CONSTRAINT compliance_assessment_assessed_by_id_f16849f9_fk_app_user_id FOREIGN KEY (assessed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.compliance_assessment
    ADD CONSTRAINT compliance_assessment_assessed_by_id_same_tenant FOREIGN KEY (assessed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.compliance_assessment
    ADD CONSTRAINT compliance_assessment_risk_rating_id_6e2708dc_fk_risk_rating_id FOREIGN KEY (risk_rating_id) REFERENCES public.risk_rating(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.compliance_status_label
    ADD CONSTRAINT compliance_status_la_vocabulary_id_8daadd3d_fk_complianc FOREIGN KEY (vocabulary_id) REFERENCES public.compliance_status(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.dismissal_reason_label
    ADD CONSTRAINT dismissal_reason_lab_vocabulary_id_04318d3c_fk_dismissal FOREIGN KEY (vocabulary_id) REFERENCES public.dismissal_reason(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_completed_by_id_3e9b68e0_fk_app_user_id FOREIGN KEY (completed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_completed_by_id_same_tenant FOREIGN KEY (completed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_org_unit_id_91e2f402_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_owner_id_719301bf_fk_app_user_id FOREIGN KEY (owner_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_owner_id_same_tenant FOREIGN KEY (owner_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_owner_team_id_68c2c448_fk_team_id FOREIGN KEY (owner_team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_recurring_duty_id_e1bb3a48_fk_recurring_duty_id FOREIGN KEY (recurring_duty_id) REFERENCES public.recurring_duty(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.duty_occurrence
    ADD CONSTRAINT duty_occurrence_tenant_obligation_id_e97165c1_fk_tenant_ob FOREIGN KEY (tenant_obligation_id) REFERENCES public.tenant_obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.duty_type
    ADD CONSTRAINT duty_type_applied_by_proposal_id_b7c29917_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.duty_type_label
    ADD CONSTRAINT duty_type_label_vocabulary_id_6439ba70_fk_duty_type_id FOREIGN KEY (vocabulary_id) REFERENCES public.duty_type(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.duty_type
    ADD CONSTRAINT duty_type_verified_by_agent_id_431a36b4_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.effort_size_label
    ADD CONSTRAINT effort_size_label_vocabulary_id_508e623b_fk_effort_size_id FOREIGN KEY (vocabulary_id) REFERENCES public.effort_size(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.email_message
    ADD CONSTRAINT email_message_user_id_c0129e0a_fk_app_user_id FOREIGN KEY (user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.email_message
    ADD CONSTRAINT email_message_user_is_member FOREIGN KEY (user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.entity_scope_exclusion
    ADD CONSTRAINT entity_scope_exclusi_request_id_a3ff5d01_fk_footprint FOREIGN KEY (request_id) REFERENCES public.footprint_change_request(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.entity_scope_exclusion
    ADD CONSTRAINT entity_scope_exclusion_added_by_id_df3f4a18_fk_app_user_id FOREIGN KEY (added_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.entity_scope_exclusion
    ADD CONSTRAINT entity_scope_exclusion_org_unit_id_316367fe_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.entity_scope_exclusion
    ADD CONSTRAINT entity_scope_exclusion_term_id_0cc7c54e_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.eval_question
    ADD CONSTRAINT eval_question_lang_00009b44_fk_language_key FOREIGN KEY (lang) REFERENCES public.language(key) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.evidence
    ADD CONSTRAINT evidence_case_id_8efce6ad_fk_change_case_id FOREIGN KEY (case_id) REFERENCES public.change_case(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.evidence
    ADD CONSTRAINT evidence_uploaded_by_id_8bc2af6e_fk_app_user_id FOREIGN KEY (uploaded_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.evidence
    ADD CONSTRAINT evidence_uploaded_by_id_same_tenant FOREIGN KEY (uploaded_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.export_job
    ADD CONSTRAINT export_job_requested_by_id_49e47d29_fk_app_user_id FOREIGN KEY (requested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.flag
    ADD CONSTRAINT flag_applied_by_proposal_id_a3ac9e46_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.flag_label
    ADD CONSTRAINT flag_label_vocabulary_id_14668dc7_fk_flag_id FOREIGN KEY (vocabulary_id) REFERENCES public.flag(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.flag
    ADD CONSTRAINT flag_verified_by_agent_id_12f5db62_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_add
    ADD CONSTRAINT footprint_change_add_request_id_09da2171_fk_footprint FOREIGN KEY (request_id) REFERENCES public.footprint_change_request(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_add
    ADD CONSTRAINT footprint_change_add_term_id_f3c4518f_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_entity_term
    ADD CONSTRAINT footprint_change_ent_org_unit_id_923037f6_fk_org_unit_ FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_entity_term
    ADD CONSTRAINT footprint_change_ent_request_id_e434e014_fk_footprint FOREIGN KEY (request_id) REFERENCES public.footprint_change_request(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_entity_term
    ADD CONSTRAINT footprint_change_ent_term_id_2c917d2a_fk_taxonomy_ FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_remove
    ADD CONSTRAINT footprint_change_rem_request_id_711baecd_fk_footprint FOREIGN KEY (request_id) REFERENCES public.footprint_change_request(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_remove
    ADD CONSTRAINT footprint_change_remove_term_id_d6d86b3e_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_request
    ADD CONSTRAINT footprint_change_req_requested_by_id_ac8062bc_fk_app_user_ FOREIGN KEY (requested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_request
    ADD CONSTRAINT footprint_change_request_decided_by_id_c0eb7c4a_fk_app_user_id FOREIGN KEY (decided_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_scope_item
    ADD CONSTRAINT footprint_change_sco_request_id_87435d0d_fk_footprint FOREIGN KEY (request_id) REFERENCES public.footprint_change_request(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_change_scope_item
    ADD CONSTRAINT footprint_change_sco_scope_item_id_1a413198_fk_scope_ite FOREIGN KEY (scope_item_id) REFERENCES public.scope_item(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_history
    ADD CONSTRAINT footprint_history_changed_by_id_ba7e9043_fk_app_user_id FOREIGN KEY (changed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_history
    ADD CONSTRAINT footprint_history_org_unit_id_5a804779_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_history
    ADD CONSTRAINT footprint_history_request_id_27b0829b_fk_footprint FOREIGN KEY (request_id) REFERENCES public.footprint_change_request(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_history
    ADD CONSTRAINT footprint_history_scope_item_id_e63c3d37_fk_scope_item_id FOREIGN KEY (scope_item_id) REFERENCES public.scope_item(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_history
    ADD CONSTRAINT footprint_history_term_id_dbc5a7bb_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_term
    ADD CONSTRAINT footprint_term_added_by_id_80905cd9_fk_app_user_id FOREIGN KEY (added_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.footprint_term
    ADD CONSTRAINT footprint_term_term_id_42575ac0_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_acceptance_reason_id_d561c331_fk_risk_acceptance_reason_id FOREIGN KEY (acceptance_reason_id) REFERENCES public.risk_acceptance_reason(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_acceptance_requested_by_id_2856faeb_fk_app_user_id FOREIGN KEY (acceptance_requested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_acceptance_requested_by_id_same_tenant FOREIGN KEY (acceptance_requested_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_accepted_by_id_752db397_fk_app_user_id FOREIGN KEY (accepted_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_accepted_by_id_same_tenant FOREIGN KEY (accepted_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_closed_by_id_d09694fc_fk_app_user_id FOREIGN KEY (closed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_closed_by_id_same_tenant FOREIGN KEY (closed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_identified_by_id_068ba155_fk_app_user_id FOREIGN KEY (identified_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_identified_by_id_same_tenant FOREIGN KEY (identified_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_org_unit_id_d8766458_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_owner_id_f65089d9_fk_app_user_id FOREIGN KEY (owner_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_owner_id_same_tenant FOREIGN KEY (owner_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_owner_team_id_42124fc2_fk_team_id FOREIGN KEY (owner_team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_severity_id_792f7979_fk_risk_rating_id FOREIGN KEY (severity_id) REFERENCES public.risk_rating(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_source_id_9525dc1d_fk_gap_source_id FOREIGN KEY (source_id) REFERENCES public.gap_source(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap_source_label
    ADD CONSTRAINT gap_source_label_vocabulary_id_2dbcca75_fk_gap_source_id FOREIGN KEY (vocabulary_id) REFERENCES public.gap_source(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_status_id_a93652a5_fk_gap_status_id FOREIGN KEY (status_id) REFERENCES public.gap_status(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap_status_label
    ADD CONSTRAINT gap_status_label_vocabulary_id_c2b90415_fk_gap_status_id FOREIGN KEY (vocabulary_id) REFERENCES public.gap_status(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_tenant_obligation_id_93bc6409_fk_tenant_obligation_id FOREIGN KEY (tenant_obligation_id) REFERENCES public.tenant_obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.gap
    ADD CONSTRAINT gap_unit_id_a72db0a4_fk_soa_unit_id FOREIGN KEY (unit_id) REFERENCES public.soa_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.impact_assessment
    ADD CONSTRAINT impact_assessment_case_id_97da53a3_fk_change_case_id FOREIGN KEY (case_id) REFERENCES public.change_case(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.impact_assessment
    ADD CONSTRAINT impact_assessment_effort_id_99dc19f8_fk_effort_size_id FOREIGN KEY (effort_id) REFERENCES public.effort_size(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.impact_assessment
    ADD CONSTRAINT impact_assessment_saved_by_id_5b660fdd_fk_app_user_id FOREIGN KEY (saved_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.impact_assessment
    ADD CONSTRAINT impact_assessment_saved_by_id_same_tenant FOREIGN KEY (saved_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.instrument
    ADD CONSTRAINT instrument_authority_id_9d5880bf_fk_authority_id FOREIGN KEY (authority_id) REFERENCES public.authority(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument
    ADD CONSTRAINT instrument_jurisdiction_id_1e012fd4_fk_jurisdiction_id FOREIGN KEY (jurisdiction_id) REFERENCES public.jurisdiction(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_level
    ADD CONSTRAINT instrument_level_applied_by_proposal_id_776afa8a_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument
    ADD CONSTRAINT instrument_level_id_3749959a_fk_instrument_level_id FOREIGN KEY (level_id) REFERENCES public.instrument_level(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_level_label
    ADD CONSTRAINT instrument_level_lab_vocabulary_id_9a7b3345_fk_instrumen FOREIGN KEY (vocabulary_id) REFERENCES public.instrument_level(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_level
    ADD CONSTRAINT instrument_level_verified_by_agent_id_e544a6dc_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument
    ADD CONSTRAINT instrument_regime_id_b358fffa_fk_taxonomy_term_id FOREIGN KEY (regime_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_relation
    ADD CONSTRAINT instrument_relation_from_instrument_id_3de6ea36_fk_instrumen FOREIGN KEY (from_instrument_id) REFERENCES public.instrument(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_relation
    ADD CONSTRAINT instrument_relation_relation_type_id_9a9edffb_fk_relation_ FOREIGN KEY (relation_type_id) REFERENCES public.relation_type(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_relation
    ADD CONSTRAINT instrument_relation_to_instrument_id_b45fca4a_fk_instrument_id FOREIGN KEY (to_instrument_id) REFERENCES public.instrument(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_summary
    ADD CONSTRAINT instrument_summary_instrument_id_a034530f_fk_instrument_id FOREIGN KEY (instrument_id) REFERENCES public.instrument(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_summary
    ADD CONSTRAINT instrument_summary_language_id_bc7406ec_fk_language_key FOREIGN KEY (language_id) REFERENCES public.language(key) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_title
    ADD CONSTRAINT instrument_title_instrument_id_25c565af_fk_instrument_id FOREIGN KEY (instrument_id) REFERENCES public.instrument(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument_title
    ADD CONSTRAINT instrument_title_language_id_73b4410b_fk_language_key FOREIGN KEY (language_id) REFERENCES public.language(key) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument
    ADD CONSTRAINT instrument_verified_by_agent_id_6da877c8_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.instrument
    ADD CONSTRAINT instrument_verified_by_id_fe7d89c4_fk_app_user_id FOREIGN KEY (verified_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.internal_item
    ADD CONSTRAINT internal_item_kind_id_4c877c3d_fk_link_kind_id FOREIGN KEY (kind_id) REFERENCES public.link_kind(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.internal_item
    ADD CONSTRAINT internal_item_org_unit_id_0d47fb5a_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.internal_item
    ADD CONSTRAINT internal_item_owner_team_id_073bcc10_fk_team_id FOREIGN KEY (owner_team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.internal_item
    ADD CONSTRAINT internal_item_owner_user_id_18413b27_fk_app_user_id FOREIGN KEY (owner_user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.internal_item
    ADD CONSTRAINT internal_item_owner_user_id_same_tenant FOREIGN KEY (owner_user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.internal_link
    ADD CONSTRAINT internal_link_created_by_id_475381f7_fk_app_user_id FOREIGN KEY (created_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.internal_link
    ADD CONSTRAINT internal_link_created_by_id_same_tenant FOREIGN KEY (created_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.internal_link
    ADD CONSTRAINT internal_link_internal_item_id_8386ca62_fk_internal_item_id FOREIGN KEY (internal_item_id) REFERENCES public.internal_item(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.internal_link
    ADD CONSTRAINT internal_link_removed_by_id_97900ea4_fk_app_user_id FOREIGN KEY (removed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.internal_link
    ADD CONSTRAINT internal_link_removed_by_id_same_tenant FOREIGN KEY (removed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.internal_link
    ADD CONSTRAINT internal_link_tenant_obligation_id_c15b321d_fk_tenant_ob FOREIGN KEY (tenant_obligation_id) REFERENCES public.tenant_obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.interpretation
    ADD CONSTRAINT interpretation_author_id_e943034f_fk_app_user_id FOREIGN KEY (author_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.interpretation
    ADD CONSTRAINT interpretation_author_id_same_tenant FOREIGN KEY (author_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.interpretation
    ADD CONSTRAINT interpretation_tenant_obligation_id_fa73c2ef_fk_tenant_ob FOREIGN KEY (tenant_obligation_id) REFERENCES public.tenant_obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.jurisdiction
    ADD CONSTRAINT jurisdiction_applied_by_proposal_id_b565280b_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.jurisdiction
    ADD CONSTRAINT jurisdiction_default_language_id_53b3e251_fk_language_id FOREIGN KEY (default_language_id) REFERENCES public.language(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.jurisdiction_label
    ADD CONSTRAINT jurisdiction_label_vocabulary_id_42190c2e_fk_jurisdiction_id FOREIGN KEY (vocabulary_id) REFERENCES public.jurisdiction(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.jurisdiction
    ADD CONSTRAINT jurisdiction_parent_id_d988dbcb_fk_jurisdiction_id FOREIGN KEY (parent_id) REFERENCES public.jurisdiction(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.jurisdiction
    ADD CONSTRAINT jurisdiction_verified_by_agent_id_541adcb8_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.library_tag
    ADD CONSTRAINT library_tag_applied_by_proposal_id_90c4a216_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.library_tag_label
    ADD CONSTRAINT library_tag_label_vocabulary_id_77fbc852_fk_library_tag_id FOREIGN KEY (vocabulary_id) REFERENCES public.library_tag(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.library_tag
    ADD CONSTRAINT library_tag_verified_by_agent_id_1b4a7c45_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.licence
    ADD CONSTRAINT licence_authority_id_da9a1000_fk_authority_id FOREIGN KEY (authority_id) REFERENCES public.authority(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.licence
    ADD CONSTRAINT licence_licence_type_id_182a291f_fk_taxonomy_term_id FOREIGN KEY (licence_type_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.licence
    ADD CONSTRAINT licence_org_unit_id_f635b8b0_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.licence
    ADD CONSTRAINT licence_owner_team_id_89732a36_fk_team_id FOREIGN KEY (owner_team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.licence
    ADD CONSTRAINT licence_owner_user_id_d7384db4_fk_app_user_id FOREIGN KEY (owner_user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.licence
    ADD CONSTRAINT licence_owner_user_id_same_tenant FOREIGN KEY (owner_user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.licence_service_term
    ADD CONSTRAINT licence_service_term_licence_id_cffb3e5b_fk_licence_id FOREIGN KEY (licence_id) REFERENCES public.licence(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.licence_service_term
    ADD CONSTRAINT licence_service_term_term_id_3ff138d8_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.link_kind_label
    ADD CONSTRAINT link_kind_label_vocabulary_id_1f21bb1f_fk_link_kind_id FOREIGN KEY (vocabulary_id) REFERENCES public.link_kind(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.login_event
    ADD CONSTRAINT login_event_user_id_c3410761_fk_app_user_id FOREIGN KEY (user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.membership
    ADD CONSTRAINT membership_delegate_id_1110721d_fk_app_user_id FOREIGN KEY (delegate_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.membership
    ADD CONSTRAINT membership_invited_by_id_4be19daa_fk_app_user_id FOREIGN KEY (invited_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.membership_role
    ADD CONSTRAINT membership_role_membership_id_43aa3268_fk_membership_id FOREIGN KEY (membership_id) REFERENCES public.membership(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.membership_role
    ADD CONSTRAINT membership_role_role_id_66293d6b_fk_tenant_role_id FOREIGN KEY (role_id) REFERENCES public.tenant_role(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.membership
    ADD CONSTRAINT membership_user_id_3409a104_fk_app_user_id FOREIGN KEY (user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.notification
    ADD CONSTRAINT notification_on_behalf_of_id_52e9610a_fk_app_user_id FOREIGN KEY (on_behalf_of_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.notification
    ADD CONSTRAINT notification_on_behalf_of_member FOREIGN KEY (on_behalf_of_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.notification
    ADD CONSTRAINT notification_user_id_1002fc38_fk_app_user_id FOREIGN KEY (user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.notification
    ADD CONSTRAINT notification_user_is_member FOREIGN KEY (user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.obligation
    ADD CONSTRAINT obligation_duty_type_id_15054675_fk_duty_type_id FOREIGN KEY (duty_type_id) REFERENCES public.duty_type(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation
    ADD CONSTRAINT obligation_instrument_id_4de013bc_fk_instrument_id FOREIGN KEY (instrument_id) REFERENCES public.instrument(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_provision
    ADD CONSTRAINT obligation_provision_obligation_id_323433e5_fk_obligation_id FOREIGN KEY (obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_provision
    ADD CONSTRAINT obligation_provision_provision_id_214a4c62_fk_provision_id FOREIGN KEY (provision_id) REFERENCES public.provision(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_relation
    ADD CONSTRAINT obligation_relation_from_obligation_id_b36ec2c2_fk_obligatio FOREIGN KEY (from_obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_relation
    ADD CONSTRAINT obligation_relation_relation_type_id_b27b41b8_fk_relation_ FOREIGN KEY (relation_type_id) REFERENCES public.relation_type(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_relation
    ADD CONSTRAINT obligation_relation_to_obligation_id_985990d0_fk_obligation_id FOREIGN KEY (to_obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_summary
    ADD CONSTRAINT obligation_summary_language_id_90995887_fk_language_key FOREIGN KEY (language_id) REFERENCES public.language(key) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_summary
    ADD CONSTRAINT obligation_summary_version_id_ba410b1b_fk_obligation_version_id FOREIGN KEY (version_id) REFERENCES public.obligation_version(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_tag
    ADD CONSTRAINT obligation_tag_obligation_id_6097609c_fk_obligation_id FOREIGN KEY (obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_tag
    ADD CONSTRAINT obligation_tag_tag_id_1552a966_fk_library_tag_id FOREIGN KEY (tag_id) REFERENCES public.library_tag(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_term
    ADD CONSTRAINT obligation_term_obligation_id_21652fa1_fk_obligation_id FOREIGN KEY (obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_term
    ADD CONSTRAINT obligation_term_term_id_46a83fdb_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_title
    ADD CONSTRAINT obligation_title_language_id_776e45d4_fk_language_key FOREIGN KEY (language_id) REFERENCES public.language(key) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_title
    ADD CONSTRAINT obligation_title_obligation_id_b2f929b6_fk_obligation_id FOREIGN KEY (obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation
    ADD CONSTRAINT obligation_verified_by_agent_id_b39a443b_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation
    ADD CONSTRAINT obligation_verified_by_id_693cd7e8_fk_app_user_id FOREIGN KEY (verified_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_version
    ADD CONSTRAINT obligation_version_applied_by_proposal__9547a7ef_fk_proposal_ FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_version
    ADD CONSTRAINT obligation_version_approved_by_id_0673ff17_fk_app_user_id FOREIGN KEY (approved_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_version
    ADD CONSTRAINT obligation_version_obligation_id_d30678cb_fk_obligation_id FOREIGN KEY (obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.obligation_version
    ADD CONSTRAINT obligation_version_verified_by_agent_id_68f996c7_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.org_unit
    ADD CONSTRAINT org_unit_entity_term_id_4dfef680_fk_taxonomy_term_id FOREIGN KEY (entity_term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.org_unit
    ADD CONSTRAINT org_unit_head_user_id_62df4503_fk_app_user_id FOREIGN KEY (head_user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.org_unit
    ADD CONSTRAINT org_unit_head_user_id_same_tenant FOREIGN KEY (head_user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.org_unit
    ADD CONSTRAINT org_unit_parent_id_6ae0d3ba_fk_org_unit_id FOREIGN KEY (parent_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.outbox_event
    ADD CONSTRAINT outbox_event_audit_event_id_fa169877_fk_audit_event_id FOREIGN KEY (audit_event_id) REFERENCES public.audit_event(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_added_by_id_23e3dd60_fk_app_user_id FOREIGN KEY (added_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_added_by_id_same_tenant FOREIGN KEY (added_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_case_id_049aebc0_fk_change_case_id FOREIGN KEY (case_id) REFERENCES public.change_case(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_removed_by_id_f25f0ac1_fk_app_user_id FOREIGN KEY (removed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_removed_by_id_same_tenant FOREIGN KEY (removed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_team_id_11757b04_fk_team_id FOREIGN KEY (team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_tenant_obligation_id_519fb7c3_fk_tenant_ob FOREIGN KEY (tenant_obligation_id) REFERENCES public.tenant_obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_user_id_8d68cba9_fk_app_user_id FOREIGN KEY (user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.participant
    ADD CONSTRAINT participant_user_id_same_tenant FOREIGN KEY (user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.platform_role_assignment
    ADD CONSTRAINT platform_role_assignment_role_id_59c8d410_fk_platform_role_id FOREIGN KEY (role_id) REFERENCES public.platform_role(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.platform_role_assignment
    ADD CONSTRAINT platform_role_assignment_user_id_e2307df7_fk_app_user_id FOREIGN KEY (user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.platform_role_label
    ADD CONSTRAINT platform_role_label_vocabulary_id_61908eab_fk_platform_role_id FOREIGN KEY (vocabulary_id) REFERENCES public.platform_role(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.problem_report
    ADD CONSTRAINT problem_report_closed_by_id_58da2a3e_fk_app_user_id FOREIGN KEY (closed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.problem_report
    ADD CONSTRAINT problem_report_language_id_0f664a43_fk_language_key FOREIGN KEY (language_id) REFERENCES public.language(key) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.problem_report
    ADD CONSTRAINT problem_report_reporter_id_d5afc666_fk_app_user_id FOREIGN KEY (reporter_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.proposal_batch_row
    ADD CONSTRAINT proposal_batch_row_decided_by_id_749f8fe5_fk_app_user_id FOREIGN KEY (decided_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.proposal_batch_row
    ADD CONSTRAINT proposal_batch_row_proposal_id_9a9d48da_fk_proposal_id FOREIGN KEY (proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.proposal_batch_row
    ADD CONSTRAINT proposal_batch_row_rejection_reason_id_ab0b0f5c_fk_rejection FOREIGN KEY (rejection_reason_id) REFERENCES public.rejection_reason(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.proposal
    ADD CONSTRAINT proposal_corrected_by_id_43a141fe_fk_app_user_id FOREIGN KEY (corrected_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.proposal
    ADD CONSTRAINT proposal_proposed_by_agent_id_62daab29_fk_agent_id FOREIGN KEY (proposed_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.proposal
    ADD CONSTRAINT proposal_proposed_by_user_id_816009f8_fk_app_user_id FOREIGN KEY (proposed_by_user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.proposal
    ADD CONSTRAINT proposal_reviewed_by_agent_id_4f8dd6a9_fk_agent_id FOREIGN KEY (reviewed_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.proposal
    ADD CONSTRAINT proposal_reviewed_by_id_65814c56_fk_app_user_id FOREIGN KEY (reviewed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision
    ADD CONSTRAINT provision_instrument_id_24b126ac_fk_instrument_id FOREIGN KEY (instrument_id) REFERENCES public.instrument(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision_kind
    ADD CONSTRAINT provision_kind_applied_by_proposal_id_33f61302_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision
    ADD CONSTRAINT provision_kind_id_93249930_fk_provision_kind_id FOREIGN KEY (kind_id) REFERENCES public.provision_kind(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision_kind
    ADD CONSTRAINT provision_kind_jurisdiction_id_9bf19856_fk_jurisdiction_id FOREIGN KEY (jurisdiction_id) REFERENCES public.jurisdiction(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision_kind_label
    ADD CONSTRAINT provision_kind_label_vocabulary_id_183948dd_fk_provision FOREIGN KEY (vocabulary_id) REFERENCES public.provision_kind(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision_kind
    ADD CONSTRAINT provision_kind_verified_by_agent_id_fb2208b4_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision
    ADD CONSTRAINT provision_parent_id_f495156e_fk_provision_id FOREIGN KEY (parent_id) REFERENCES public.provision(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision_text
    ADD CONSTRAINT provision_text_language_id_4cbb0da4_fk_language_key FOREIGN KEY (language_id) REFERENCES public.language(key) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision_text
    ADD CONSTRAINT provision_text_version_id_dcbd7d99_fk_provision_version_id FOREIGN KEY (version_id) REFERENCES public.provision_version(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision_version
    ADD CONSTRAINT provision_version_applied_by_proposal__a4aa85b3_fk_proposal_ FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.provision_version
    ADD CONSTRAINT provision_version_provision_id_49e7763f_fk_provision_id FOREIGN KEY (provision_id) REFERENCES public.provision(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.recurring_duty
    ADD CONSTRAINT recurring_duty_applied_by_proposal_id_3b184f7f_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.recurring_duty
    ADD CONSTRAINT recurring_duty_approved_by_id_a20fffc5_fk_app_user_id FOREIGN KEY (approved_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.recurring_duty
    ADD CONSTRAINT recurring_duty_created_by_agent_id_4d020309_fk_agent_id FOREIGN KEY (created_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.recurring_duty
    ADD CONSTRAINT recurring_duty_obligation_id_feaa14ce_fk_obligation_id FOREIGN KEY (obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.recurring_duty
    ADD CONSTRAINT recurring_duty_recipient_authority_id_443280fe_fk_authority_id FOREIGN KEY (recipient_authority_id) REFERENCES public.authority(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.recurring_duty
    ADD CONSTRAINT recurring_duty_verified_by_agent_id_94f1be55_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.register_entry
    ADD CONSTRAINT register_entry_authority_id_291b8ee7_fk_authority_id FOREIGN KEY (authority_id) REFERENCES public.authority(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.register_entry
    ADD CONSTRAINT register_entry_org_unit_id_41756793_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.register_lookup
    ADD CONSTRAINT register_lookup_requested_by_id_75e363bd_fk_app_user_id FOREIGN KEY (requested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.register_lookup
    ADD CONSTRAINT register_lookup_requested_by_id_same_tenant FOREIGN KEY (requested_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_agent_run_id_d5bc6fd5_fk_agent_run_id FOREIGN KEY (agent_run_id) REFERENCES public.agent_run(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_authority_id_b43ca910_fk_authority_id FOREIGN KEY (authority_id) REFERENCES public.authority(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_change_type_confirme_c49b1c6c_fk_agent_id FOREIGN KEY (change_type_confirmed_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_change_type_confirme_e492022d_fk_app_user_ FOREIGN KEY (change_type_confirmed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_change_type_id_dae12388_fk_change_type_id FOREIGN KEY (change_type_id) REFERENCES public.change_type(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_change_type_suggeste_b4ad03c2_fk_app_user_ FOREIGN KEY (change_type_suggested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_change_type_suggeste_d8cbc0c1_fk_agent_id FOREIGN KEY (change_type_suggested_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_suggested_urgency_id_b204d8ce_fk_urgency_id FOREIGN KEY (suggested_urgency_id) REFERENCES public.urgency(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.regulatory_change
    ADD CONSTRAINT regulatory_change_superseded_by_id_c383defa_fk_regulator FOREIGN KEY (superseded_by_id) REFERENCES public.regulatory_change(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.rejection_reason
    ADD CONSTRAINT rejection_reason_applied_by_proposal_id_655de8d4_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.rejection_reason_label
    ADD CONSTRAINT rejection_reason_lab_vocabulary_id_7f03f5ea_fk_rejection FOREIGN KEY (vocabulary_id) REFERENCES public.rejection_reason(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.rejection_reason
    ADD CONSTRAINT rejection_reason_verified_by_agent_id_32d6f519_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.relation_type
    ADD CONSTRAINT relation_type_applied_by_proposal_id_8824d1bd_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.relation_type_label
    ADD CONSTRAINT relation_type_label_vocabulary_id_b6dd62fc_fk_relation_type_id FOREIGN KEY (vocabulary_id) REFERENCES public.relation_type(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.relation_type
    ADD CONSTRAINT relation_type_verified_by_agent_id_2643f9be_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.research_request
    ADD CONSTRAINT research_request_requested_by_id_8a9069c2_fk_app_user_id FOREIGN KEY (requested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.research_request
    ADD CONSTRAINT research_request_scope_item_id_44594bdc_fk_scope_item_id FOREIGN KEY (scope_item_id) REFERENCES public.scope_item(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.research_request
    ADD CONSTRAINT research_request_source_id_71d43e19_fk_source_id FOREIGN KEY (source_id) REFERENCES public.source(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.research_request
    ADD CONSTRAINT research_request_tenant_agent_id_17ddd216_fk_tenant_agent_id FOREIGN KEY (tenant_agent_id) REFERENCES public.tenant_agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.risk_acceptance_reason_label
    ADD CONSTRAINT risk_acceptance_reas_vocabulary_id_4e112ac3_fk_risk_acce FOREIGN KEY (vocabulary_id) REFERENCES public.risk_acceptance_reason(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.risk_rating_label
    ADD CONSTRAINT risk_rating_label_vocabulary_id_298328c3_fk_risk_rating_id FOREIGN KEY (vocabulary_id) REFERENCES public.risk_rating(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.scope_item
    ADD CONSTRAINT scope_item_jurisdiction_id_5cec0a37_fk_jurisdiction_id FOREIGN KEY (jurisdiction_id) REFERENCES public.jurisdiction(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.scope_item
    ADD CONSTRAINT scope_item_regime_term_id_15507577_fk_taxonomy_term_id FOREIGN KEY (regime_term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.search_chunk
    ADD CONSTRAINT search_chunk_lang_bb93edac_fk_language_key FOREIGN KEY (lang) REFERENCES public.language(key) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.security_policy
    ADD CONSTRAINT security_policy_updated_by_id_8e50e467_fk_app_user_id FOREIGN KEY (updated_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.security_policy
    ADD CONSTRAINT security_policy_updated_by_id_same_tenant FOREIGN KEY (updated_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.soa_unit
    ADD CONSTRAINT soa_unit_applicability_decided_by_id_d88e57ab_fk_app_user_id FOREIGN KEY (applicability_decided_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.soa_unit
    ADD CONSTRAINT soa_unit_applicability_decided_by_id_same_tenant FOREIGN KEY (applicability_decided_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.soa_unit
    ADD CONSTRAINT soa_unit_compliance_status_id_2d9b7ab8_fk_compliance_status_id FOREIGN KEY (compliance_status_id) REFERENCES public.compliance_status(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.soa_unit
    ADD CONSTRAINT soa_unit_removed_by_id_6c926c80_fk_app_user_id FOREIGN KEY (removed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.soa_unit
    ADD CONSTRAINT soa_unit_removed_by_id_same_tenant FOREIGN KEY (removed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.soa_unit
    ADD CONSTRAINT soa_unit_scope_id_7445747d_fk_tenant_obligation_scope_id FOREIGN KEY (scope_id) REFERENCES public.tenant_obligation_scope(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.source
    ADD CONSTRAINT source_authority_id_b5f9aba9_fk_authority_id FOREIGN KEY (authority_id) REFERENCES public.authority(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.source_check
    ADD CONSTRAINT source_check_agent_run_id_104fa0a7_fk_agent_run_id FOREIGN KEY (agent_run_id) REFERENCES public.agent_run(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.source_check
    ADD CONSTRAINT source_check_source_id_d95eb4a7_fk_source_id FOREIGN KEY (source_id) REFERENCES public.source(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.source_kind
    ADD CONSTRAINT source_kind_applied_by_proposal_id_c68ab02a_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.source
    ADD CONSTRAINT source_kind_id_12698d87_fk_source_kind_id FOREIGN KEY (kind_id) REFERENCES public.source_kind(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.source_kind_label
    ADD CONSTRAINT source_kind_label_vocabulary_id_87c54908_fk_source_kind_id FOREIGN KEY (vocabulary_id) REFERENCES public.source_kind(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.source_kind
    ADD CONSTRAINT source_kind_verified_by_agent_id_7624bb8f_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tagging
    ADD CONSTRAINT tagging_tag_id_d0445a7b_fk_tenant_tag_id FOREIGN KEY (tag_id) REFERENCES public.tenant_tag(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.taxonomy_term
    ADD CONSTRAINT taxonomy_term_applied_by_proposal_id_ea0765a9_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.taxonomy_term
    ADD CONSTRAINT taxonomy_term_dimension_id_478bea1a_fk_term_dimension_id FOREIGN KEY (dimension_id) REFERENCES public.term_dimension(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.taxonomy_term
    ADD CONSTRAINT taxonomy_term_jurisdiction_id_4069c9bf_fk_jurisdiction_id FOREIGN KEY (jurisdiction_id) REFERENCES public.jurisdiction(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.taxonomy_term_label
    ADD CONSTRAINT taxonomy_term_label_term_id_17c5cee7_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.taxonomy_term
    ADD CONSTRAINT taxonomy_term_parent_id_c07ae767_fk_taxonomy_term_id FOREIGN KEY (parent_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.taxonomy_term
    ADD CONSTRAINT taxonomy_term_verified_by_agent_id_4835349c_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.team_label
    ADD CONSTRAINT team_label_vocabulary_id_edd7f386_fk_team_id FOREIGN KEY (vocabulary_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.team_member
    ADD CONSTRAINT team_member_team_id_26812b86_fk_team_id FOREIGN KEY (team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.team_member
    ADD CONSTRAINT team_member_user_id_9e3ae43b_fk_app_user_id FOREIGN KEY (user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.team_member
    ADD CONSTRAINT team_member_user_id_same_tenant FOREIGN KEY (user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.team
    ADD CONSTRAINT team_org_unit_id_cece3bb9_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_agent
    ADD CONSTRAINT tenant_agent_agent_id_44935829_fk_agent_id FOREIGN KEY (agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_agent_budget
    ADD CONSTRAINT tenant_agent_budget_updated_by_id_2b6108b3_fk_app_user_id FOREIGN KEY (updated_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_agent
    ADD CONSTRAINT tenant_agent_paused_by_id_74e25639_fk_app_user_id FOREIGN KEY (paused_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_agent
    ADD CONSTRAINT tenant_agent_updated_by_id_ef346c74_fk_app_user_id FOREIGN KEY (updated_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.content_language
    ADD CONSTRAINT tenant_content_language_language_id_f0844329_fk_language_id FOREIGN KEY (language_id) REFERENCES public.language(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.organisation
    ADD CONSTRAINT tenant_default_language_id_f95c42fc_fk_language_id FOREIGN KEY (default_language_id) REFERENCES public.language(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_applicability_decide_851f81c2_fk_app_user_ FOREIGN KEY (applicability_decided_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_applicability_decided_by_id_same_tenant FOREIGN KEY (applicability_decided_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_compliance_contact_id_9a5c4de7_fk_app_user_id FOREIGN KEY (compliance_contact_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_compliance_contact_id_same_tenant FOREIGN KEY (compliance_contact_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_compliance_status_id_a03d70bf_fk_complianc FOREIGN KEY (compliance_status_id) REFERENCES public.compliance_status(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_first_line_owner_id_dc08e92d_fk_app_user_id FOREIGN KEY (first_line_owner_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_first_line_owner_id_same_tenant FOREIGN KEY (first_line_owner_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_obligation_id_238a01f1_fk_obligation_id FOREIGN KEY (obligation_id) REFERENCES public.obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_owner_team_id_024d4b5c_fk_team_id FOREIGN KEY (owner_team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation
    ADD CONSTRAINT tenant_obligation_risk_rating_id_e5872e5f_fk_risk_rating_id FOREIGN KEY (risk_rating_id) REFERENCES public.risk_rating(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_sc_applicability_decide_e603c2c1_fk_app_user_ FOREIGN KEY (applicability_decided_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_sc_compliance_status_id_bb59e6af_fk_complianc FOREIGN KEY (compliance_status_id) REFERENCES public.compliance_status(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_sc_product_id_913c3510_fk_tenant_pr FOREIGN KEY (product_id) REFERENCES public.tenant_product(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_sc_risk_rating_id_4a0cd956_fk_risk_rati FOREIGN KEY (risk_rating_id) REFERENCES public.risk_rating(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_sc_tenant_obligation_id_685b6776_fk_tenant_ob FOREIGN KEY (tenant_obligation_id) REFERENCES public.tenant_obligation(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_scope_applicability_decided_by_id_same_tenant FOREIGN KEY (applicability_decided_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_scope_org_unit_id_92f1b5fd_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_scope_owner_id_9413597d_fk_app_user_id FOREIGN KEY (owner_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_scope_owner_id_same_tenant FOREIGN KEY (owner_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.tenant_obligation_scope
    ADD CONSTRAINT tenant_obligation_scope_owner_team_id_2261c202_fk_team_id FOREIGN KEY (owner_team_id) REFERENCES public.team(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_product
    ADD CONSTRAINT tenant_product_org_unit_id_159c6e80_fk_org_unit_id FOREIGN KEY (org_unit_id) REFERENCES public.org_unit(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_product
    ADD CONSTRAINT tenant_product_owner_user_id_cc810b39_fk_app_user_id FOREIGN KEY (owner_user_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_product
    ADD CONSTRAINT tenant_product_owner_user_id_same_tenant FOREIGN KEY (owner_user_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.tenant_product_term
    ADD CONSTRAINT tenant_product_term_product_id_5d378aeb_fk_tenant_product_id FOREIGN KEY (product_id) REFERENCES public.tenant_product(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_product_term
    ADD CONSTRAINT tenant_product_term_term_id_9aed82ee_fk_taxonomy_term_id FOREIGN KEY (term_id) REFERENCES public.taxonomy_term(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_reach
    ADD CONSTRAINT tenant_reach_changed_by_id_af616704_fk_app_user_id FOREIGN KEY (changed_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_reach
    ADD CONSTRAINT tenant_reach_changed_by_id_same_tenant FOREIGN KEY (changed_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.tenant_reach_request
    ADD CONSTRAINT tenant_reach_request_decided_by_id_81bf4f55_fk_app_user_id FOREIGN KEY (decided_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_reach_request
    ADD CONSTRAINT tenant_reach_request_decided_by_id_same_tenant FOREIGN KEY (decided_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.tenant_reach
    ADD CONSTRAINT tenant_reach_request_id_9c34353d_fk_tenant_reach_request_id FOREIGN KEY (request_id) REFERENCES public.tenant_reach_request(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_reach_request
    ADD CONSTRAINT tenant_reach_request_requested_by_id_31bcde93_fk_app_user_id FOREIGN KEY (requested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_reach_request
    ADD CONSTRAINT tenant_reach_request_requested_by_id_same_tenant FOREIGN KEY (requested_by_id) REFERENCES public.membership(user_id);
ALTER TABLE ONLY public.tenant_role_label
    ADD CONSTRAINT tenant_role_label_vocabulary_id_5e4f6849_fk_tenant_role_id FOREIGN KEY (vocabulary_id) REFERENCES public.tenant_role(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.tenant_tag_label
    ADD CONSTRAINT tenant_tag_label_vocabulary_id_0298648b_fk_tenant_tag_id FOREIGN KEY (vocabulary_id) REFERENCES public.tenant_tag(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.term_dimension
    ADD CONSTRAINT term_dimension_applied_by_proposal_id_ae183b95_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.term_dimension_label
    ADD CONSTRAINT term_dimension_label_vocabulary_id_d3dd1e80_fk_term_dime FOREIGN KEY (vocabulary_id) REFERENCES public.term_dimension(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.term_dimension
    ADD CONSTRAINT term_dimension_verified_by_agent_id_c4c3cb9e_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.urgency
    ADD CONSTRAINT urgency_applied_by_proposal_id_34f884a5_fk_proposal_id FOREIGN KEY (applied_by_proposal_id) REFERENCES public.proposal(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.urgency_label
    ADD CONSTRAINT urgency_label_vocabulary_id_17762b38_fk_urgency_id FOREIGN KEY (vocabulary_id) REFERENCES public.urgency(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.urgency
    ADD CONSTRAINT urgency_verified_by_agent_id_2ed436ff_fk_agent_id FOREIGN KEY (verified_by_agent_id) REFERENCES public.agent(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.verification
    ADD CONSTRAINT verification_verified_by_id_9f93e1ce_fk_app_user_id FOREIGN KEY (verified_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.vocabulary_suggestion
    ADD CONSTRAINT vocabulary_suggestion_suggested_by_id_b0fee2d6_fk_app_user_id FOREIGN KEY (suggested_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.watched_market
    ADD CONSTRAINT watched_market_added_by_id_de1b85b0_fk_app_user_id FOREIGN KEY (added_by_id) REFERENCES public.app_user(id) DEFERRABLE INITIALLY DEFERRED;
ALTER TABLE ONLY public.watched_market
    ADD CONSTRAINT watched_market_jurisdiction_id_490820fb_fk_jurisdiction_id FOREIGN KEY (jurisdiction_id) REFERENCES public.jurisdiction(id) DEFERRABLE INITIALLY DEFERRED;
