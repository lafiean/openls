# Context budget and measurement method

**Metadata** — Scope: documentation size and loading cost. Status: current,
measured 2026-12-02. Load: docs maintenance or onboarding-cost review. Related:
[INDEX](../INDEX.md), [AGENTS](../../AGENTS.md).

## Method

Estimate tokens as **UTF-8 bytes ÷ 4**, rounded to the nearest whole token. This is
a conservative approximation for mixed English/Markdown/code (real tokenizers vary
by model, tables, and identifiers). Measure bytes with `wc -c` or
`git cat-file -s <ref>:<path>`. Compare like-for-like: the same estimator is used
before and after. A task's cost is the union of the files actually routed, not the
whole repository.

Baseline is the pre-refactor documentation at
`e5f5a0c` (main `e964920` plus four docs paths). After-state is this branch.

## Mandatory onboarding

| Set | Baseline bytes | Baseline est. tokens | After bytes | After est. tokens |
|---|---|---|---|---|
| AGENTS + index/state/ownership | 144,075 | 36,019 | 17,217 | 4,304 |
| Reading after AGENTS (index + state + ownership) | 124,388 | 31,097 | 11,471 | 2,868 |

Baseline mandatory set: AGENTS, PROJECT_STATE, BRANCH_AUDIT, ARCHITECTURE,
ROADMAP, DECISIONS, PROGRESS, README. After set: AGENTS, INDEX, PROJECT_STATE,
ACTIVE_TASKS.

The ~4.3k total includes AGENTS.md, which is the instruction layer. The additional
reading load is ~2.9k. The 1–2k target was not reachable while retaining every
safety constraint, ABI rule, coordination rule, exact audit head, and evidence
standard; those were treated as the practical floor. The reduction is ~88%.

## Task-specific loads

Estimates are ranges: the low end is the routed Tier 0 + Tier 1 material; the high
end adds the optional deep references or branch runbook the task may need. Branch
runbooks are not copied into main; their sizes are from their verified commits.

| Task | Before (mandatory + relevant docs) | After (routed) | Reduction |
|---|---|---|---|
| Telemetry / ETW | 41.8k (36.0k + Phase 2 runbook 5.8k) | 5.6k core; 11.4k with pinned runbook; 18.8k with full architecture | 55–87% |
| Policy / controller | 38.2k (36.0k + Phase 3 runbook 2.2k) | 5.7k core; 13.1k with decisions + roadmap | 66–85% |
| Native engine / probe | 47.0k (36.0k + Phase 1 7.5k + probe 3.5k) | 5.4k core; 16.4k with Phase 1 + probe | 65–89% |
| Branch integration | 40.2k (36.0k + reconciliation review 4.1k) | 7.0k core; 18.3k with review, audit, decisions | 54–83% |
| Docs maintenance | 36.0k | 4.2k (Tier 0 reading + this page) | 88% |

## What changed

- Tier 0 pages are concise and route to detail instead of repeating it.
- Subsystem summaries were added for telemetry, policy, native engine, integration,
  configuration, validation, and future UI (~1.3k tokens each or less).
- Architecture, decisions, roadmap, phase investigations, branch audit, and
  reconciliation review moved to `docs/reference/` unchanged in substance, with
  links rebased and metadata added.
- Completed handoffs moved to `docs/history/` with provenance preserved.
- Branch-only runbooks remain with their unmerged branches and are cited by
  commit-pinned URL rather than duplicated.

Total repository documentation bytes may grow slightly because routing, ownership,
and summaries were added. That is intentional: the goal is to reduce **loaded**
context, not to delete evidence. The authoritative detail remains available.

## Re-measure

```sh
wc -c AGENTS.md docs/INDEX.md docs/PROJECT_STATE.md docs/ACTIVE_TASKS.md
wc -c docs/subsystems/*.md docs/reference/*.md docs/history/*.md
git cat-file -s <baseline-ref>:docs/PROJECT_STATE.md   # baseline comparison
```

Update this page when Tier 0 pages change materially or a new subsystem is added.
