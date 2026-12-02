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
| INT-002 | Policy contract reconciliation — **claimed 2026-12-02 by Copilot SDK agent (INT-002)** | `integration/telemetry-controller` @ `dfd912d`; merge Phase 3 `728bd8b` | R-1, R-3..R-7 fixes; fresh-provisional protective precedence; combined telemetry/policy tests; committed timing simulation | INT-001 (`integration/telemetry-controller`); D-036; this task authorizes managed telemetry + policy integration only | Implementation in progress: merge Phase 3, reconcile contracts, run telemetry/delivery/policy/combined suites, publish branch (no main merge) |
| WIN-001 | Windows capability/delivery acceptance — unassigned | feature commits | Phase 1 WGC/DXGI, telemetry attribution/clock/loss/delivery, cost | Suitable Windows host/operator | Execute runbooks; publish sanitized engine-scoped evidence |
| PHASE4-001 | Serialized native actuation — unassigned | after INT-002 | Controller state/settings serialization, manual-stop precedence, verified operations | INT-002, WIN-001, native capability evidence | Design under a new authorized task |

**Recently completed:** INT-001 collector integration delivered
`integration/telemetry-controller` (base `be23501`; merges `74ac748`/`82399a1`;
published content head `3423ea4`; `PASS: 150` telemetry + `PASS: 1358` delivery;
Windows x64 publish). It is not merged to main. Reconciliation corrections (content `c53ea31`, merged to main)
applied D-036 and corrected R-2/protective precedence. The context-efficient docs
refactor was merged at `c4db6af` (PR #3); the reconciliation review content (PR #4)
is retained as historical evidence. Documentation onboarding and the Phase 1
delivery review are archived in [PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md).
No implementation branch is merged to main. INT-002 is next and requires separate
authorization.
