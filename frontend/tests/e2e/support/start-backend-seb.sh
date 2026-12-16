#!/usr/bin/env bash
# Boots the backend for E2E (CLAUDE.md section 11, docs/seb/SPEC.md section 12 step 4):
# Playwright's webServer runs it for every journey (playwright.config.ts) and waits for
# /health/ on E2E_BACKEND_PORT.
#
#   1. Builds the .NET API (one image: api, worker, migrate, seed-e2e) in Release.
#   2. Drops and recreates the throwaway database as cw_migrator (roles from infra/db/init.sql)
#      and applies backend-dotnet/db/migrations with `migrate`, which proves they apply from zero.
#   3. Seeds it with `seed-e2e` as cw_migrator (backend-dotnet/src/ComplianceWatch.Api/Seed/).
#   4. Starts the test identity provider that plays Entra ID: navikt's mock-oauth2-server in
#      Docker, pinned by digest, with its interactive login page, where support/entra.ts
#      types each person's claims. It listens on 127.0.0.1, a different site from the app on
#      localhost, so the sign-in and step-up return cross-site, as Entra ID's do.
#   5. Builds the search index from the seeded library with `reindex-library`, as cw_app.
#   6. Starts the worker and the API as cw_app with E2E_MODE and the mock adapters. The API
#      trusts the test provider through ENTRA_AUTHORITY, which the API refuses without
#      E2E_MODE and in production. The API starts only once the worker has embedded every
#      chunk, so no search journey races the worker for a vector.
#
# The identity provider and the worker stop with this script (trap below).
set -euo pipefail

HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$HERE/../../../.." && pwd)"
DOTNET_PROJECT="$ROOT/backend-dotnet/src/ComplianceWatch.Api"
PORT="${E2E_BACKEND_PORT:-8000}"
IDP_PORT="${E2E_IDP_PORT:-$((PORT + 1))}"
WORKER_PORT="$((PORT + 2))"
E2E_DB="${E2E_DATABASE_NAME:-compliance_watch_e2e}"
# mock-oauth2-server 8.1.0, the newest release on 2026-12-15 (ghcr.io/navikt/mock-oauth2-server).
IDP_IMAGE="ghcr.io/navikt/mock-oauth2-server:8.1.0@sha256:67da92438a93d4a79d5b7104c3bca6c150a12c21d8f5de154269bec741a2d531"
IDP_CONTAINER="cw-e2e-idp-$IDP_PORT"

if [ -x "$HOME/.dotnet/dotnet" ]; then
  export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
  DOTNET="$HOME/.dotnet/dotnet"
else
  DOTNET="$(command -v dotnet || true)"
fi
if [ -z "$DOTNET" ]; then
  echo "start-backend-seb: no .NET SDK (dotnet) on PATH or in ~/.dotnet. Install the SDK named in backend-dotnet/global.json." >&2
  exit 1
fi
for tool in docker psql curl; do
  if ! command -v "$tool" >/dev/null 2>&1; then
    echo "start-backend-seb: '$tool' is missing; the SEB stack needs it." >&2
    exit 1
  fi
done
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# Same defaults as backend-dotnet's tests (infra/db/init.sql).
APP_URL="${DATABASE_URL:-postgres://cw_app:cw-app-dev-only@localhost:5432/compliance_watch}"
MIGRATOR_URL="${MIGRATOR_DATABASE_URL:-postgres://cw_migrator:cw-migrator-dev-only@localhost:5432/compliance_watch}"
APP_E2E_URL="${APP_URL%/*}/$E2E_DB"
MIGRATOR_E2E_URL="${MIGRATOR_URL%/*}/$E2E_DB"

OUT="${TMPDIR:-/tmp}/cw-seb-e2e-$PORT"
mkdir -p "$OUT"
WORKER_LOG="${E2E_WORKER_LOG:-$ROOT/frontend/test-results/e2e-worker.log}"
LOGS="$(dirname "$WORKER_LOG")"
mkdir -p "$LOGS"

echo "start-backend-seb: building the .NET API"
"$DOTNET" build "$DOTNET_PROJECT" -c Release -v q -nologo -o "$OUT/api" >"$LOGS/seb-build.log" 2>&1 || {
  cat "$LOGS/seb-build.log" >&2
  exit 1
}
API_DLL="$OUT/api/ComplianceWatch.Api.dll"

echo "start-backend-seb: recreating $E2E_DB (as cw_migrator)"
psql "${MIGRATOR_URL%/*}/postgres" -v ON_ERROR_STOP=1 -q \
  -c "DROP DATABASE IF EXISTS $E2E_DB WITH (FORCE)" \
  -c "CREATE DATABASE $E2E_DB OWNER cw_migrator"

export CW_ENVIRONMENT=test
# Warnings and errors only: the request and SQL lines would bury Playwright's own output.
export Logging__LogLevel__Default=Warning
export E2E_MODE=1
export MOCK_ADAPTERS=1
export DATABASE_URL="$APP_E2E_URL"
export MIGRATOR_DATABASE_URL="$MIGRATOR_E2E_URL"
export APP_BASE_URL="${APP_BASE_URL:-http://localhost:3000}"
export LOCAL_STORAGE_PATH="$OUT/files"
mkdir -p "$LOCAL_STORAGE_PATH"

# The agent definitions the API publishes from and reads (AGENT_DEFINITIONS_DIR): the build output
# carries none, because only the image copies backend/agents. The journeys' copy marks every
# version of the watch sweeper active, so publishing one keeps it running (AGT-S4, AGT-S13), and
# adds five fixture versions after the shipped ones, one for each time AGT-S4 publishes on a
# stack that is reused.
export AGENT_DEFINITIONS_DIR="$OUT/agents"
rm -rf "$AGENT_DEFINITIONS_DIR"
cp -R "$ROOT/backend/agents" "$AGENT_DEFINITIONS_DIR"
SWEEPER="$AGENT_DEFINITIONS_DIR/watch-sweeper"
SWEEPER_LAST="$(ls -d "$SWEEPER"/v* | sed 's|.*/v||' | sort -n | tail -1)"
for n in $(seq $((SWEEPER_LAST + 1)) $((SWEEPER_LAST + 5))); do
  cp -R "$SWEEPER/v$SWEEPER_LAST" "$SWEEPER/v$n"
  sed -E "s/^version:[[:space:]]+$SWEEPER_LAST([[:space:]]|\$)/version: $n\\1/" "$SWEEPER/v$SWEEPER_LAST/definition.yaml" >"$SWEEPER/v$n/definition.yaml"
done
for file in "$SWEEPER"/v*/definition.yaml; do
  sed -E 's/^status:[[:space:]]+draft/status: active/' "$file" >"$file.tmp" && mv "$file.tmp" "$file"
done

echo "start-backend-seb: migrating from zero (as cw_migrator)"
"$DOTNET" "$API_DLL" migrate

# The seed and the journeys anchor to the organisation's local day; the seed refuses a run of
# E2E_RUN_MINUTES that would cross local midnight.
echo "start-backend-seb: seeding seed-e2e (as cw_migrator)"
"$DOTNET" "$API_DLL" seed-e2e --run-minutes "${E2E_RUN_MINUTES:-30}"

# Entra ID as the API sees it: the journeys' tenant and step-up context (support/entra-tenant.ts,
# handed over by playwright.config.ts), any client id and secret (the test provider accepts
# every client), and the provider's issuer in place of Entra ID's.
export ENTRA_TENANT_ID="${E2E_ENTRA_TENANT_ID:?set by playwright.config.ts from support/entra-tenant.ts}"
export STEP_UP_AUTH_CONTEXT="${E2E_STEP_UP_AUTH_CONTEXT:?set by playwright.config.ts from support/entra-tenant.ts}"

# A machine calls as Entra ID lets an application call (SPEC 4.2): the client credentials grant
# gives a token for the API's audience whose `azp` is the calling application's id, which is
# what an agent identity is registered under (support/machine.ts). The provider adds `azp` only
# to a person's sign-in, so one request mapping adds it to an application's token (its README,
# "Request mappings via JSON_CONFIG", fetched 2026-12-15). A person's sign-in matches no mapping.
export ENTRA_API_AUDIENCE="api://compliance-watch-e2e"
IDP_CONFIG='{"interactiveLogin":true,"tokenCallbacks":[{"issuerId":"'"$ENTRA_TENANT_ID"'","requestMappings":[{"requestParam":"grant_type","match":"client_credentials","claims":{"azp":"${clientId}","aud":["'"$ENTRA_API_AUDIENCE"'"]}}]}]}'

echo "start-backend-seb: starting the test identity provider on 127.0.0.1:$IDP_PORT"
docker rm -f "$IDP_CONTAINER" >/dev/null 2>&1 || true
# The issuer is taken from the Host of each request, so the container listens on the same
# port number inside and out, and every caller (browser and API) uses 127.0.0.1.
docker run -d --rm --name "$IDP_CONTAINER" \
  -p "127.0.0.1:$IDP_PORT:$IDP_PORT" \
  -e "SERVER_PORT=$IDP_PORT" \
  -e "LOG_LEVEL=WARN" \
  -e "JSON_CONFIG=$IDP_CONFIG" \
  "$IDP_IMAGE" >/dev/null

WORKER_PID=""
cleanup() {
  [ -n "$WORKER_PID" ] && kill "$WORKER_PID" 2>/dev/null || true
  docker rm -f "$IDP_CONTAINER" >/dev/null 2>&1 || true
}
trap cleanup EXIT INT TERM

# The issuer path is the tenant id, as in Entra ID's own issuer (/<tenant id>/v2.0): the test
# provider writes its issuer path into every token's tid claim, over the claims typed on its page.
IDP_URL="http://127.0.0.1:$IDP_PORT/$ENTRA_TENANT_ID"
for _ in $(seq 1 60); do
  if curl -fsS "$IDP_URL/.well-known/openid-configuration" >/dev/null 2>&1; then break; fi
  sleep 1
done
curl -fsS "$IDP_URL/.well-known/openid-configuration" >/dev/null || {
  echo "start-backend-seb: the identity provider did not answer at $IDP_URL" >&2
  docker logs "$IDP_CONTAINER" >&2 || true
  exit 1
}

export ENTRA_CLIENT_ID="compliance-watch-e2e"
export ENTRA_CLIENT_SECRET="e2e-only-not-a-secret"
export ENTRA_AUTHORITY="$IDP_URL"

# The seed writes the library and no index. The rebuild leaves one event for the worker, which
# fills the vectors.
echo "start-backend-seb: building the search index (as cw_app)"
"$DOTNET" "$API_DLL" reindex-library

# The worker delivers the outbox and runs the schedules, as on a deploy. Its output goes to a
# file: a background child holding Playwright's stdout pipe open can hang the run.
echo "start-backend-seb: starting the worker (log: $WORKER_LOG)"
ASPNETCORE_URLS="http://127.0.0.1:$WORKER_PORT" "$DOTNET" "$API_DLL" worker >"$WORKER_LOG" 2>&1 </dev/null &
WORKER_PID=$!

echo "start-backend-seb: waiting for the worker to embed the search index"
owed=""
for _ in $(seq 1 60); do
  owed="$(psql "$MIGRATOR_E2E_URL" -v ON_ERROR_STOP=1 -Atc "SELECT count(*) FROM search_chunk WHERE embedding IS NULL AND NOT private")"
  if [ "$owed" = "0" ]; then break; fi
  sleep 1
done
if [ "$owed" != "0" ]; then
  echo "start-backend-seb: $owed search chunks are still without a vector after 60 s (see $WORKER_LOG)" >&2
  exit 1
fi

echo "start-backend-seb: serving on 127.0.0.1:$PORT (as cw_app)"
ASPNETCORE_URLS="http://127.0.0.1:$PORT" "$DOTNET" "$API_DLL" api
