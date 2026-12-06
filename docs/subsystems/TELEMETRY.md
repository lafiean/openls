# Telemetry subsystem

**Metadata** — Scope: ETW FPS measurement and delivery. Status: main legacy path
current; integrated collector consolidated on `development`, reconciled with policy
by INT-002; first-fault diagnostics integrated and physically qualified but
acceptance blocked. Load: telemetry/measurement tasks. Verified 2026-12-06 at
[PROJECT_STATE](../PROJECT_STATE.md).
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

## Integrated collector (INT-001 branch, not on main)

The retired `integration/telemetry-controller` branch (from `origin/main`
`be23501`; content on `development`) contains the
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
`MaximumDeliverySeconds = 0.1`, `BufferKilobytes = 64`, diagnostics off.
`TelemetryOptions.EtwFlushSeconds` (integer 1..60 s, default 1) is the automatic
ETW `FlushTimer`. `DeliveryOptions.Validate(TelemetryOptions)` validates both
records together: explicit millisecond flushing is the primary path and the
automatic timer is the fallback. Disabling explicit flushing (`--flush-ms 0`) is a
supported confirmed-only diagnostic mode: the provisional view reports
`AutomaticOnly` with no number and `Unavailable` confidence, and its 100 ms
tolerance is neither met nor widened (R-6 review correction). Confirmed holdback
(`MeasurementDelaySeconds`, adapter default 1.25 s) and provisional delivery
tolerance (`MaximumDeliverySeconds`, default 0.1 s) stay independent per
[D-036](../reference/DECISIONS.md#reconciliation-corrections-2026-12-02); the
holdback is structural and flushing cannot shorten it (R-3).

`TelemetryFreshness.AtRead` now requires both freshness budgets explicitly:
the confirmed measurement-validity age and the provisional age. The silent 0.1 s
provisional default was removed (R-5), so every consumer states its own contract.
Policy consumption on the integration branch passes its validated
`MaximumProvisionalAgeSeconds` and uses provisional numbers only for protection;
confirmed recovery never depends on the fast view.

The moved runbooks are now local references:
[Phase 2](../reference/PHASE2_TESTING.md) (branch provenance `789e254`) and
[low-latency delivery](../reference/TELEMETRY_LATENCY.md) (provenance `bd7c4f4`).

## First-fault diagnostics (opt-in)

**Status:** integrated diagnostic aid at `9880fe6` from synchronized
`development` `38d74f6`; source-reviewed, cross-built and qualified by the
isolated R3 diagnostic harness. The exact isolated
patch (SHA-256
`6afb4009d57d6565cf85dd7c4ba15729ae5ac6900a496a48ab24f79a9f638be2`, base
`d630bfe`) was reviewed and integrated unchanged; a fresh replay reproduced all
45 pinned source hashes. It is opt-in with `--etw-first-fault` and does not
change production health, validity, delivery accounting, policy or native
behavior.

Design:

- A session scope spans target changes. Measurement scopes are created at
  `DeliveryMeasurements.Begin` and identified by the target generation; the last
  eight scopes are retained in a fixed ring with an eviction count.
- Each scope reserves one first slot atomically and keeps eight later slots.
  A first reservation wins by `Interlocked` order, not physical ETW/GPU order.
  Attempts beyond nine are counted by reason and never replace a retained
  record. Session plus retained epochs therefore hold at most 81 records.
- Producers reserve before constructing evidence, never wait/spin, never format
  JSON and never call an output sink. JSON and stderr work run on one dedicated
  background worker, normally once per second; lifecycle status is coalesced.
- Evidence separates exact event-site fields from later observations. Null means
  unavailable, never zero. Raw `EventsLost`, `LogBuffersLost` and
  `RealTimeBuffersLost` keep their QUERY time and are not a delta or a PID/swap
  chain attribution. A latest-status observation can postdate a fault.
- `TraceLoss`, queue overflow, late/equal events, pending/fast/confirmed
  capacity, clock, permission, trace/control, resource-budget and unavailable
  target reasons are distinct. A FLUSH access-denied diagnostic is labeled
  permission while retaining its existing trace-failure health behavior.
- Disabled mode creates no journal and supplies no measurement fault delegate;
  the healthy collection path adds no diagnostic allocation. A zero-loss QUERY,
  a later callback, a new epoch or a `Running` status does not clear a loss latch
  and is not recovery.

Output is on **stderr** only, prefixed `etw-first-fault-schema:`,
`etw-first-fault-status:`, `etw-first-fault:` and `etw-first-fault-omitted:`.
`--fps-line` and ordinary application reporting stay on stdout. The sink is
best effort: an exception stops the worker without changing application or
telemetry health; disposal waits at most 100 ms; a blocked stderr consumer can
outlive shutdown. Query tuples allocate at query cadence and retained faults
allocate once, so this is not a measured production cost budget. Absence of an
emitted fault is not proof of healthy collection.

Evidence on the build host (macOS ARM64, SDK 11.0.100, runtime 11 via
roll-forward): `148` first-fault checks (20/20 repeated concurrency runs),
`153` telemetry, `1396` delivery, `250` controller, `43` combined and `4563`
policy checks pass; the Windows-target Release cross-build is 0 warnings/0
errors. A self-contained `win-x64` diagnostic package was staged from exact
commit `9880fe6` (194 app files, `Microsoft.NETCore.App` 10.0.15, no PDB or
`Lossless.dll`), manifest SHA-256
`890f420d4a56327a70994c386da3663b4c4027f08bd40b6337cffac111ec76a9`, archive
SHA-256 `e0e518d7c5cbc89649a1cd51bb0b570014e1491461da421f3cbcc7a4a4fb0e73`.
No Windows execution was performed for that package integration; the separate R3
qualification below reports later Windows deterministic and physical results. The
package is a different application identity from the `4a920f7`
S2 package and is not covered by that manifest or harness gate.

The isolated preactivation correction patches were originally pinned at
`d630bfe` and touch `DeliveryMeasurements.cs`, `Telemetry.cs` and `EtwFps.cs`; an
independent correction review re-verified the pinned sources, produced reviewed
rebased patches against `9880fe6`/`7bfb42a` and a self-contained observer-only
package, and found no production-path edit. They remain **not integrated** and
were not executed. Preactivation physical use remains a separate operator
authorization: see `artifacts/etw-first-fault-diagnostics/PHYSICAL-QUALIFICATION.txt`
and the S2 compatibility plan in
`artifacts/etw-first-fault-diagnostics/integration-9880fe6/S2-COMPATIBILITY-PLAN.md`.
First-fault physical qualification is recorded below.

## First-fault physical qualification (2026-12-05/06)

The isolated release `phase4-s2-first-fault-harness-9880fe6-r3` overlays the exact
`9880fe6` application on the byte-preserved `f9ad474` harness. It verifies a
`571/571` payload manifest, `42/42` + `71/71` + `124/124` deterministic suites on
the build host, and the same suites reported passing under Windows PowerShell 5.1
at `053049`. The physical stable-45 Disabled/Enabled pair is `0/2` acceptance with
pair comparability `1/1`; 23 files are preserved under the shared results name
`phase4-s2-first-fault-9880fe6-r3`.

In the Enabled trial the first retained fault has epoch `0`, request generation
`0`, window `0` and no bound target, with `EventsLost=8`, `LogBuffersLost=0`,
`RealTimeBuffersLost=0` and queue drops `0`. Its first reservation QPC
`1066914729690` precedes a later observed callback QPC `1066919952932` by about
`522 ms`. That ordering alone does **not** prove the root cause or identify the
lost event. The shared raw directory is unavailable on the current build host, so
the preserved hash/handoff is the available evidence. This is reported physical
diagnostic evidence, not telemetry acceptance, adoption, continuity or latency.

The preserved engine-free, capture-free observer run
`preactivation-stable45-20261205T044615` lost `32` events in its first
`ControlTrace(QUERY)` after a `30.6742 ms` post-`Start` window, with buffers lost,
queue drops, flush errors, diagnostic drops and late deliveries at `0`; it exited
`4` on its identity gate. The same production startup order produced `21/21`
zero-loss matrix runs at `27d186d`, so a startup-order cause is not established.
A bounded engine-free comparison is implemented under ignored
`artifacts/etw-startup-experiment/` and has not run on Windows.

## Windows delivery evidence: reported 2026-12-04

Operator-reported Windows runtime observations from the physical gaming PC
(engine DLL `3.2.2.0`, RX 6700 XT; not rerun on the build host). Keep them scoped
to the stated configuration and label them as single-run observations, not release
budgets.

- `--flush-ms 20`, 64 KiB buffers, 1250 ms confirmed holdback, 50 s: confirmed
  median 60 FPS; `1874` healthy windows, `1816` confirmed windows and `1865`
  provisional views available; `2997` event-to-callback observations with median
  32 ms, p95 42 ms, p99 45 ms and maximum 46.7958 ms; zero ETW loss, buffers lost,
  queue drops or late deliveries.
- Automatic-only (`--flush-ms 0`): at the 1250 ms holdback one late event was
  rejected with maximum 1991.7483 ms; at the 2500 ms holdback one late event was
  rejected with maximum 2835.0625 ms. Both had zero ETW/queue losses. The 2500 ms
  holdback exceeds the default 2 s freshness horizon and is diagnostic only.
- Negative automatic-only evidence is preserved. No production tolerance was
  weakened, and the 100 ms provisional tolerance remains independent of the
  confirmed holdback.

These observations do not close Q-024 or establish input latency, GPU cost, or
general engine behavior. Repeat under controlled idle/CPU/GPU/competing-ETW load
before treating any figure as a budget.

## Reconciliation items

From the [historical reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md),
with the 2026-12-02 correction:

- **R-2 corrected:** `MaximumDeliverySeconds` (provisional delivery tolerance) and
  `MeasurementDelaySeconds` (confirmed holdback) are independent contracts. A
  100 ms provisional tolerance can coexist with a 1.25 s confirmed holdback; do
  not widen the provisional tolerance to match the holdback.
- **R-3 resolved (INT-002).** The confirmed endpoint is a fixed structural holdback
  that flushing cannot shorten. It is documented and tested as a confirmed-latency
  budget, separate from the delivery tolerance; a legal budget must cover it (R-4).
- **R-5 resolved (INT-002).** `AtRead` no longer has a provisional-age default:
  `maximumProvisionalAgeSeconds` is required, the policy passes its validated
  separate budget, and zero/non-finite budgets are rejected.
- **R-6 resolved and corrected by review.** `EtwFlushSeconds` is merged into the
  collector and validated with `DeliveryOptions`: explicit flushing is primary and
  the automatic timer is the fallback. Automatic-only operation is accepted as a
  confirmed-only diagnostic condition (the documented `--flush-ms 0` Windows
  comparison); the collector publishes `ProvisionalStatus.AutomaticOnly` with no
  rate, so it never claims the 100 ms provisional tolerance was met. The tolerance
  is not widened. Neither value is evidence of callback completion.
- **R-7 resolved (INT-002).** Health and loss publications now freeze one endpoint,
  drain the eligible pending records while the epoch is healthy, then latch and
  publish at that same endpoint. A regression test asserts no eligible record is
  stranded or converted into loss, and that a failed epoch never advances its
  endpoint over undrained records.

Fresh provisional observations may protectively request bypass ahead of older
confirmed observations even when those confirmed observations remain valid. They
never authorize recovery, generation, or increased output targets. Recovery
requires sufficiently new confirmed evidence following the protective event. This
precedence is implemented and tested on the integration branch; see
[D-036](../reference/DECISIONS.md#reconciliation-corrections-2026-12-02) and
[INTEGRATION](./INTEGRATION.md).

## Verification

Managed assertion counts by branch: Phase 2 `126`; age fix `150`; low-latency
`150` telemetry + `1358` delivery; Phase 3 `153` telemetry + `4449` policy. INT-001
reproduced `150` telemetry and `1358` delivery before Phase 3. After the INT-002
merge, `integration/telemetry-controller` reproduced `153` telemetry, `1370`
delivery (three R-6 assertions and R-7 regression checks added), `4532` policy, and
`34` combined telemetry/policy checks. The INT-002 review follow-up adds the
automatic-only diagnostic contract, the stale-horizon policy check and recovery
anchor regressions: `153` telemetry, `1396` delivery, `4563` policy and `43`
combined. The `9880fe6` first-fault integration adds `148` production-linked
checks and the R3 diagnostic harness adds `42/42` + `71/71` + `124/124`
deterministic checks. Counts are branch-specific, not additive baselines.
Commands and Windows acceptance gates are in [VALIDATION](./VALIDATION.md).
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
