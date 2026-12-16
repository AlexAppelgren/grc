#!/usr/bin/env bash
# Pre-push gates for the SEB edition (CLAUDE.md section 0): runs locally what
# .github/workflows/dotnet.yml runs, with the same tools, versions and flags, so a green
# run here predicts a green run there. scripts/prepush.sh does the same for the Django
# edition; the two share scripts/lib/scan-tools.sh (pins, downloader, snapshot, gate()).
#
#   bash scripts/prepush-seb.sh         secrets, the .NET build and suite, the dependency
#                                       audits, the requirements coverage, Terraform, the
#                                       infrastructure scan, the agents, the frontend gates
#   bash scripts/prepush-seb.sh --all   also both image builds, the API image started and
#                                       asked /live/ and /health/, Trivy on the images that
#                                       run, CodeQL (C# and the agents' Python) and the @seb
#                                       journeys on the real stack
#
# Needs: PostgreSQL 16 with pgvector on localhost (infra/db/init.sql), the .NET SDK of
# backend-dotnet/global.json, Python 3.12, Node 22 with `npm ci` done in frontend/.
# Scanners and Terraform download once into <main checkout>/.tools/ and are verified
# against their published SHA-256. Stops at the first failing gate and prints the command
# that reproduces it. Commands are copied from dotnet.yml: change them there and here together.
set -euo pipefail

me=prepush-seb
die() { echo "$me: $*" >&2; exit 2; }
root="$(git rev-parse --show-toplevel)"
cd "$root"
main="$(git worktree list --porcelain | awk '/^worktree /{print substr($0,10); exit}')"
TOOLS="$(cd "$main" && pwd)/.tools"
all=0
case "${1:-}" in --all) all=1 ;; "") ;; *) die "usage: bash scripts/prepush-seb.sh [--all]" ;; esac

pinned() { grep -qF "$2" "$1" || die "$1 no longer pins '$2'; update the matching pin in scripts/lib/scan-tools.sh"; }
pinned .github/workflows/dotnet.yml "terraform_version: 1.17.3"
pinned infra/gcp/versions.tf 'required_version = "1.17.3"'
pinned .github/workflows/dotnet.yml "trivy_0.70.0_Linux-64bit.tar.gz"
pinned .github/workflows/dotnet.yml "TRIVY_SHA256: 8b4376d5d6befe5c24d503f10ff136d9e0c49f9127a4279fd110b727929a5aa9"
pinned .github/workflows/dotnet.yml "google/osv-scanner-action/osv-scanner-action@a345acffa64b0eaede81a3d9aae6141214d9c8fc"
pinned .github/workflows/dotnet.yml "codeql-bundle-v2.27.1/codeql-bundle-linux64.tar.gz"
pinned .github/workflows/dotnet.yml "BUNDLE_SHA256: 1d380f79896ededc654c7b21fafb3360136f1aeb678ad4df4df9af3910c6b815"

. scripts/lib/scan-tools.sh

export DOTNET_ROOT="${DOTNET_ROOT:-$HOME/.dotnet}"
export PATH="$DOTNET_ROOT:$PATH" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

# --- Secrets and merge leftovers, in the work as `git add -A` would commit it ---
gitleaks="$(tool gitleaks-8.30.1 gitleaks$x "$gitleaks_url" "$gitleaks_sha")"
gate "gitleaks" . "$gitleaks" git --config .gitleaks.toml --redact --exit-code=2 --log-opts="$snapshot --remotes=origin"
gate "No conflict markers" . bash -c '! git grep -nE "^(<<<<<<<|>>>>>>>)( |$)" "$0" -- . ":!*.png" ":!*.jpg"' "$snapshot"

# --- The .NET backend (dotnet.yml `dotnet`) ---
gate ".NET: build, warnings as errors" backend-dotnet dotnet build ComplianceWatch.slnx -c Release -warnaserror -v q
gate ".NET: tests" backend-dotnet dotnet test --solution ComplianceWatch.slnx -c Release --no-build
# `dotnet list package` exits 0 when it finds a vulnerable package, so its text decides.
gate ".NET: no package with a known vulnerability" backend-dotnet bash -c \
  'out="$(dotnet list ComplianceWatch.slnx package --vulnerable --include-transitive)" && ! grep -q "has the following vulnerable packages" <<< "$out" || { echo "$out"; exit 1; }'
gate "Requirements coverage, SEB edition" . python3 backend-dotnet/scripts/requirements_coverage_seb.py
gate "Use cases, SEB edition" . python3 backend-dotnet/scripts/use_cases_seb.py
gate "Gate scripts: their own tests" . python3 -m unittest discover -s backend-dotnet/scripts -p "test_*.py"
# The contract itself is held by the suite (OpenApiTests); here, that the frontend's types were generated from it.
gate "Types: generated from the .NET contract" frontend bash -c \
  'npx openapi-typescript ../backend-dotnet/openapi.json -o "$0" >/dev/null && diff -q "$0" src/types/api.generated.ts' "$TOOLS/api.generated.check.ts"

# --- Terraform (dotnet.yml `terraform`) and the infrastructure scan ---
terraform="$(tool terraform-1.17.3 terraform$x "$terraform_url" "$terraform_sha")"
gate "Terraform: format" infra/gcp "$terraform" fmt -check -recursive -diff
gate "Terraform: validate" infra/gcp bash -c '"$0" init -backend=false -input=false >/dev/null && "$0" validate' "$terraform"
gate "Terraform: plan tests (mocked providers)" infra/gcp "$terraform" test
rm -rf infra/gcp/.terraform   # the provider cache only; .terraform.lock.hcl is committed and stays
trivy="$(tool trivy-0.70.0 trivy$x "$trivy_url" "$trivy_sha")"
for target in infra/gcp backend-dotnet frontend; do
  gate "Trivy: misconfiguration in $target" . "$trivy" config --quiet --exit-code 1 --ignorefile .trivyignore.yaml \
    --skip-dirs node_modules --skip-dirs .next --skip-dirs bin --skip-dirs obj "$target"
done

# --- The agents (dotnet.yml `agents`), in an environment of their hashed lock ---
# pip refuses a package the lock does not name or whose archive does not match its hash.
# A failed install leaves no environment behind, so the next run installs again.
venv="$TOOLS/agents-venv-$(sha256sum agents-adk/requirements-dev-lock.txt | cut -c1-12)"
[ -x "$venv/bin/python" ] || gate "Agents: the hashed lock installs" . bash -c \
  'python3 -m venv "$0" && "$0/bin/python" -m pip install -q --require-hashes -r agents-adk/requirements-dev-lock.txt || { rm -rf "$0"; exit 1; }' "$venv"
gate "Agents: lint and format" agents-adk bash -c '"$0" -m ruff check . && "$0" -m ruff format --check .' "$venv/bin/python"
gate "Agents: byte-compile" agents-adk "$venv/bin/python" -m compileall -q cw_agents watch_sweeper library_confirmer scope_researcher deploy.py
gate "Agents: tests" agents-adk "$venv/bin/python" -m pytest -q
# The settings dotnet.yml hands the dry run: made-up names, nothing is deployed.
agent_settings='{"project":"ci","region":"europe-west4","model":"gemini-2.5-pro","model_location":"eu","api_base_url":"https://cw.invalid/api/v1","machine_audience":"https://cw.invalid/api","network_attachment":"n","dns_domain":"cw.invalid.","vpc_network":"cw-vpc","staging_bucket":"gs://ci","service_accounts":{"watch-sweeper":"a","library-confirmer":"b","scope-researcher":"c"}}'
printf '%s' "$agent_settings" > "$TOOLS/agent-deploy.json"
gate "Agents: every agent builds from its newest definition" agents-adk bash -c \
  'for agent in watch-sweeper library-confirmer scope-researcher; do "$0" deploy.py "$agent" --settings "$1" --dry-run > /dev/null || exit 1; done' "$venv/bin/python" "$TOOLS/agent-deploy.json"
osv="$(tool osv-scanner-2.6.0 osv-scanner$x "$osv_url" "$osv_sha")"
gate "CVE: every accepted advisory has an expiry" . bash -c 'python3 .github/scripts/osv_ignores_gate.py self-test && python3 .github/scripts/osv_ignores_gate.py'
gate "CVE: osv-scanner (frontend and agents)" . "$osv" --lockfile=frontend/package-lock.json \
  --lockfile=requirements.txt:agents-adk/requirements-lock.txt --lockfile=requirements.txt:agents-adk/requirements-dev-lock.txt

# --- The frontend: the same gates as ci.yml's `frontend` job, against the .NET contract ---
[ -d frontend/node_modules ] || die "frontend/node_modules is missing; run 'npm ci' in frontend/ first"
# Where the web server passes /api on to; a production build refuses to run without it (frontend/next.config.ts).
export API_INTERNAL_URL="${API_INTERNAL_URL:-http://localhost:8000}"
gate "Frontend: lint" frontend npm run lint
gate "Frontend: types" frontend npm run typecheck
gate "Frontend: unit tests and coverage floors" frontend npm run test:coverage
gate "Frontend: message catalogs" frontend npm run check:messages
gate "Frontend: production build" frontend npm run build

# The API image, started with the argument Cloud Run gives it on the settings of a
# developer's machine (the database on localhost:5432), answers /live/ with the version it
# was built with and /health/ with the database and pgvector (dotnet.yml `dotnet`).
api_image_answers() {
  docker run --detach --name cw-api-smoke --network host --env ASPNETCORE_HTTP_PORTS=18080 cw-api:ci api > /dev/null
  trap 'docker rm --force cw-api-smoke > /dev/null' EXIT
  local attempt
  for attempt in $(seq 1 30); do
    if curl --fail --silent --max-time 5 --output "$TOOLS/live.json" http://127.0.0.1:18080/live/; then break; fi
    if [ "$attempt" = 30 ] || [ "$(docker inspect --format '{{.State.Running}}' cw-api-smoke)" != true ]; then
      echo "The API image did not answer /live/"; docker logs --tail 50 cw-api-smoke; return 1
    fi
    sleep 2
  done
  curl --fail --silent --show-error --max-time 10 --output "$TOOLS/health.json" http://127.0.0.1:18080/health/ || return 1
  python3 -c '
import json, sys
live, health = (json.load(open(path)) for path in sys.argv[1:])
assert live == {"status": "ok", "version": "ci"}, live
assert health["status"] == "ok" and health["components"] == {"database": "ok", "pgvector": "ok"}, health
' "$TOOLS/live.json" "$TOOLS/health.json"
}

if [ "$all" = 1 ]; then
  # Both images build, the API image is started, and Trivy scans the images that run: the
  # two just built and the ClamAV sidecar by the digest Terraform deploys (dotnet.yml
  # `dotnet`). The rule is the Django edition's (scripts/prepush.sh): operating system and
  # library packages, MEDIUM and above, unfixed ones included, with the accepted findings
  # in .trivyignore.yaml.
  gate "API image builds" backend-dotnet docker build --build-context agents=../backend/agents \
    --build-context baseline=../backend/apps/library/baseline --build-arg APP_VERSION=ci -t cw-api:ci .
  gate "Web image builds" frontend docker build --build-arg API_INTERNAL_URL=https://api.invalid --build-arg APP_VERSION=ci -t cw-web:ci .
  gate "API image starts and answers" . api_image_answers
  clamav="$(grep -oE 'clamav/clamav@sha256:[0-9a-f]{64}' infra/gcp/variables.tf)"
  [ "$(wc -l <<< "$clamav")" = 1 ] || die "infra/gcp/variables.tf no longer names one ClamAV digest"
  for image in cw-api:ci cw-web:ci "$clamav"; do
    gate "Trivy: packages in $image" . "$trivy" image --scanners vuln --pkg-types os,library --severity MEDIUM,HIGH,CRITICAL \
      --ignore-unfixed=false --exit-code 1 --format table --ignorefile .trivyignore.yaml --cache-dir "$TOOLS/trivy-cache" "$image"
  done

  # CodeQL on an export of the snapshot, as CI's checkout (dotnet.yml `codeql`): the suite
  # and the gate that codeql.yml uses for the Django edition, on the folders it does not
  # analyse. C# is backend-dotnet; Python is agents-adk and nothing else.
  codeql="$(tool codeql-2.27.1 codeql/codeql$x "$codeql_url" "$codeql_sha")"
  for pair in csharp:backend-dotnet python:agents-adk; do
    lang="${pair%%:*}" source="${pair#*:}"
    rm -rf "sarif-results/seb-$lang" "sarif-results/seb-src-$lang" && mkdir -p "sarif-results/seb-$lang" "sarif-results/seb-src-$lang"
    git archive "$snapshot" "$source" | tar -x -C "sarif-results/seb-src-$lang"
    gate "CodeQL $lang: database" . "$codeql" database create "sarif-results/seb-$lang-db" --overwrite --language="$lang" \
      --build-mode=none --source-root="sarif-results/seb-src-$lang" --threads=0
    gate "CodeQL $lang: analyse (security-extended)" . "$codeql" database analyze "sarif-results/seb-$lang-db" \
      "codeql/$lang-queries:codeql-suites/$lang-security-extended.qls" --format=sarif-latest \
      --output="sarif-results/seb-$lang/$lang.sarif" --sarif-category="/language:$lang-seb" --threads=0
    gate "CodeQL $lang: gate" . python3 .github/scripts/codeql_gate.py \
      --sarif-dir "sarif-results/seb-$lang" --accepted .github/codeql-accepted.json --language "$lang-seb"
  done
  gate "E2E: the @seb journeys on the real stack" frontend npm run test:e2e -- --grep @seb --trace off
fi

echo; echo "$me: all gates green"; printf '%s\n' "${timings[@]}"
