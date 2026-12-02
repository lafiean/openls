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
| DOCS-003 | Reconciliation corrections — docs agent | `docs/reconciliation-corrections` / `c4db6af` | R-2 correction, protective precedence, decisions/state/subsystem consistency; no source | Review accepted with corrections | Link/scope review, docs-only merge, record main SHA |
| INT-001 | Collector integration — unassigned | target `integration/telemetry-controller` / `789e254` | Phase 2 → age fix → low-latency collector; behavior-preserving | Separate authorization; **no remote integration branch or PR observed 2026-12-02** | Claim before edits; expect telemetry `150` then `153` + delivery `1358` |
| INT-002 | Policy contract reconciliation — unassigned | based on INT-001 | R-1, R-3..R-7 fixes; fresh-provisional protective precedence; combined tests | INT-001; D-036; separate authorization | Implement corrected precedence/tests; Windows budgets later |
| WIN-001 | Windows capability/delivery acceptance — unassigned | feature commits | Phase 1 WGC/DXGI, telemetry attribution/clock/loss/delivery, cost | Suitable Windows host/operator | Execute runbooks; publish sanitized engine-scoped evidence |
| PHASE4-001 | Serialized native actuation — unassigned | after INT-002 | Controller state/settings serialization, manual-stop precedence, verified operations | INT-002, WIN-001, native capability evidence | Design under a new authorized task |

**Recently completed:** the context-efficient docs refactor was merged to main at
`c4db6af` (PR #3); the reconciliation review content (PR #4) is retained. The
original review is historical evidence and is corrected by D-036. Documentation
onboarding and the Phase 1 delivery review are archived in
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md). No implementation branch is
merged. The authorized telemetry/controller integration has **not started**: no
`integration/*` branch or open PR exists as of 2026-12-02.
