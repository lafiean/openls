# Documentation index and routing

**Metadata** — Scope: navigation. Status: current, 2026-12-06. Load: always
(Tier 0, after AGENTS.md). Related: [AGENTS](../AGENTS.md),
[state](./PROJECT_STATE.md), [active tasks](./ACTIVE_TASKS.md),
[context budget](./reference/CONTEXT_BUDGET.md).

## Start here — progressive loading

1. Read [AGENTS](../AGENTS.md) (rules), this page (routing), then
   [PROJECT_STATE](./PROJECT_STATE.md) (current status) and
   [ACTIVE_TASKS](./ACTIVE_TASKS.md) (claim/update before edits).
2. Load **one** task row below, then only the documents that row names. Do not
   load the whole tree by default.
3. Load Tier 3 history only for provenance, an archived handoff or a disputed
   claim. Current status is never in Tier 3.
4. Source, tests and runbooks at the commit under work win for behavior; an
   ancillary doc never overrides AGENTS, PROJECT_STATE, ACTIVE_TASKS or the
   authority assigned here.

## Tiers

- **Tier 0:** coordination rules, current status, active ownership.
- **Tier 1:** subsystem summaries — telemetry, policy/controller, native engine,
  integration, configuration, validation, future UI.
- **Tier 2:** authoritative references — architecture, decisions, roadmap, branch
  audit, investigations, reconciliation, context budget.
- **Tier 3:** history — completed handoffs, superseded status, archived task-board
  rows. Evidence, not current instruction.

If a Tier 1 summary and a Tier 2 reference disagree, the reference at its stated
commit wins; if either disagrees with current status, PROJECT_STATE wins for
status and the reference wins for contracts.

Phase 3 and its reconciled policy contract are integrated on `development`
(INT-002), not on `main`. The runbook records the pre-reconciliation contract and
[POLICY](./subsystems/POLICY.md) records the current one. `main` is the stable
inherited baseline; promotion requires explicit authorization
([AGENTS](../AGENTS.md#permanent-branch-model)).

## Routing matrix

| Task | Tier 1 | Load next |
|---|---|---|
| Onboarding / task start | — | PROJECT_STATE, ACTIVE_TASKS |
| Documentation maintenance | this index, CONTEXT_BUDGET | history README; PROJECT_STATE current-status rule |
| Telemetry, ETW, FPS, first fault | TELEMETRY, VALIDATION | ARCHITECTURE §3; BRANCH_AUDIT; reconciliation review; Phase 2 and delivery runbooks; project-state recent results |
| Policy, controller, bypass | POLICY, INTEGRATION | ARCHITECTURE §4, §9; DECISIONS; ROADMAP 3–4; Phase 3 runbook |
| Native ABI, STA/OLE, capabilities | NATIVE_ENGINE, VALIDATION | ARCHITECTURE §2, §5; PHASE1; probe runbook; README ABI |
| Branch merge / reconciliation | INTEGRATION, TELEMETRY, POLICY | BRANCH_AUDIT; reconciliation review; DECISIONS; Phase 2 and delivery runbooks |
| CLI, profile, settings | CONFIGURATION | ARCHITECTURE §6; README options; ROADMAP 5 |
| Tests / Windows acceptance | VALIDATION | PHASE1; reconciliation review; local runbooks; integration checks; WIN001_TOOLKIT |
| Windows WIN-001 toolkit / workload / packaging | VALIDATION | WIN001_TOOLKIT; tool README; package START-HERE/RUNBOOK |
| S2 physical shadow / first-fault diagnostic | VALIDATION, TELEMETRY | WIN001_TOOLKIT S2 sections; project-state recent results; TASK_BOARD archive |
| User-facing behavior | CONFIGURATION | README |
| Future UI / tray / profiles | UI | ROADMAP; DECISIONS |
| Provenance / prior handoff / superseded status | — | PROGRESS_ARCHIVE, STATE_DETAIL_2026-12-05, TASK_BOARD_2026-12-05, PHASE1, pinned branch docs |
| Progress checklist / milestones | — | README #project-progress; PROJECT_STATE § Progress checklist and evidence |

In the matrix, Tier 1 names mean `docs/subsystems/<NAME>.md`; Tier 2/3 names
mean `docs/reference/<NAME>.md`, `docs/history/<NAME>.md` or the file named.

**Cross-subsystem triggers:** telemetry contract/timing → POLICY + INTEGRATION;
policy I/O → TELEMETRY + NATIVE_ENGINE; applying native settings → NATIVE_ENGINE +
POLICY + CONFIGURATION + VALIDATION; release → VALIDATION; shared-doc edit →
ACTIVE_TASKS and owner confirmation.

## Authoritative locations

| Category | Sole authority |
|---|---|
| Current status (all workstreams) | [PROJECT_STATE](./PROJECT_STATE.md) |
| Active ownership and next actions | [ACTIVE_TASKS](./ACTIVE_TASKS.md) |
| Architecture contracts | [reference/ARCHITECTURE](./reference/ARCHITECTURE.md) + subsystem contracts |
| Decisions / open questions | [reference/DECISIONS](./reference/DECISIONS.md) |
| Acceptance criteria / phase plan | [reference/ROADMAP](./reference/ROADMAP.md) |
| Testing procedures | [subsystems/VALIDATION](./subsystems/VALIDATION.md) + runbooks |
| Phase 2 telemetry runbook | [reference/PHASE2_TESTING](./reference/PHASE2_TESTING.md) (provenance `789e254`) |
| Delivery latency runbook | [reference/TELEMETRY_LATENCY](./reference/TELEMETRY_LATENCY.md) (provenance `bd7c4f4`) |
| Phase 3 policy runbook | [reference/PHASE3_TESTING](./reference/PHASE3_TESTING.md) (provenance `728bd8b`; pre-INT-002 contract) |
| Combined checks / timing simulation | [tests/integration-checks](../tests/integration-checks/Program.cs), [experiments/policy-simulation](../experiments/policy-simulation/Program.cs) |
| WIN-001 Windows toolkit and runbooks | [reference/WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md) + [tools/win001](../tools/win001/README.md) |
| Historical handoffs and delivery records | [history/PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md) |
| Superseded project-state detail | [history/STATE_DETAIL_2026-12-05](./history/STATE_DETAIL_2026-12-05.md) |
| Superseded task-board rows | [history/TASK_BOARD_2026-12-05](./history/TASK_BOARD_2026-12-05.md) |
| Pre-refactor state snapshot | [history/PROJECT_STATE_2026-12-02](./history/PROJECT_STATE_2026-12-02.md) |
| Branch ancestry / overlaps | [reference/BRANCH_AUDIT](./reference/BRANCH_AUDIT.md) |
| Reconciliation review (historical; corrected by D-036) | [reference/TELEMETRY_RECONCILIATION_REVIEW](./reference/TELEMETRY_RECONCILIATION_REVIEW.md) |
| Context budget | [reference/CONTEXT_BUDGET](./reference/CONTEXT_BUDGET.md) |

Do not restate an owned fact; link to it. Do not create a second progress log or
decision list. The README checklist is a user-facing milestone summary that links
its evidence; it is not a current-status authority, and subsystem pages and
archive entries must not duplicate PROJECT_STATE's status.

## Metadata convention

Tier 1–3 pages may begin with:
`**Metadata** — Scope: … Status: current | historical | proposed. Load: … Related: … Verified: <commit/date>.`
Keep it routing-only; evidence stays in the body.

## Migration map

| Old | New |
|---|---|
| `docs/PROGRESS.md` | `docs/history/PROGRESS_ARCHIVE.md` |
| `docs/ARCHITECTURE.md` | `docs/reference/ARCHITECTURE.md` |
| `docs/BRANCH_AUDIT.md` | `docs/reference/BRANCH_AUDIT.md` |
| `docs/DECISIONS.md` | `docs/reference/DECISIONS.md` |
| `docs/PHASE1.md` | `docs/reference/PHASE1.md` |
| `docs/ROADMAP.md` | `docs/reference/ROADMAP.md` |
| `docs/TELEMETRY_RECONCILIATION_REVIEW.md` | `docs/reference/TELEMETRY_RECONCILIATION_REVIEW.md` |
| inline PROJECT_STATE task history (through 2026-12-05) | `docs/history/STATE_DETAIL_2026-12-05.md` |
| inline ACTIVE_TASKS rows/prose (through 2026-12-05) | `docs/history/TASK_BOARD_2026-12-05.md` |

`PROJECT_STATE.md` stays Tier 0. Unmerged branches citing old paths are
authoritative at their commits; rebase links when merging.
