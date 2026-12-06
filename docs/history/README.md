# Historical records

**Metadata** — Scope: archive policy and index. Status: current policy, 2026-12-06;
contents historical. Load: provenance or handoff follow-up. Related:
[PROJECT_STATE](../PROJECT_STATE.md), [PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md),
[INDEX](../INDEX.md).

## What belongs here

Completed task handoffs, delivery/publication records, superseded status notes,
and review artifacts that are no longer current instruction. Historical records
are evidence: do not rewrite their observations, test conditions, commit IDs, or
limitations to match later state. Add a dated correction or superseding entry
instead.

**Archive, do not delete.** When current pages are shortened, move the superseded
detail here with exact commits, hashes, counts, conditions and links. Current
status remains only in [PROJECT_STATE](../PROJECT_STATE.md); an archive page never
overrides it.

Unmerged branch evidence stays at its immutable source commit (linked from
[BRANCH_AUDIT](../reference/BRANCH_AUDIT.md)); it is not copied here as current
fact. Feature code, runbooks, and branch-local docs travel with their branches.

As of the 2026-12-03 consolidation, historical branch names in this archive refer
to retired refs. Their commits remain reachable from `development` (or `main` for
main-line records) and are cited by pinned SHA; do not expect
`origin/<branch-name>` to resolve. See
[BRANCH_AUDIT](../reference/BRANCH_AUDIT.md#consolidation-2026-12-03).

## Files

| File | Contents |
|---|---|
| [PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md) | Completed handoffs: initial documentation, Phase 1 build/testing/delivery, multi-agent onboarding, documentation merge, telemetry reconciliation review, INT-001/INT-002, WIN-001-C1..C6F, C10, S2 S1/S2 and README-001 |
| [STATE_DETAIL_2026-12-05](./STATE_DETAIL_2026-12-05.md) | Superseded detailed project-state sections moved out of Tier 0 on 2026-12-06: first-fault integration, checklist evidence, C10/C11F, S2 harness history, README delivery, branch/phase status and WIN-001-C2..C6 detail |
| [TASK_BOARD_2026-12-05](./TASK_BOARD_2026-12-05.md) | Full prior ACTIVE_TASKS board, including every completed row and its handoff prose |
| [PROJECT_STATE_2026-12-02](./PROJECT_STATE_2026-12-02.md) | Full pre-refactor project-state snapshot preserving the detailed branch/phase/environment tables and onboarding text |

## Adding a record

1. Move the completed row from [ACTIVE_TASKS](../ACTIVE_TASKS.md).
2. Append a dated entry with task, owner, starting/delivery commits, branch/PR,
   affected files, checks actually run, checks not run, blockers, limitations,
   decisions, and next action.
3. Preserve exact local/remote IDs and their relationship; use verified remote
   IDs for shared handoffs.
4. Keep it append-only. Link superseded claims to the correction rather than
   deleting them.
5. Do not include credentials, private paths, proprietary binaries, or raw private
   diagnostics. A shared-results path may be named to locate evidence, but raw
   private diagnostics are not committed.
