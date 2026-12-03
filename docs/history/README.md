# Historical records

**Metadata** — Scope: archive policy and index. Status: current policy; contents
historical. Load: provenance or handoff follow-up. Related:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md), [INDEX](../INDEX.md).

## What belongs here

Completed task handoffs, delivery/publication records, superseded status notes,
and review artifacts that are no longer current instruction. Historical records
are evidence: do not rewrite their observations, test conditions, commit IDs, or
limitations to match later state. Add a dated correction or superseding entry
instead.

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
| [PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md) | Completed handoffs: initial documentation, Phase 1 build/testing/delivery, multi-agent onboarding, documentation merge, and telemetry reconciliation review |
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
   diagnostics.
