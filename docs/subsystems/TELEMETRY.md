# Telemetry subsystem

**Metadata** — Scope: ETW FPS measurement and delivery. Status: main legacy path
current; integrated collector unmerged on `integration/telemetry-controller`.
Load: telemetry/measurement tasks. Verified 2026-12-02 at the commits below.
Related: [ARCHITECTURE §3](../reference/ARCHITECTURE.md#3-fps-monitoring-and-telemetry),
[BRANCH_AUDIT](../reference/BRANCH_AUDIT.md),
[reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md),
[VALIDATION](./VALIDATION.md), [Phase 2 runbook](../reference/PHASE2_TESTING.md),
[low-latency runbook](../reference/TELEMETRY_LATENCY.md).

## Current main behavior

[EtwFps.cs](../../openls/EtwFps.cs) enables `Microsoft-Windows-DXGI`, keyword
`0x2`, level 5, and counts event ID 42. A dedicated thread consumes events; counts
are accumulated per PID and sampled every 250 ms into locked rings. `Ring.Rate`
uses count difference over elapsed sample time. The default five-second window
holds 20 slots (~4.75 s when full); a rate is available after two samples.

| Console metric | Meaning |
|---|---|
| Real/native FPS | Present starts by the target window's owning process |
| Generated/output FPS | Present starts by the frontend process |
| Effective multiplier | Output rate / native rate |

Output FPS includes native-derived and interpolated presentations; it is not a
synthetic-frame count. Present starts do not prove display, distinct content,
capture consumption, or latency.

Source-verified main limitations:

- All swap chains in a PID are aggregated; child renderers, Electron/browser GPU
  subprocesses, isolated chains, Vulkan/OpenGL, and displayed-frame timing remain
  unsupported or unattributed.
- Normal counting filters event ID without provider identity.
- Averaging uses `DateTime.UtcNow` at sampling time even though QPC is requested.
- No freshness, health, full-window, loss, or event-age reporting.
- PID histories are not removed/reset.
- If `ProcessTrace` exits, `Running` stays set and unchanged counts can look like
  zero game FPS. Trace failure must not become a numeric zero.
- Fixed session name `openlsFps` can interfere with another instance.
- `asInvoker` does not grant ETW privileges; on session failure FPS and auto-FG are
  disabled while hotkeys/scaling remain.

## Integrated collector (INT-001 branch, not merged to main)

`integration/telemetry-controller` (from `origin/main` `be23501`) contains the
Phase 2 telemetry, the measurement-age fix and the low-latency collector:

| Merge | Source | Content |
|---|---|---|
| `74ac748` | `789e254` (`fix/telemetry-measurement-age`, contains Phase 2 `2e2ef97`) | Portable single-writer aggregator, bounded handoff, immutable windows, health/loss/identity, read-time endpoint and event-age guards |
| `82399a1` | `bd7c4f4` (`development/low-latency-telemetry`) | Explicit flush/query worker, measurement owner, bounded reordering, provisional delivered-count view, delivery checks and diagnostics utility |

Behavior on that branch: immutable 250 ms/1 s/5 s confirmed windows and 100 ms
confirmed publication; raw-QPC event timestamps; process/target generations;
provider filtering; explicit health/loss/validity; uniquely owned ETW sessions.
The age fix adds read-time endpoint age and advancing per-stream event age
(default 2 s freshness, including the experimental 1.25 s confirmed holdback).

Collector configuration on the branch is a single `DeliveryOptions` contract:
`ExplicitFlushMilliseconds = 20` (0 disables explicit requests),
`DrainMilliseconds = 10`, `ProvisionalPublishMilliseconds = 25`,
`MaximumDeliverySeconds = 0.1`, `BufferKilobytes = 64`, diagnostics off. The
automatic ETW `FlushTimer` remains one second.
`DeliveryOptions.Validate(TelemetryOptions)` validates both records together;
confirmed holdback (`MeasurementDelaySeconds`, adapter default 1.25 s) and
provisional delivery tolerance (`MaximumDeliverySeconds`, default 0.1 s) stay
independent per [D-036](../reference/DECISIONS.md#reconciliation-corrections-2026-12-02).
No policy or controller consumes the provisional view on this branch.

The moved runbooks are now local references:
[Phase 2](../reference/PHASE2_TESTING.md) (branch provenance `789e254`) and
[low-latency delivery](../reference/TELEMETRY_LATENCY.md) (provenance `bd7c4f4`).

## Reconciliation items

From the [historical reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md),
with the 2026-12-02 correction:

- **R-2 corrected:** `MaximumDeliverySeconds` (provisional delivery tolerance) and
  `MeasurementDelaySeconds` (confirmed holdback) are independent contracts. A
  100 ms provisional tolerance can coexist with a 1.25 s confirmed holdback; do
  not widen the provisional tolerance to match the holdback.
- R-3: the confirmed endpoint is a fixed holdback that flushing cannot shorten;
  treat it as a confirmed-latency budget, not a delivery measurement.
- R-5: `AtRead` keeps a silent provisional-age default (`0.1 s`). The integrated
  adapter passes `DeliveryOptions.MaximumDeliverySeconds` explicitly; a policy
  consumer must pass its own budget or use a confirmed-only view. Deferred to
  INT-002.
- R-6: Phase 3's integer `EtwFlushSeconds` and the low-latency explicit
  millisecond flush overlap. The collector branch has no `EtwFlushSeconds`; it
  uses explicit 20 ms requests with a fixed one-second automatic fallback.
  Primary/fallback ownership remains an INT-002 requirement; neither setting is
  evidence of callback completion.
- R-7: health/loss publication advancing the confirmed endpoint needs an explicit
  drain-before-publish ordering test. Deferred to INT-002.

Fresh provisional observations may protectively request bypass ahead of older
confirmed observations even when those confirmed observations remain valid. They
never authorize recovery, generation, or increased output targets. Recovery
requires sufficiently new confirmed evidence following the protective event. A
controller must not consume provisional data until this precedence is implemented
and tested. See [D-036](../reference/DECISIONS.md#reconciliation-corrections-2026-12-02).

## Verification

Managed assertion counts by branch: Phase 2 `126`; age fix `150`; low-latency
`150` telemetry + `1358` delivery. INT-001 reproduced `PASS: 150` telemetry and
`PASS: 1358` delivery on `integration/telemetry-controller` (no Phase 3 merge, so
the `153` telemetry count does not apply). The reconciliation review re-ran `150`
on the age fix, `153` on Phase 3, `150 + 1358` on low-latency, and
`153 + 1358 + 4449` on a trial merge. Counts are branch-specific, not additive
baselines. Commands and Windows acceptance gates are in [VALIDATION](./VALIDATION.md).
Simulations and macOS benchmarks do not establish Windows delivery latency, ETW
attribution, or input latency.

## Change rules

1. Treat rates as present-rate estimates with health, freshness, attribution, and
   warmup; never infer zero game FPS from trace failure.
2. Keep event-time windows immutable and monotonic; no partial-window rates.
3. Preserve the confirmed/provisional boundary and its uncertainty.
4. Bound queues, history, and buffers; fail closed on loss, ambiguity, and clock
   faults.
5. Validate all timing options together, including relationships between windows,
   cadence, delivery allowance, and freshness.
6. On Windows, validate WGC and DXGI independently and record engine, OS, GPU,
   driver, display, workload, and QPC conditions.
