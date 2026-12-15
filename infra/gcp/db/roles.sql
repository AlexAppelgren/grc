-- One-time role setup on Cloud SQL, the deployed counterpart of infra/db/init.sql
-- (README.md step 4). Run once, after `terraform apply`, as the built-in `postgres` user
-- (a member of cloudsqlsuperuser: CREATEROLE, CREATEDB, LOGIN, never SUPERUSER), with psql
-- from a machine inside the VPC. The connection checks the server against the instance's
-- own certificate authority (sslmode=verify-ca), so the postgres password and the
-- migrator's are sent to this instance and to nothing that stands in its place:
--
--   gcloud sql instances describe <instance> --format="value(serverCaCert.cert)" > server-ca.pem
--   psql "host=<database_private_ip> dbname=compliance_watch user=postgres sslmode=verify-ca sslrootcert=server-ca.pem" \
--     -v ON_ERROR_STOP=1 \
--     -v migrator_password="$MIGRATOR_PASSWORD" \
--     -v api_user='cw-api@<project>.iam' -v worker_user='cw-worker@<project>.iam' \
--     -f infra/gcp/db/roles.sql
--
-- What it makes true, as init.sql does locally (CLAUDE.md section 5, playbook 14):
--   cw_migrator owns the schema and runs the migrations. Created here by psql, so it is NOT a
--     member of cloudsqlsuperuser and has no CREATEROLE or CREATEDB (a user created through
--     the Cloud SQL API or Terraform would be). Its login name must be exactly cw_migrator:
--     the schema's maintenance and library-door triggers recognise the migrator by
--     session_user, which an IAM user's login name can never equal.
--   cw_app owns nothing, is not a superuser and cannot BYPASSRLS. It cannot log in: the
--     API's and the worker's IAM database users (Terraform creates them) are its members and
--     inherit the table privileges the migrations grant to it. The app refuses to boot on a
--     role that owns a table or can bypass row-level security (DbRoleGuard).
-- The extensions are created here because only cloudsqlsuperuser may; the migrations' own
-- CREATE EXTENSION IF NOT EXISTS then finds them in place.

\set ON_ERROR_STOP on

CREATE ROLE cw_migrator LOGIN PASSWORD :'migrator_password' NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;
CREATE ROLE cw_app NOLOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE;

GRANT ALL ON DATABASE compliance_watch TO cw_migrator;

CREATE EXTENSION IF NOT EXISTS vector;
CREATE EXTENSION IF NOT EXISTS citext;
CREATE EXTENSION IF NOT EXISTS pg_trgm;
-- pgAudit: Terraform turns the flag on (cloudsql.enable_pgaudit) and sets which statement
-- classes are recorded (pgaudit.log); Cloud SQL wants the extension created by hand.
CREATE EXTENSION IF NOT EXISTS pgaudit;

-- The migrations run as cw_migrator and create every table, so cw_migrator owns them.
-- postgres needs to be able to act as cw_migrator to hand it the schema; it gives that back
-- straight after.
GRANT cw_migrator TO postgres;
ALTER SCHEMA public OWNER TO cw_migrator;
GRANT USAGE ON SCHEMA public TO cw_app;
REVOKE cw_migrator FROM postgres;

GRANT cw_app TO :"api_user";
GRANT cw_app TO :"worker_user";

-- The proof the app depends on: no login that runs the app can bypass row-level security,
-- and neither IAM user can act as the migrator.
SELECT r.rolname,
       r.rolsuper OR r.rolbypassrls AS can_bypass,
       pg_has_role(r.rolname, 'cw_migrator', 'MEMBER') AS acts_as_migrator
FROM pg_roles r
WHERE r.rolname IN ('cw_app', :'api_user', :'worker_user');
