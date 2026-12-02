# Telemetry subsystem

**Metadata** — Scope: ETW FPS measurement and delivery. Status: main legacy path
current; replacement unmerged. Load: telemetry/measurement tasks. Related:
[ARCHITECTURE §3](../reference/ARCHITECTURE.md#3-fps-monitoring-and-telemetry),
[BRANCH_AUDIT](../reference/BRANCH_AUDIT.md),
[reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md),
[VALIDATION](./VALIDATION.md).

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

## Unmerged replacement (Phase 2, age fix, low-latency)

These paths exist only on descendants of `origin/development/phase2-fps-telemetry`
(`2e2ef97`), `origin/fix/telemetry-measurement-age` (`789e254`), and
`origin/development/low-latency-telemetry` (`bd7c4f4`). Do not diagnose main's
legacy defects as unchanged on those branches.

Phase 2 replaces rings with a portable single-writer aggregator, bounded SPSC
event handoff, immutable full windows (250 ms/1 s/5 s), monotonic raw-QPC
timestamps, process/target generations, provider filtering, explicit health/loss/
validity, and uniquely owned ETW sessions. Windows uses process aggregates;
per-chain statistics are unavailable. The age fix adds read-time endpoint and
advancing per-stream event-age guards (default 2 s freshness includes the
experimental 1.25 s holdback). Low-latency adds bounded reordering, a separate
provisional delivered-count view, explicit 20 ms flush/query requests, 10 ms owner
waits, 25 ms provisional and 100 ms confirmed publication, optional histograms,
and a standalone comparison utility. Confirmed data retains the 1.25 s holdback.

Canonical branch runbooks (commit-pinned):
[Phase 2](https://github.com/lafiean/openls/blob/789e254c5a269d0f39e8819710f5b0765c3f5888/docs/PHASE2_TESTING.md),
[low-latency](https://github.com/lafiean/openls/blob/bd7c4f4cbb207cae02f8d623f85776f5740c2ee9/docs/TELEMETRY_LATENCY.md).
They remain authoritative at those commits; do not copy them into main before the
branch is merged.

## Reconciliation items

From the [historical reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md),
with the 2026-12-02 correction:

- **R-2 corrected:** `MaximumDeliverySeconds` (provisional delivery tolerance) and
  `MeasurementDelaySeconds` (confirmed holdback) are independent contracts. A
  100 ms provisional tolerance can coexist with a 1.25 s confirmed holdback; do
  not widen the provisional tolerance to match the holdback.
- R-3: the confirmed endpoint is a fixed holdback that flushing cannot shorten;
  treat it as a confirmed-latency budget, not a delivery measurement.
- R-5: `AtRead` has a silent provisional-age default.
- R-6: automatic and explicit flush controls overlap.
- R-7: health/loss reports advance the confirmed endpoint as a side effect.

Fresh provisional observations may protectively request bypass ahead of older
confirmed observations even when those confirmed observations remain valid. They
never authorize recovery, generation, or increased output targets. Recovery
requires sufficiently new confirmed evidence following the protective event. A
controller must not consume provisional data until this precedence is implemented
and tested. See [D-036](../reference/DECISIONS.md#reconciliation-corrections-2026-12-02).

## Verification

Managed assertion counts by branch: Phase 2 `126`; age fix `150`; low-latency
`150` telemetry + `1358` delivery. The reconciliation review re-ran `150` on the
age fix, `153` on Phase 3, `150 + 1358` on low-latency, and `153 + 1358 + 4449` on
a trial merge. Counts are branch-specific, not additive baselines. Commands and
Windows acceptance gates are in [VALIDATION](./VALIDATION.md). Simulations and
macOS benchmarks do not establish Windows delivery latency, ETW attribution, or
input latency.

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
