# Pure responsiveness policy

**Metadata** — Scope: Phase 3 policy contract and deterministic checks. Status:
historical branch runbook (`728bd8b`), superseded for implementation details by
INT-002 on `development` (delivered via the retired
`integration/telemetry-controller`). Load: policy/tests provenance.
Related: [POLICY](../subsystems/POLICY.md), [INTEGRATION](../subsystems/INTEGRATION.md),
[DECISIONS](./DECISIONS.md), [D-036](./DECISIONS.md#reconciliation-corrections-2026-12-02).

Implemented on `development/phase3-responsiveness-policy`, based on reviewed
`fix/telemetry-measurement-age` at `789e254c5a269d0f39e8819710f5b0765c3f5888`.
The [policy library](../../policy/ResponsivenessPolicy.cs) references only the
portable measurement library. It is not wired into the Windows application.
The existing adaptive/fixed selector and capture restart behavior remain current
application behavior. Phase 4 owns serialized application of verified operations.

**Dated integration note (INT-002).** This runbook describes the pre-reconciliation
branch. The integration branch merges this policy, adds an explicit provisional
protection budget, cross-validates the confirmed budget against the holdback
(R-4), gives the automatic flush timer a validated primary/fallback relationship
(R-6), and adds a protective-only provisional input. The three-argument
`TelemetryFreshness.AtRead` example below no longer compiles: the provisional
budget is required (R-5). Current counts and commands live in
[VALIDATION](../subsystems/VALIDATION.md); the contract lives in
[POLICY](../subsystems/POLICY.md).

## Measurement validity versus decision suitability

Each evaluation captures one monotonic read time and first calls the unchanged
[read-time freshness guard](../../telemetry/TelemetryFreshness.cs), using
`TelemetryOptions.StaleSeconds`. Measurement failures remain explicit invalid
states, never numeric zero. The policy separately checks expected target identity,
health, full selected-window coverage, attribution, finite rate, clock domain,
and the selected window's configured duration.

`PolicySettings.MaximumMeasurementAgeSeconds` is required: there is no implicit
production controller-age default. Both `readTime - MeasurementTimestamp` and
the advancing native last-event age must fit this independent budget. A valid
measurement can produce `MeasurementTooOld`; its validity and stored rates are
preserved. An expired measurement instead fails the existing validity guard.
Increasing the controller-age budget cannot override the independently configured
measurement validity limit.

Assessment reports endpoint age, native last-event age, and endpoint age plus
selected-window lookback. These describe evidence age, not an end-to-end response
guarantee. Windows delivery, averaging/threshold delay, publication/evaluation
scheduling and eventual native application all contribute to protective response.
The collector's experimental 1.25s allowance is not endorsed for production.
Choosing a shorter policy budget can intentionally leave it bypassed throughout
an otherwise valid delayed stream; widening the budget requires response evidence.

## Settings and state

The caller provides complete immutable `PolicySettings`, previous `PolicyState`,
snapshot, monotonic clock, explicit user intent and expected target identity.
There is no timer, shared mutable profile, Windows dependency or native call.
Evaluation returns immutable next state, reason, optional requested output FPS
and measurement assessment. The application must serialize future invocations
and settings replacement; this library does not solve Phase 4 concurrency.

All policy numbers are finite and bounded. FPS bounds (1..1000), policy multiplier
bounds (1..10), durations (0..60s, with a positive age budget) are managed safety
limits, not accepted native ranges. Fractional caps are abstract calculations;
there is no native conversion, rounding, profile submission or acknowledgment.
Recovery boundaries must leave a nonempty eligible band. Recovery observation
gaps must be at least the configured publication cadence. Enumerated window and
intent values are validated. Invalid settings throw before producing new state.

| Condition, in precedence order | Desired policy result |
|---|---|
| User stopped or paused | Corresponding inactive policy state; clear recovery evidence |
| Missing/invalid/mismatched telemetry, clock fault, or unsuitable age | Bypass; clear recovery evidence |
| Native FPS below the minimum | Immediate protective bypass, ignoring ordinary dwell |
| Native FPS at or above target | Bypass unnecessary interpolation |
| Maximum effective multiplier equals one | Bypass; never submit native multiplier one |
| Recovering outside the narrower recovery band | Remain bypassed; clear recovery evidence |
| Recovering without persistence or dwell | Remain bypassed with a specific waiting reason |
| Eligible generation | Request `min(target FPS, native FPS * maximum multiplier)` |

While generating, the request is recalculated on every suitable evaluation,
including when the nominal mode is unchanged. Exact minimum FPS is eligible;
the low recovery boundary is inclusive and the saturation recovery boundary
exclusive. Stop/pause produce no automatic activation request. A bypass is a
desired FG state, never a request to stop/restart capture. Missing telemetry
chooses conservative desired bypass rather than inferring low FPS.

Recovery persistence uses advancing measurement endpoints **and newly observed
native activity**, reconstructed from publication timestamp and last-event age
rounded to whole clock ticks. Repeated reads, renewed publications of the
same endpoint, or advancing windows containing only the same old native activity
cannot finish recovery. An excessive gap between qualifying endpoints starts a
new recovery interval. Completing dwell also requires an advancing qualifying
observation; replaying previously sufficient evidence cannot trigger recovery.
Unsuitable/invalid evidence and protective bypass reset
recovery. Settings or target changes create a new policy epoch; stop/pause clears
pending recovery. Clock reversal and regressing endpoints fail conservatively.
Only explicit running intent can begin recovery again.

`TelemetryOptions` keeps windows, cadence, validity age, delivery allowance, ETW
flush request and resource bounds configurable at the measurement/adapter
constructor boundary.
The policy selects short/medium/long and configures age, recovery, gap and dwell
independently. These programmatic settings are experiment inputs; no CLI/runtime
configuration interface is added in Phase 3. The Windows ETW session now takes
`EtwFlushSeconds` from these options (integer 1..60s, a managed application bound),
preserving the existing one-second default. A flush request is not a delivery bound.
No timing value here is a validated production response budget.

## Deterministic verification

Validation on macOS ARM64 with SDK 10.0.404/runtime 10.0.15, Release: all **4449**
policy assertions and all **153** telemetry assertions pass (150 existing, three
new flush-option validation cases). Policy,
telemetry, check projects and the Windows application build with zero
warnings/errors. All 132 relative links across root/shared documentation resolve;
whitespace review passes. No Windows or native runtime was executed.

Use .NET 10 and the executable assertion projects, not `dotnet test`:

```sh
dotnet build tests/policy-checks -c Release
dotnet run --project tests/policy-checks -c Release --no-build
dotnet build tests/telemetry-checks -c Release
dotnet run --project tests/telemetry-checks -c Release --no-build
```

The [checks](../../tests/policy-checks/Program.cs) cover configuration, fractional
abstract caps, threshold boundaries, both recovery bands, target saturation,
cap one, per-evaluation target recalculation, full-window selection, measurement
validity versus age suitability, exact freshness boundaries, stale and quiet
streams, clock faults, target/settings changes, manual stop/pause, persistence,
dwell, transient drops, stalls, old intervals, repeated reads/publications and
repeated native activity. Integration simulations feed raw event timestamps into
the real aggregator with delayed/burst delivery and faster repeated policy reads.
Arrivals behind a published endpoint produce measurement failure, not low FPS.

Simulated native activity is 100 presents/s, drops to 20 at 3000ms, and returns
to 100 at 5000ms. The short window is 250ms, publication 100ms, controller reads
10ms, controller age budget 500ms, recovery persistence 300ms and maximum evidence
gap 200ms. Delivery timestamps round up to burst boundaries. Results are scenario
observations, not release budgets or measurements of input latency:

| Callback delay | Burst interval | Measurement allowance | First low-FPS bypass decision after drop |
|---|---|---|---|
| 0ms | 10ms | 0ms | 200ms |
| 150ms | 10ms | 200ms | 400ms |
| 100ms | 100ms | 200ms | 400ms |
| 250ms | 100ms | 350ms | 600ms |
| 1250ms | 100ms | 1400ms | Always unsuitable; no generation request |

The final scenario uses a larger collector allowance to accommodate delivery
tails while retaining the much smaller controller budget. It demonstrates the
separate contracts; it does not validate the current 1.25s allowance.

Windows acceptance remains pending. Follow the
[delivery-age and response investigation](./PHASE2_TESTING.md#delivery-age-and-drop-response-investigation),
record engine hash/version and Windows/GPU/workload conditions, and validate WGC
and DXGI independently. Establish budgets before tuning or enabling this policy.
Native accepted values, strict multiplier enforcement, capture-preserving bypass,
actuation ordering, pacing, overhead and input latency remain unproven.
