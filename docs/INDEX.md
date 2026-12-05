# Documentation index and routing

**Metadata** — Scope: navigation. Status: current. Load: always (Tier 0, after
AGENTS.md). Related: [AGENTS](../AGENTS.md), [state](./PROJECT_STATE.md),
[active tasks](./ACTIVE_TASKS.md).

Mandatory onboarding: AGENTS.md, this page, [PROJECT_STATE](./PROJECT_STATE.md),
and [ACTIVE_TASKS](./ACTIVE_TASKS.md). Load one task row below, then only the
cross-subsystem rows it triggers.

## Tiers

- **Tier 0:** coordination rules, current state, active ownership.
- **Tier 1:** subsystem summaries — telemetry, policy/controller, native engine,
  integration, configuration, validation, future UI.
- **Tier 2:** authoritative references — architecture, decisions, roadmap, branch
  audit, investigations, reconciliation, context budget.
- **Tier 3:** history — completed handoffs and superseded delivery notes. Evidence,
  not current instruction.

If a Tier 1 summary and Tier 2 reference disagree, the reference at its stated
commit wins. The Phase 2, delivery and Phase 3 runbooks are now in Tier 2 with
their branch provenance. The WIN-001 Windows toolkit (workload, launchers and
package) is documented in Tier 2; its C1 launchers and C2 graphics smoke ran on
Windows, C3 instrumented the native probe foreground guard and ran there with a
precise null-foreground record, and C4 adds a bounded post-activation settlement
diagnostic. Phase 3 is
integrated on `development` (INT-002) — the branch is the consolidated active
implementation, not merged to main; the runbook records its
pre-reconciliation contract and [POLICY](./subsystems/POLICY.md) records the
current one. `main` is the stable release line; promotion requires explicit
authorization ([AGENTS](../AGENTS.md#permanent-branch-model)).

## Routing matrix

| Task | Tier 1 | Load next |
|---|---|---|
| Onboarding / task start | — | PROJECT_STATE, ACTIVE_TASKS |
| Telemetry, ETW, FPS | TELEMETRY, VALIDATION | ARCHITECTURE §3; BRANCH_AUDIT; reconciliation review; Phase 2 and delivery runbooks |
| Policy, controller, bypass | POLICY, INTEGRATION | ARCHITECTURE §4, §9; DECISIONS; ROADMAP 3–4; local Phase 3 runbook |
| Native ABI, STA/OLE, capabilities | NATIVE_ENGINE, VALIDATION | ARCHITECTURE §2, §5; PHASE1; probe runbook; README ABI |
| Branch merge / reconciliation | INTEGRATION, TELEMETRY, POLICY | BRANCH_AUDIT; reconciliation review; DECISIONS; Phase 2 and delivery runbooks |
| CLI, profile, settings | CONFIGURATION | ARCHITECTURE §6; README options; ROADMAP 5 |
| Tests / Windows acceptance | VALIDATION | PHASE1; reconciliation review; local runbooks; integration checks; WIN001_TOOLKIT |
| Windows WIN-001 toolkit / workload / packaging | VALIDATION | WIN001_TOOLKIT; tool README; package START-HERE/RUNBOOK |
| User-facing behavior | CONFIGURATION | README |
| Future UI / tray / profiles | UI | ROADMAP; DECISIONS |
| Provenance / prior handoff | — | PROGRESS_ARCHIVE; PHASE1; pinned branch docs |
| Progress checklist / milestones | — | README #project-progress; PROJECT_STATE § Progress checklist evidence (2026-12-05) |
| Docs maintenance | this index, CONTEXT_BUDGET | history README |

In the matrix, Tier 1 names mean `docs/subsystems/<NAME>.md`; Tier 2/3 names
mean `docs/reference/<NAME>.md` or `docs/history/<NAME>.md` as appropriate.

**Cross-subsystem triggers:** telemetry contract/timing → POLICY + INTEGRATION;
policy I/O → TELEMETRY + NATIVE_ENGINE; applying native settings → NATIVE_ENGINE +
POLICY + CONFIGURATION + VALIDATION; release → VALIDATION; shared-doc edit →
ACTIVE_TASKS and owner confirmation.

## Authoritative locations

| Category | Sole authority |
|---|---|
| Current status | [PROJECT_STATE](./PROJECT_STATE.md) |
| Active ownership | [ACTIVE_TASKS](./ACTIVE_TASKS.md) |
| Architecture contracts | [reference/ARCHITECTURE](./reference/ARCHITECTURE.md) + subsystem contracts |
| Decisions / open questions | [reference/DECISIONS](./reference/DECISIONS.md) |
| Testing procedures | [subsystems/VALIDATION](./subsystems/VALIDATION.md) + runbooks |
| Phase 2 telemetry runbook | [reference/PHASE2_TESTING](./reference/PHASE2_TESTING.md) (provenance `789e254`) |
| Delivery latency runbook | [reference/TELEMETRY_LATENCY](./reference/TELEMETRY_LATENCY.md) (provenance `bd7c4f4`) |
| Phase 3 policy runbook | [reference/PHASE3_TESTING](./reference/PHASE3_TESTING.md) (provenance `728bd8b`; pre-INT-002 contract) |
| Combined checks / timing simulation | [tests/integration-checks](../tests/integration-checks/Program.cs), [experiments/policy-simulation](../experiments/policy-simulation/Program.cs) |
| WIN-001 Windows toolkit | [reference/WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md) + [tools/win001](../tools/win001/README.md) (package docs rendered at build) |
| Historical evidence | [history/PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md), [pre-refactor state snapshot](./history/PROJECT_STATE_2026-12-02.md), [reference/PHASE1](./reference/PHASE1.md), branch runbooks |
| Phases / acceptance | [reference/ROADMAP](./reference/ROADMAP.md) |
| Branch ancestry / overlaps | [reference/BRANCH_AUDIT](./reference/BRANCH_AUDIT.md) |
| Reconciliation review (historical; corrected by D-036) | [reference/TELEMETRY_RECONCILIATION_REVIEW](./reference/TELEMETRY_RECONCILIATION_REVIEW.md) |
| Context budget | [reference/CONTEXT_BUDGET](./reference/CONTEXT_BUDGET.md) |

Do not restate an owned fact; link to it. Do not create a second progress log or
decision list.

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

`PROJECT_STATE.md` stays Tier 0. Unmerged branches citing old paths are
authoritative at their commits; rebase links when merging.
