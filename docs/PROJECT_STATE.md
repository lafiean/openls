# Project state

**Metadata** — Scope: cross-branch current state. Status: current snapshot,
2026-12-03 (INT-002 policy contract reconciliation). Load: always (Tier 0).
Related: [AGENTS](../AGENTS.md), [INDEX](./INDEX.md), [ACTIVE_TASKS](./ACTIVE_TASKS.md),
[branch audit](./reference/BRANCH_AUDIT.md).

Dated snapshot, not a claim that all described code is on main. Re-fetch before
work. Detailed ancestry/evidence: [BRANCH_AUDIT](./reference/BRANCH_AUDIT.md),
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md).

## Verified baseline and branches

Shared baseline at this record: `origin/main` = `be23501` (reconciliation
corrections delivery, after `c53ea31`). Phase 1 diagnostic `e9d0ebd` is an
ancestor of main.

INT-001 delivered `integration/telemetry-controller` from main `be23501`, with
merge commits `74ac748` (age fix `789e254`, containing Phase 2 `2e2ef97`) and
`82399a1` (low-latency `bd7c4f4`), documentation `3423ea4`, and delivery record
`dfd912d`. INT-002 continues on that branch: claim `7fe1593`, Phase 3 merge
`1d5f220`, reconciled contract `302a82c`, followed by documentation `2e4c564`, the independent-review
corrections `cb4b338`, review documentation `8eb3997` and this record commit.
The branch is published on origin and remains **not merged to main**. Upstream:
`main` `a382695`, `openls-hdr` `ecb34f5` (not integrated). Local backup refs are
provenance, not deliveries.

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
measurement-age fix and the low-latency collector are integrated on
`integration/telemetry-controller`. Phase 3 is merged there and its policy
contract is reconciled (INT-002): explicit confirmed/provisional freshness
budgets, protective-only provisional input, post-protection confirmed recovery.
The collector/policy are **not merged to main** and are not wired to production
native actuation. Phases 4–6 are not started. Counts are branch-specific, not
combined results; see [VALIDATION](./subsystems/VALIDATION.md). No Windows runtime
result is claimed.

### Development phases and reported checks

Reported assertion counts and their reproduction status:
[VALIDATION](./subsystems/VALIDATION.md). Acceptance criteria:
[ROADMAP](./reference/ROADMAP.md).

## Integration priorities and ownership

Keep protective inputs and confirmed recovery evidence distinct. Authorized
order: Phase 2, the age fix and the low-latency collector are integrated (INT-001);
the policy contract is reconciled (INT-002); Windows acceptance runs next and in
parallel; Phase 4 begins only with native evidence, serialized state/manual-stop
design, and agreed response budgets. See
[INTEGRATION](./subsystems/INTEGRATION.md).

Current owners: [ACTIVE_TASKS](./ACTIVE_TASKS.md). An old handoff is not a lock.
Avoid concurrent edits to telemetry contracts, controller/native application, or
shared docs without agreement.

## Environment, commands and Windows handoff

Recorded toolchain: SDK 10.0.404, runtime 10.0.15, Python 3.9.6. Later macOS
audits, including INT-001/INT-002, used SDK 11.0.100 with
`DOTNET_ROLL_FORWARD=Major` because only runtime 11.0.0 is installed; that is not
a reproduction of SDK 10. No SDK pin/package lock exists. Targets: frontend/probe
`net10.0-windows` x64; portable projects `net10.0`; no application packages.
Windows needs x64 .NET 10, Windows 10 build 19041+, compatible GPU/driver, licensed
external engine, and ETW permissions (`asInvoker`). Commands, packaging, and the
Windows checklist: [VALIDATION](./subsystems/VALIDATION.md) and
[PHASE1](./reference/PHASE1.md). Assertion runners use exit codes, not
`dotnet test`. The Win32 probe and synthetic-hotkey smoke test validate neither FG
policy nor capture continuity. Record source/tool/engine versions, OS/GPU/driver/
display, workload PID/HWND/chain attribution, and QPC domain; validate WGC and DXGI
independently.

## INT-002 result: 2026-12-03

Phase 3 (`728bd8b`) was merged and the reconciliation contract implemented under
[D-036](./reference/DECISIONS.md#reconciliation-corrections-2026-12-02) and
[D-037](./reference/DECISIONS.md#int-002-reconciliation-implementation-2026-12-03):

- R-1 and R-3..R-7 are resolved: direct policy-check telemetry reference; the
  holdback is a structural confirmed-latency budget; the confirmed age budget must
  cover holdback + cadence; the provisional budget is explicit; explicit flushing
  is primary with a validated automatic fallback; health/loss publications drain
  before latching/publishing.
- Fresh provisional evidence may protect even over valid confirmed generation, but
  never generates, recovers or raises a target. Recovery requires a new confirmed
  endpoint and a native present after the protective event.
- The independent provisional delivery tolerance (100 ms default) and confirmed
  holdback (1.25 s adapter default) remain separate.

Checks: `153` telemetry, `1370` delivery, `4532` policy, `34` combined; frontend,
probe, policy/integration checks, telemetry-latency, telemetry-perf and the
deterministic `experiments/policy-simulation` build; Windows x64 publish succeeds.
These are managed simulations and packaging checks on macOS, not Windows runtime
evidence. Simulated protective response was 50–175 ms with a valid provisional
view and ~1.5 s confirmed-only under a 1.25 s holdback; recovery was ~1.8 s. Do not
treat those numbers as budgets.

INT-002 changed no production wiring, capture lifecycle or `Lossless.dll`; the
legacy selector remains current application behavior.

### Independent review follow-up: 2026-12-03

An independent review accepted the reconciliation and required three corrections,
implemented in `cb4b338` under
[D-038](./reference/DECISIONS.md#int-002-review-corrections-2026-12-03):

1. Automatic-only ETW delivery (`--flush-ms 0`) is accepted again as a
   confirmed-only diagnostic condition; the provisional view reports
   `AutomaticOnly` with no rate, and the 100 ms tolerance is neither met nor
   widened. The documented flush/buffer/confirmed-delay comparison matrix
   validates.
2. `PolicySettings` now requires the validity horizon to cover
   `MeasurementDelaySeconds + SnapshotSeconds` and the decision budget to fit
   inside `Telemetry.StaleSeconds`; always-stale and unusable-budget configurations
   are rejected while bypass-only and long-window diagnostics stay valid.
3. The protection anchor is the provisional publication's evidence time; repeated
   reads or evaluations cannot advance it, while a new protective publication does.
   Recovery regressions cover overlapping windows, long averaging, zero
   persistence, brief drops, repeated snapshots and settings/target epochs.

Follow-up checks: `153` telemetry, `1396` delivery, `4563` policy, `43` combined;
builds and Windows x64 publish. The simulation adds automatic-only rows (confirmed
protection ~200 ms with no holdback, ~1500 ms with a 1.25 s holdback; a 0 ms
holdback with 100 ms delivery fails closed). Managed simulations only. The branch
remains unmerged and unwired; WIN-001 is the next authorized work.

## Evidence vocabulary

Definitions: [AGENTS](../AGENTS.md#evidence-standards). Never promote a report or
simulation to runtime-verified without the stated Windows/engine conditions.
