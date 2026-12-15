---
name: seb-review
description: Run the review passes on the SEB edition (security, reliability, platform, frontend, product, specs) and turn the findings into verified fixes and a record. Use it before a release, after a large merge, or when asked whether the edition is ready.
---

# Review passes

Six read-only subagents each take one angle. They are defined in `.claude/agents/`:

| Subagent | Angle |
|---|---|
| `seb-security-reviewer` | identity, gates, four eyes, the library door, input, logs |
| `seb-quality-reviewer` | worker, transactions, adapters, migrations, budgets |
| `seb-platform-reviewer` | Google Cloud, pipelines, the Agent Runtime agents |
| `seb-frontend-reviewer` | sign-in flows, permissions in the UI, headers, accessibility, copy |
| `seb-product-reviewer` | what a compliance team can do end to end |
| `seb-spec-auditor` | specs against code, scenario-to-test mapping, format |

## How to run a pass

1. Start the reviewers that the change touches, in parallel, each with the commit range or the folders to look at. Give each one the facts, not your opinion of the code.
2. A report is a claim, not a fact. Before you fix a finding, read the code at its `file:line` and confirm it. Drop what is wrong and say why.
3. Sort what is left: a blocker (a promised outcome cannot happen, or an invariant is open), high, medium, low. Fix blockers and highs first. A fix has a test that fails without it.
4. Fix in parallel only where the files do not overlap. Merge one branch at a time and run the gates after each merge (`seb-gates` skill).
5. Record the pass in `docs/reviews/`: the date, the commit, each finding with its status (fixed with the commit, not a defect with the evidence, open with the reason and the owner), and what no reviewer reached.
6. A finding that needs the owner's decision goes to `docs/TODO_FOR_alex.md`.

Run a second pass on the fixed code when the first one changed an invariant's guard, the worker or the sign-in.
