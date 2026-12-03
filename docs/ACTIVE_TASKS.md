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
| WIN-001 | Windows capability/delivery acceptance — unassigned | INT-002 branch `302a82c` + docs handoff | Phase 1 WGC/DXGI, telemetry attribution/clock/loss/delivery, provisional/confirmed timing, cost | Suitable Windows host/operator; independent review of INT-002 | Execute runbooks; publish sanitized engine-scoped evidence; measure Q-024 |
| PHASE4-001 | Serialized native actuation — unassigned | after INT-002 review + WIN-001 | Controller state/settings serialization, manual-stop precedence, verified operations | INT-002 (implemented, awaiting review), WIN-001, native capability evidence | Design under a new authorized task; do not wire the policy into production before then |

**Recently completed:** INT-002 policy contract reconciliation delivered
`integration/telemetry-controller` (base INT-001 `dfd912d`; claim `7fe1593`;
Phase 3 merge `1d5f220`; reconciled contract `302a82c`; documentation handoff
follows). Resolves R-1 and R-3..R-7 under D-036/D-037 and implements
protective-only provisional evidence with post-event confirmed recovery. Checks:
`PASS: 153` telemetry, `PASS: 1370` delivery, `PASS: 4532` policy, `PASS: 34`
combined; builds and Windows x64 publish. Not merged to main. Next owner: an
independent reviewer, then WIN-001. Detailed handoff:
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md#int-002-policy-contract-reconciliation-2026-12-03).

INT-001 collector integration delivered
`integration/telemetry-controller` (base `be23501`; merges `74ac748`/`82399a1`;
published content head `3423ea4`; `PASS: 150` telemetry + `PASS: 1358` delivery;
Windows x64 publish). It is not merged to main. Reconciliation corrections (content `c53ea31`, merged to main)
applied D-036 and corrected R-2/protective precedence. The context-efficient docs
refactor was merged at `c4db6af` (PR #3); the reconciliation review content (PR #4)
is retained as historical evidence. Documentation onboarding and the Phase 1
delivery review are archived in [PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md).
No implementation branch is merged to main. INT-002 is complete on the unmerged
integration branch and awaits independent review; WIN-001 is the next authorized
work once review is recorded.
