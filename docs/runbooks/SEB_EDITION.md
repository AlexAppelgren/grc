# Runbooks of the SEB edition

The other files in this folder are for the multi-bank product on Railway and do not apply
to the SEB edition. The edition's runbooks live beside what they operate:

| Task | Runbook |
|---|---|
| Create the Google Cloud project's resources, deploy, migrate, file the library baseline | `infra/gcp/README.md` |
| Register the app in Entra ID, the app roles, the step-up authentication context | `infra/gcp/ENTRA.md` |
| What was checked against Google's and Microsoft's documentation, and when | `infra/gcp/VERIFICATION.md`, `docs/plans/Verification_Log.md` |
| Deploy and release an agent on Agent Runtime | `agents-adk/README.md` |
| Run the gates before a push | `bash scripts/prepush-seb.sh` (`.claude/skills/seb-gates/SKILL.md`) |
| Port or change a module of the .NET backend | `backend-dotnet/PORTING.md` |
| Parallel work in worktrees | `docs/runbooks/WORKTREES.md` (applies to both editions) |

What needs a person at SEB before go-live is in `docs/seb/SPEC.md` section 13 (O-01 to
O-18) and in `docs/TODO_FOR_alex.md`.
