# Project state

**Metadata** — Scope: cross-branch current state. Status: current snapshot,
2026-12-02 (INT-001 collector integration). Load: always (Tier 0). Related:
[AGENTS](../AGENTS.md), [INDEX](./INDEX.md), [ACTIVE_TASKS](./ACTIVE_TASKS.md),
[branch audit](./reference/BRANCH_AUDIT.md).

Dated snapshot, not a claim that all described code is on main. Re-fetch before
work. Detailed ancestry/evidence: [BRANCH_AUDIT](./reference/BRANCH_AUDIT.md),
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md).

## Verified baseline and branches

Shared baseline at this record: `origin/main` = `be23501` (reconciliation
corrections delivery, after `c53ea31`). The original docs branch was based on
`e5f5a0c`, which was main `e964920` plus four documentation paths; no production
change was involved. Phase 1 diagnostic `e9d0ebd` is an ancestor of main.

INT-001 delivered `integration/telemetry-controller` from main `be23501`, with
merge commits `74ac748` (age fix `789e254`, containing Phase 2 `2e2ef97`) and
`82399a1` (low-latency `bd7c4f4`), plus documentation (`3423ea4`), published on
origin; a delivery-record commit follows. It is **not merged to main**. Phase 3
`728bd8b` remains unmerged and is not included. Upstream: `main` `a382695`,
`openls-hdr` `ecb34f5` (not integrated). Local backup refs are provenance, not
deliveries.

## Objective and boundaries

Latency-aware adaptive frame generation, with responsiveness, native pacing,
stable capture, and user control ahead of output FPS. The feature includes a
configurable effective-multiplier limit, native-FPS floor, automatic bypass,
recovery hysteresis, rolling measurements, and capture-preserving changes.
Objectives do not establish native support. Production changes require an
authorizing task. Full constraints, ABI/STA rules, and evidence labels:
[AGENTS](../AGENTS.md).

## Current status by phase

Phase 1 diagnostic is merged; Windows capability trials are pending. Phase 2, the
measurement-age fix, and the low-latency collector are integrated on
`integration/telemetry-controller` with reported checks; they are **not merged to
main** and not wired to policy. Phase 3 pure policy remains unmerged and requires
reconciliation before a controller consumes provisional measurements. Phases 4–6
are not started. Counts are branch-specific, not combined results; see
[VALIDATION](./subsystems/VALIDATION.md). No Windows runtime result is claimed.

### Development phases and reported checks

Reported assertion counts, which are branch-specific rather than combined
results, and their reproduction status are in
[VALIDATION](./subsystems/VALIDATION.md). Acceptance criteria are in
[ROADMAP](./reference/ROADMAP.md). A later audit found the Phase 3 policy-check
project needed one direct project reference to build.

## Integration priorities and ownership

Keep protective inputs and confirmed recovery evidence distinct. Separately
authorized order: Phase 2 and the age fix are integrated; the low-latency
collector is integrated on `integration/telemetry-controller` (INT-001). Next is
policy contract reconciliation with Phase 3 (INT-002); Windows acceptance runs in
parallel; Phase 4 begins only with native evidence, serialized state/manual-stop
design, and agreed response budgets. See
[INTEGRATION](./subsystems/INTEGRATION.md).

Current owners: [ACTIVE_TASKS](./ACTIVE_TASKS.md). An old handoff is not a lock.
Avoid concurrent edits to telemetry contracts, controller/native application, or
shared docs without agreement.

## Environment, commands and Windows handoff

Recorded toolchain: SDK 10.0.404, runtime 10.0.15, Python 3.9.6. Later macOS
audits report SDK 11.0.100 with roll-forward; that does not reproduce SDK 10. The
INT-001 host used SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major` because only
runtime 11.0.0 is installed. No SDK pin/package lock exists. Targets:
frontend/probe `net10.0-windows` x64; portable projects `net10.0`; no application
packages. Windows needs x64 .NET 10, Windows 10 build 19041+, compatible
GPU/driver, licensed external engine, and ETW permissions (`asInvoker`). Commands,
packaging, and the Windows checklist:
[VALIDATION](./subsystems/VALIDATION.md) and [PHASE1](./reference/PHASE1.md).
Assertion runners use exit codes, not `dotnet test`. The Win32 probe and
synthetic-hotkey smoke test validate neither FG policy nor capture continuity.
Record source/tool/engine versions, OS/GPU/driver/display, workload PID/HWND/chain
attribution, and QPC domain; validate WGC and DXGI independently.

## Reconciliation review: 2026-12-02

The review recorded R-1..R-7 plus measured policy latency. A **2026-12-02
correction** supersedes R-2: the provisional delivery tolerance and the confirmed
holdback are independent, so a 100 ms provisional tolerance can coexist with a
1.25 s confirmed holdback; do not widen the provisional tolerance. Six blocking
items remain (R-1, R-3..R-7). The correction also defines protective precedence:
fresh provisional data may override older confirmed evidence for bypass only;
recovery requires sufficiently new confirmed evidence after the protective event;
provisional data never authorizes recovery, generation, or increased targets.
See the [historical review](./reference/TELEMETRY_RECONCILIATION_REVIEW.md) and
[D-036](./reference/DECISIONS.md#reconciliation-corrections-2026-12-02). No merge
to main, production edit, or native call is authorized by the review. Owner-reported
operating region: [D-035](./reference/DECISIONS.md#product-operating-region-direction-2026-12-02).

INT-001 integrated the collector (Phase 2, age fix, low-latency) without changing
controller behavior. The independent provisional delivery tolerance (`100 ms`
default) and confirmed holdback (`1.25 s` adapter default) are preserved as
separate contracts. R-1 and R-3..R-7, Phase 3's policy merge, and the
provisional-protective precedence remain INT-002.

## Evidence vocabulary

Definitions: [AGENTS](../AGENTS.md#evidence-standards). Never promote a report or
simulation to runtime-verified without the stated Windows/engine conditions.
