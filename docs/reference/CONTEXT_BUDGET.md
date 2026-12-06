# Context budget and measurement method

**Metadata** — Scope: documentation size and loading cost. Status: current,
re-measured 2026-12-06 after the Tier 0 consolidation. Load: docs maintenance
or onboarding-cost review. Related:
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

## 2026-12-06 consolidation measurement

The 2026-12-05 status pages had grown to include completed-task prose. The
consolidation moved that prose to
[STATE_DETAIL_2026-12-05](../history/STATE_DETAIL_2026-12-05.md) and
[TASK_BOARD_2026-12-05](../history/TASK_BOARD_2026-12-05.md) and shortened the
Tier 0 pages. Measured with `wc -c` at the pre-commit worktree:

| Set | Before bytes | Before est. tokens | After bytes | After est. tokens |
|---|---|---|---|---|
| AGENTS + INDEX + PROJECT_STATE + ACTIVE_TASKS | 165,083 | 41,271 | 42,342 | 10,586 |
| Reading after AGENTS (INDEX + PROJECT_STATE + ACTIVE_TASKS) | 155,511 | 38,878 | 31,604 | 7,901 |

The before set is `HEAD` `363c73a`; the after set is the consolidation worktree.
The reduction is about 74% of the mandatory byte load. Tier 3 archives are larger
(`STATE_DETAIL` 73,734 bytes, `TASK_BOARD` 72,305, `PROGRESS_ARCHIVE` about 99,000) and
are **not** part of onboarding; load them only for provenance.

Older rows below are retained as historical measurements at their stated dates
and are not comparable byte-for-byte with the 2026-12-06 set.

## Mandatory onboarding

| Set | Baseline bytes | Baseline est. tokens | After bytes | After est. tokens |
|---|---|---|---|---|
| AGENTS + index/state/ownership | 144,075 | 36,019 | 18,965 | 4,741 |
| Reading after AGENTS (index + state + ownership) | 124,388 | 31,097 | 13,219 | 3,305 |
| Re-measured after INT-002 (2026-12-03) | — | — | 20,206 | 5,052 |
| Re-measured reading after AGENTS (2026-12-03) | — | — | 14,460 | 3,615 |
| After INT-002 review follow-up (2026-12-03) | — | — | 22,237 | 5,559 |
| Reading after AGENTS at review follow-up (2026-12-03) | — | — | 16,355 | 4,089 |

Baseline mandatory set: AGENTS, PROJECT_STATE, BRANCH_AUDIT, ARCHITECTURE,
ROADMAP, DECISIONS, PROGRESS, README. After set: AGENTS, INDEX, PROJECT_STATE,
ACTIVE_TASKS.

The ~4.7k total includes AGENTS.md, which is the instruction layer. The additional
reading load is ~3.3k. The 1–2k target was not reachable while retaining every
safety constraint, ABI rule, coordination rule, exact audit head, and evidence
standard; those were treated as the practical floor. The reduction is ~87%.

## Task-specific loads

Estimates are ranges: the low end is the routed Tier 0 + Tier 1 material; the high
end adds the optional deep references or merged runbooks. Phase 2, delivery and
Phase 3 runbooks are now local reference pages (about 6.1k, 6.3k and 2.6k tokens);
the Phase 3 page is the pre-INT-002 contract. Branch documentation that is still
unmerged to main remains commit-pinned in its provenance notes.

| Task | Before (mandatory + relevant docs) | After (routed) | Reduction |
|---|---|---|---|
| Telemetry / ETW | 41.8k (36.0k + Phase 2 runbook 5.8k) | 5.6k core; 12.4k with both collector runbooks; 18.8k with full architecture | 55–87% |
| Policy / controller | 38.2k (36.0k + Phase 3 runbook 2.2k) | 5.7k core; 13.1k with decisions + roadmap | 66–85% |
| Native engine / probe | 47.0k (36.0k + Phase 1 7.5k + probe 3.5k) | 5.4k core; 16.4k with Phase 1 + probe | 65–89% |
| Branch integration | 40.2k (36.0k + reconciliation review 4.1k) | 7.0k core; 19.4k with both runbooks, review, audit, decisions | 52–83% |
| Docs maintenance | 36.0k | 4.4k (Tier 0 reading + this page) | 88% |

## What changed

- Tier 0 pages are concise and route to detail instead of repeating it.
- Subsystem summaries were added for telemetry, policy, native engine, integration,
  configuration, validation, and future UI (~1.3k tokens each or less).
- Architecture, decisions, roadmap, phase investigations, branch audit, and
  reconciliation review moved to `docs/reference/` unchanged in substance, with
  links rebased and metadata added.
- Completed handoffs moved to `docs/history/` with provenance preserved.
- Branch runbooks for merged work move into `docs/reference/` with provenance;
  runbooks for still-unmerged work stay with their branches and are cited by
  commit-pinned URL.

Total repository documentation bytes may grow slightly because routing, ownership,
and summaries were added. That is intentional: the goal is to reduce **loaded**
context, not to delete evidence. The authoritative detail remains available.

## Re-measure

```sh
wc -c AGENTS.md docs/INDEX.md docs/PROJECT_STATE.md docs/ACTIVE_TASKS.md
wc -c docs/subsystems/*.md docs/reference/*.md docs/history/*.md
git cat-file -s <baseline-ref>:docs/PROJECT_STATE.md   # baseline comparison
```

Update this page when Tier 0 pages change materially or a new subsystem/archive
page is added.
