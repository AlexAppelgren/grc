#!/usr/bin/env bash
# SEB edition: export the .NET API's OpenAPI document and generate the frontend's types from it.
# Needs PostgreSQL on localhost, as the .NET tests do. Commit backend-dotnet/openapi.json and
# frontend/src/types/api.generated.ts together.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"
export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="${DOTNET_ROOT}:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
(cd backend-dotnet && dotnet build -v q && WRITE_OPENAPI=1 dotnet test --no-build -- --filter-method "*The_committed_OpenAPI_document_matches_the_API")
if [[ ! -d frontend/node_modules ]]; then
    echo "generate-types-seb.sh: frontend/node_modules missing; run 'npm ci' in frontend/ first" >&2
    exit 1
fi
(cd frontend && npx openapi-typescript ../backend-dotnet/openapi.json -o src/types/api.generated.ts)
echo "generate-types-seb.sh: wrote backend-dotnet/openapi.json and frontend/src/types/api.generated.ts"
