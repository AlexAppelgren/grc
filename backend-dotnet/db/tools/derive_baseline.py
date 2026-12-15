"""Derive the single-company baseline schema from the Django schema (ADR 0071).

One-off tool, kept so the derivation can be reviewed and re-run. It copies a database
that `manage.py migrate` and `seed_reference` built (with one organisation row), turns it
into the SEB edition's schema and writes two files:

    db/migrations/0001_baseline.sql        schema, functions, triggers
    db/migrations/0002_reference_data.sql  reference vocabularies and system roles

What it changes, and why (docs/seb/SPEC.md, section 5):
- Every `tenant_id` column goes: there is one organisation. A unique constraint, index or
  foreign key that included it is recreated on its other columns.
- `owner_tenant_id` becomes `private boolean`: a record the bank holds for itself (OWN).
- Row-level security goes with the tenants. The library-door and append-only triggers stay.
- The passkey, invitation, emailed-code, support-access and API-key tables go: Entra ID
  signs people in and workload identities sign machines in (ADR 0072, ADR 0074).
- `tenant` becomes `organisation`, the one row of company settings.

Usage: python derive_baseline.py <source_db> <target_db> <out_dir>   (as a superuser)
"""

from __future__ import annotations

import re
import subprocess
import sys
from pathlib import Path

import psycopg

DROP_TABLES = [
    "django_migrations", "invitation", "invitation_role", "otp_code", "webauthn_credential",
    "auth_challenge", "device_link", "step_up_assertion", "support_access", "api_key",
    "proposal_tenant", "user_session",
]

# Functions rewritten without a tenant argument. The bodies mirror the Django originals.
FUNCTIONS = r"""
DROP FUNCTION IF EXISTS cw_support_access_guard() CASCADE;
DROP FUNCTION IF EXISTS taxonomy_entry_admits(uuid, uuid, uuid[]);
DROP FUNCTION IF EXISTS taxonomy_entry_scope(uuid, uuid);
DROP FUNCTION IF EXISTS taxonomy_in_footprint(uuid, uuid[]);
DROP FUNCTION IF EXISTS taxonomy_footprint_guard(uuid);

CREATE FUNCTION taxonomy_footprint_guard(OUT terms uuid[], OUT dimensions uuid[], OUT allowed uuid[])
 RETURNS record LANGUAGE sql STABLE AS $$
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

CREATE FUNCTION taxonomy_in_footprint(p_terms uuid[]) RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT taxonomy_scope_admits(p_terms, g.terms, g.dimensions, g.allowed)
    FROM taxonomy_footprint_guard() AS g
$$;

CREATE FUNCTION taxonomy_entry_scope(p_entry uuid, OUT narrowed boolean, OUT terms uuid[])
 RETURNS record LANGUAGE sql STABLE AS $$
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

CREATE FUNCTION taxonomy_entry_admits(p_entry uuid, p_terms uuid[]) RETURNS boolean LANGUAGE sql STABLE AS $$
    SELECT taxonomy_in_footprint(p_terms)
        AND NOT (s.narrowed AND cardinality(s.terms) = 0)
        AND taxonomy_scope_admits(p_terms, g.terms, g.dimensions, g.allowed)
    FROM taxonomy_entry_scope(p_entry) AS s, taxonomy_term_map_guard(s.terms) AS g
$$;

CREATE OR REPLACE FUNCTION cw_outbox_guard() RETURNS trigger LANGUAGE plpgsql AS $$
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

CREATE OR REPLACE FUNCTION cw_instrument_level_kind_not_standard_with_provisions() RETURNS trigger
 LANGUAGE plpgsql AS $$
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

CREATE OR REPLACE FUNCTION cw_tenant_agent_fence() RETURNS trigger LANGUAGE plpgsql AS $$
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
"""

# Check constraints that named tenant_id, restated without it.
CHECKS = r"""
ALTER TABLE research_request ADD CONSTRAINT research_request_zone CHECK (
    (kind = 'retag' AND tenant_agent_id IS NULL) OR (kind <> 'retag' AND tenant_agent_id IS NOT NULL));
"""

# The tables this edition adds (sessions, workload principals, feedback) are in 0003.


def run(cur: psycopg.Cursor, sql: str, *args: object) -> list[tuple]:
    cur.execute(sql, args or None)
    return cur.fetchall() if cur.description else []


def main(source: str, target: str, out: Path) -> None:
    admin = psycopg.connect(dbname="postgres", user="postgres", host="localhost", password="postgres-dev-only", autocommit=True)
    admin.execute(f"DROP DATABASE IF EXISTS {target} WITH (FORCE)")
    admin.execute(f"CREATE DATABASE {target} TEMPLATE {source} OWNER cw_migrator")
    with psycopg.connect(dbname=target, user="postgres", host="localhost", password="postgres-dev-only") as conn, conn.cursor() as cur:
        cur.execute("SET session_replication_role = replica")  # data moves below must not fire guards
        for policy, table in run(cur, "SELECT policyname, tablename FROM pg_policies WHERE schemaname = 'public'"):
            cur.execute(f'DROP POLICY "{policy}" ON "{table}"')
        for (table,) in run(cur, "SELECT relname FROM pg_class WHERE relrowsecurity AND relkind = 'r'"):
            cur.execute(f'ALTER TABLE "{table}" NO FORCE ROW LEVEL SECURITY, DISABLE ROW LEVEL SECURITY')
        for table in DROP_TABLES:
            cur.execute(f'DROP TABLE IF EXISTS "{table}" CASCADE')
        cur.execute("ALTER TABLE agent_run DROP CONSTRAINT IF EXISTS agent_run_tenant_agent_run_is_a_tenant_run")
        cur.execute("ALTER TABLE research_request DROP CONSTRAINT IF EXISTS research_request_zone")

        # owner_tenant_id -> private
        for (table,) in run(cur, "SELECT table_name FROM information_schema.columns WHERE table_schema='public' AND column_name='owner_tenant_id'"):
            cur.execute(f'ALTER TABLE "{table}" ADD COLUMN private boolean NOT NULL DEFAULT false')
            cur.execute(f'UPDATE "{table}" SET private = owner_tenant_id IS NOT NULL')
        cur.execute("ALTER TABLE proposal DROP COLUMN IF EXISTS proposed_in_tenant CASCADE")

        # Constraints, indexes and foreign keys that include a tenant column, captured before the drop.
        tenant_cols = ("tenant_id", "owner_tenant_id")
        uniques = run(cur, """
            SELECT c.conrelid::regclass::text, c.conname,
                   array(SELECT a.attname FROM unnest(c.conkey) k JOIN pg_attribute a ON a.attrelid=c.conrelid AND a.attnum=k ORDER BY array_position(c.conkey, k))
            FROM pg_constraint c JOIN pg_namespace n ON n.oid=c.connamespace
            WHERE n.nspname='public' AND c.contype='u'""")
        fks = run(cur, """
            SELECT c.conrelid::regclass::text, c.conname, c.confrelid::regclass::text,
                   array(SELECT a.attname FROM unnest(c.conkey) k JOIN pg_attribute a ON a.attrelid=c.conrelid AND a.attnum=k ORDER BY array_position(c.conkey, k)),
                   array(SELECT a.attname FROM unnest(c.confkey) k JOIN pg_attribute a ON a.attrelid=c.confrelid AND a.attnum=k ORDER BY array_position(c.confkey, k)),
                   pg_get_constraintdef(c.oid)
            FROM pg_constraint c JOIN pg_namespace n ON n.oid=c.connamespace
            WHERE n.nspname='public' AND c.contype='f'""")
        indexes = run(cur, """SELECT tablename, indexname, indexdef FROM pg_indexes WHERE schemaname='public'""")

        for (table,) in run(cur, """SELECT table_name FROM information_schema.columns
                                    WHERE table_schema='public' AND column_name = ANY(%s)""", list(tenant_cols)):
            for col in tenant_cols:
                cur.execute(f'ALTER TABLE "{table}" DROP COLUMN IF EXISTS {col} CASCADE')
        cur.execute("ALTER TABLE tenant RENAME TO organisation")
        cur.execute("ALTER TABLE organisation DROP COLUMN slug, DROP COLUMN status")
        cur.execute("ALTER TABLE tenant_content_language RENAME TO content_language")

        existing = {(t, n) for t, n in run(cur, """SELECT conrelid::regclass::text, conname FROM pg_constraint c
                                                   JOIN pg_namespace n ON n.oid=c.connamespace WHERE n.nspname='public'""")}
        live_tables = {t for (t,) in run(cur, "SELECT tablename FROM pg_tables WHERE schemaname='public'")}
        live_tables |= {"organisation"}
        for table, name, cols in uniques:
            rest = [c for c in cols if c not in tenant_cols]
            if table in live_tables and (table, name) not in existing and rest and rest != ["id"]:
                cur.execute(f'ALTER TABLE "{table}" ADD CONSTRAINT "{name}" UNIQUE ({", ".join(rest)})')
        live_idx = {n for (n,) in run(cur, "SELECT indexname FROM pg_indexes WHERE schemaname='public'")}
        for table, name, definition in indexes:
            if name in live_idx or table not in live_tables or not re.search(r"\b(owner_)?tenant_id\b", definition):
                continue
            m = re.match(r"(CREATE (?:UNIQUE )?INDEX \S+ ON \S+ USING \w+ )\((.*?)\)(.*)$", definition)
            if not m:
                continue
            cols = [c.strip() for c in m.group(2).split(",") if not re.fullmatch(r"(owner_)?tenant_id", c.strip())]
            where = m.group(3)
            if not cols or re.search(r"\btenant_id\b", where):
                continue
            cur.execute(f"{m.group(1)}({', '.join(cols)}){where}")
        existing = {(t, n) for t, n in run(cur, """SELECT conrelid::regclass::text, conname FROM pg_constraint c
                                                   JOIN pg_namespace n ON n.oid=c.connamespace WHERE n.nspname='public'""")}
        # A composite (tenant_id, x) key that only proved "same tenant" is redundant once a
        # plain foreign key on x to the same table exists; it is not recreated.
        plain = {(t, tuple(c), r) for t, _, r, c, _, _ in fks if not set(c) & set(tenant_cols)}
        for table, name, ref, cols, refcols, definition in fks:
            if ref in ("tenant",) or table not in live_tables or ref not in live_tables or (table, name) in existing:
                continue
            pairs = [(c, r) for c, r in zip(cols, refcols) if c not in tenant_cols]
            if not pairs or (table, tuple(c for c, _ in pairs), ref) in plain:
                continue
            plain.add((table, tuple(c for c, _ in pairs), ref))
            tail = definition.split(")", 2)[-1]  # ON DELETE ... DEFERRABLE ...
            tail = re.sub(r"^\s*REFERENCES\s+\S+\s*\([^)]*\)", "", tail)
            cur.execute(
                f'ALTER TABLE "{table}" ADD CONSTRAINT "{name}" FOREIGN KEY ({", ".join(c for c, _ in pairs)}) '
                f'REFERENCES "{ref}" ({", ".join(r for _, r in pairs)}){tail}'
            )
        cur.execute(FUNCTIONS)
        cur.execute(CHECKS)
        cur.execute("DELETE FROM audit_event; DELETE FROM outbox_event")  # seed history is not carried over
        conn.commit()

    out.mkdir(parents=True, exist_ok=True)
    dump = ["pg_dump", "-h", "localhost", "-U", "postgres", "-d", target, "--no-owner", "--no-privileges",
            "--no-comments"]
    schema = subprocess.run([*dump, "--schema-only"], check=True, capture_output=True, text=True).stdout
    schema = "\n".join(l for l in schema.splitlines() if not l.startswith(("SET ", "SELECT pg_catalog.set_config", "\\restrict", "\\unrestrict", "--")) and l.strip() != "")
    schema = re.sub(r"CREATE EXTENSION IF NOT EXISTS (\w+) WITH SCHEMA public;", r"CREATE EXTENSION IF NOT EXISTS \1;", schema)
    (out / "0001_baseline.sql").write_text(
        "-- Baseline schema of the SEB edition, derived from the Django schema by\n"
        "-- db/tools/derive_baseline.py (ADR 0071). Review changes here, never in the tool output alone.\n"
        "SET check_function_bodies = false;\n" + schema + "\n")
    data = subprocess.run([*dump, "--data-only", "--inserts",
                           "--exclude-table=audit_event", "--exclude-table=outbox_event", "--exclude-table=organisation"],
                          check=True, capture_output=True, text=True).stdout
    data = "\n".join(l for l in data.splitlines() if l.startswith(("INSERT ", "SELECT pg_catalog.setval")))
    (out / "0002_reference_data.sql").write_text(
        "-- Reference vocabularies, system roles and agent definitions, as seed_reference wrote them.\n"
        "-- The library-door triggers admit these rows through the seed door (ADR 0058).\n"
        "SELECT set_config('cw.library_door', 'seed', true);\n" + data + "\n")


if __name__ == "__main__":
    main(sys.argv[1], sys.argv[2], Path(sys.argv[3]))
