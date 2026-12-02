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
| DOCS-002 | Review/merge context-efficient docs — unassigned | `docs/context-efficient-docs` / `98a4d0d` | Documentation review and merge only | Content delivery `98a4d0d`; no production scope | Independent link/scope review; merge if accepted |
| INT-001 | Collector integration — unassigned | target `integration/telemetry-controller` / `789e254` | Phase 2 → age fix → low-latency collector; behavior-preserving | Authorization; DOCS-001 review | Review/integrate; expect telemetry `150` then `153` + delivery `1358` |
| INT-002 | Policy contract reconciliation — unassigned | based on INT-001 | R-1..R-7 fixes, protective-only provisional input, combined tests | INT-001; separate authorization | Implement plan in reconciliation review; Windows budgets later |
| WIN-001 | Windows capability/delivery acceptance — unassigned | feature commits | Phase 1 WGC/DXGI, telemetry attribution/clock/loss/delivery, cost | Suitable Windows host/operator | Execute runbooks; publish sanitized engine-scoped evidence |
| PHASE4-001 | Serialized native actuation — unassigned | after INT-002 | Controller state/settings serialization, manual-stop precedence, verified operations | INT-002, WIN-001, native capability evidence | Design under a new authorized task |

**Recently completed:** the context-efficient docs refactor (content delivery
`98a4d0d`), documentation onboarding, telemetry/controller reconciliation review,
and Phase 1 delivery review are archived in
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md). No implementation branch is
merged; main remains the documented baseline.
