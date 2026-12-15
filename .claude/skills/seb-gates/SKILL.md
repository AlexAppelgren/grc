---
name: seb-gates
description: Run and read the gates of the SEB edition (the .NET backend, Terraform, the agents, the frontend against the .NET contract, the scanners). Use it before a commit or a push on the SEB branch, when a gate fails, or when someone asks whether the branch is green.
---

# Gates of the SEB edition

One command runs what `.github/workflows/dotnet.yml` runs, with the same tools and flags:

```bash
bash scripts/prepush-seb.sh
```

```bash
bash scripts/prepush-seb.sh --all
```

The first form runs the secret scan, the .NET build (warnings are errors) and suite, the package audits, the requirements coverage, Terraform (`fmt`, `validate`, `test`), the infrastructure scan, the agents' lint and tests, and the frontend gates. `--all` adds CodeQL for C# and the agents' Python, and the `@seb` journeys on the real stack. The script stops at the first failing gate and prints the command that reproduces it.

## Before you run it

- PostgreSQL 16 with pgvector must answer on localhost with the roles of `infra/db/init.sql`. If a test says "connection refused", start the server (`service postgresql start` in a cloud container, `docker compose up -d db` on a laptop).
- The .NET SDK of `backend-dotnet/global.json` in `$HOME/.dotnet` or on the path.
- `npm ci` done once in `frontend/`.
- Scanners and Terraform download once into `.tools/` of the main checkout. Their versions and checksums are in `scripts/lib/scan-tools.sh`.

## One gate at a time

| Change | Command |
|---|---|
| C# code | `cd backend-dotnet && dotnet build -v q && dotnet test --no-build` |
| A route, a schema, a status code | `bash generate-types-seb.sh`, then commit `backend-dotnet/openapi.json` and `frontend/src/types/api.generated.ts` |
| A scenario, a requirement, a test name | `python3 backend-dotnet/scripts/requirements_coverage_seb.py` |
| Terraform | in `infra/gcp`: `terraform fmt -check -recursive`, `terraform init -backend=false -input=false`, `terraform validate`, `terraform test` |
| An agent or its tools | in `agents-adk`: `ruff check .`, `ruff format --check .`, `python -m pytest` |
| A screen | in `frontend`: `npm run lint && npm run typecheck && npm run test:coverage && npm run check:messages && npm run build`, then `npm run test:e2e -- --grep @seb --trace off` |

## Rules

- Never lower a gate, skip or quarantine a test, or mock an API in a journey. Fix the cause.
- A scanner finding is fixed first. It is accepted only with a reason and a date, in `.github/codeql-accepted.json`, `.trivyignore.yaml` or `.gitleaks.toml`, and the acceptance names the exact finding, never a whole rule.
- After Terraform, remove only `infra/gcp/.terraform`. `infra/gcp/.terraform.lock.hcl` is committed.
- Nothing on the SEB branch ships to `main` or Railway. Do not run `scripts/ship.sh` for this edition.
- Report the result as it is: the gate that failed, with its output, or "all gates green" with the list the script prints.
