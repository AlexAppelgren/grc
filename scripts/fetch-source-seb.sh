#!/usr/bin/env bash
# What the source gateway hands an agent for one address (ADR 0077), on a developer's machine:
#
#   bash scripts/fetch-source-seb.sh https://www.fi.se/en/ [--summary]
#
# It runs `ComplianceWatch.Api fetch-source`, the worker's own fetcher: no agent, no model, no
# database, nothing stored. The answer is one JSON document on stdout with the names of
# GET /source-fetches/{fetchId}; the exit code is 0 when an answer came back, 1 when the fetch was
# refused or failed (see "reasonCode"), 2 for a usage error.
#
# Two settings decide what it may reach, as in the worker:
#   EGRESS_PROXY_URL     the proxy the fetch leaves through. Unset, HTTPS_PROXY is used. With
#                        neither, nothing is fetched (egress_not_configured): there is no direct path.
#   FETCH_ALLOWED_HOSTS  the comma-separated allowlist. Unset, only the host of the address asked
#                        for is allowed, so a redirect to another host shows as refused.
set -euo pipefail
cd "$(dirname "$0")/.."

export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
export CW_ENVIRONMENT="${CW_ENVIRONMENT:-local}"
# The command opens no database connection; the settings still need the two addresses to load.
export DATABASE_URL="${DATABASE_URL:-postgres://cw_app:cw-app-dev-only@localhost:5432/compliance_watch}"
export MIGRATOR_DATABASE_URL="${MIGRATOR_DATABASE_URL:-postgres://cw_migrator:cw-migrator-dev-only@localhost:5432/compliance_watch}"
export EGRESS_PROXY_URL="${EGRESS_PROXY_URL:-${HTTPS_PROXY:-${https_proxy:-}}}"

if [ -z "${FETCH_ALLOWED_HOSTS:-}" ]; then
  for arg in "$@"; do
    case "$arg" in
      https://*) host="${arg#https://}"; host="${host%%[/?#]*}"; host="${host##*@}"; host="${host%%:*}"
                 export FETCH_ALLOWED_HOSTS="$(printf '%s' "$host" | tr '[:upper:]' '[:lower:]')"
                 echo "FETCH_ALLOWED_HOSTS is not set: allowing only $FETCH_ALLOWED_HOSTS for this fetch" >&2 ;;
    esac
  done
fi

project=backend-dotnet/src/ComplianceWatch.Api
dotnet build "$project" -v q --nologo >/dev/null || { echo "the build failed: run 'dotnet build' in backend-dotnet to see why" >&2; exit 2; }
exec dotnet "$project/bin/Debug/net11.0/ComplianceWatch.Api.dll" fetch-source "$@"
