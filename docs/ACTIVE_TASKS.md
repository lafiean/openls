# Active tasks and ownership

**Metadata** — Scope: current work board. Status: current. Load: always (Tier 0).
Related: [INDEX](./INDEX.md), [PROJECT_STATE](./PROJECT_STATE.md),
[history archive](./history/PROGRESS_ARCHIVE.md).

Claim a row before editing by replacing `unassigned` with your agent/role and the
current date. One owner per row; coordinate before touching the same subsystem or
shared docs. An old handoff is not a lock. Move finished rows to
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md) with exact commits, checks,
limitations, and next action. Do not delete history.

| ID | Task / owner | Branch / base | Scope | Depends / blockers | Next action |
|---|---|---|---|---|---|
| INT-001 | Collector integration — **Copilot coding agent, 2026-12-02** (in progress) | `integration/telemetry-controller` / base `be23501` (main); merges `789e254`, then `bd7c4f4` | Phase 2 → age fix → low-latency collector; behavior-preserving; docs structure preserved | Authorized 2026-12-02; no controller/native behavior | Merge collectors, resolve docs/config conflicts, run telemetry + delivery checks and Windows x64 publish; hand off to INT-002 |
| INT-002 | Policy contract reconciliation — unassigned | based on INT-001 | R-1, R-3..R-7 fixes; fresh-provisional protective precedence; combined tests | INT-001; D-036; separate authorization | Implement corrected precedence/tests; Windows budgets later |
| WIN-001 | Windows capability/delivery acceptance — unassigned | feature commits | Phase 1 WGC/DXGI, telemetry attribution/clock/loss/delivery, cost | Suitable Windows host/operator | Execute runbooks; publish sanitized engine-scoped evidence |
| PHASE4-001 | Serialized native actuation — unassigned | after INT-002 | Controller state/settings serialization, manual-stop precedence, verified operations | INT-002, WIN-001, native capability evidence | Design under a new authorized task |

**Recently completed:** reconciliation corrections (content `c53ea31`, merged to
main) applied D-036 and corrected R-2/protective precedence. The
context-efficient docs refactor was merged at `c4db6af` (PR #3); the reconciliation
review content (PR #4) is retained as historical evidence. Documentation onboarding
and the Phase 1 delivery review are archived in
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md). No implementation branch is
merged. The authorized telemetry/controller integration has **not started**: no
`integration/*` branch or open PR exists as of 2026-12-02.
