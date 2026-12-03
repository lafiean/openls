# Policy and controller subsystem

**Metadata** — Scope: adaptive FG selection and responsiveness policy. Status:
legacy logic current on main; pure policy integrated with the collector on
`integration/telemetry-controller` (INT-002), not merged to main. Load:
policy/controller tasks. Related: [ARCHITECTURE §4/§9](../reference/ARCHITECTURE.md#4-existing-automatic-and-adaptive-logic),
[DECISIONS](../reference/DECISIONS.md), [ROADMAP Phase 3–4](../reference/ROADMAP.md),
[INTEGRATION](./INTEGRATION.md), [TELEMETRY](./TELEMETRY.md).

## Legacy behavior on main

[AutoFrameGen.cs](../../openls/AutoFrameGen.cs) chooses adaptive/fixed LSFG3 from a
long process-present estimate, nominally once per second with a 20 s dwell.
Defaults from normal CLI startup: threshold 60, band 5, target 144, five-second
averaging. The options record independently defaults threshold to 72; startup
passes 60, a maintenance inconsistency.

| Current mode | Condition | Action |
|---|---|---|
| Adaptive | Source below 55 FPS | Enter fixed |
| Fixed | Source at least 65 FPS | Enter adaptive |
| Either | Source unavailable | Hold current |
| Either | Minimum dwell not elapsed | Hold current |

On entry to fixed, x3 is chosen when `source * 3 <= target + band`, otherwise x2,
unless pinned. The band is used both for hysteresis and permitted target overshoot.
A switch is an off/apply/on capture restart spread over three one-second ticks; a
failed reactivation only logs. This is not seamless and is not the proposed
latency policy.

Source-verified gaps: low native FPS still receives FG (no eligibility floor);
no automatic low/high-FPS bypass; no maximum effective multiplier; fixed x2/x3 is
not recalculated while remaining fixed; initial profile is adaptive before valid
telemetry; dwell is not continuous persistence; paused status is eligible; refresh
is logged but not used; parsed `--fg-target` is not applied to the initial profile
and can remain unapplied; timer evaluations can overlap; pending automatic
reactivation can conflict with manual stop; optimistic activation can overwrite a
callback result; shutdown does not await timer callbacks.

## Integrated pure policy (INT-002 branch)

[policy/ResponsivenessPolicy.cs](../../policy/ResponsivenessPolicy.cs) references
only the portable telemetry library. It has no timer, shared profile, Windows
dependency, or native call. Inputs: complete immutable settings, previous state,
measurement snapshot, monotonic clock, explicit user intent, and expected target
identity. Outputs: next state, reason, optional requested output FPS, and
measurement assessment. It is not wired into the frontend.

Policy numbers are managed safety bounds, not native accepted ranges: FPS 1..1000,
policy multiplier 1..10, durations 0..60 s with a positive age budget. Fractional
caps are abstract calculations with no native conversion or acknowledgment.
Recovery bands must leave a nonempty eligible band; recovery gaps must be at least
the publication cadence. Invalid settings throw before new state.

The settings contract now requires two independent freshness budgets:

- `MaximumMeasurementAgeSeconds` (confirmed suitability) must be at least
  `Telemetry.MeasurementDelaySeconds + Telemetry.SnapshotSeconds` (R-4). A
  configuration that cannot cover the structural holdback plus one cadence can
  never leave bypass and is rejected instead of looking legitimate.
- `MaximumProvisionalAgeSeconds` is explicit, positional and validated; there is no
  silent default (R-5). It is independent of the confirmed budget and of the
  confirmed holdback (D-036). It is applied by `TelemetryFreshness.AtRead` together
  with the collector's delivery/loss gates.
- The decision budget must also be compatible with the measurement validity
  horizon (`Telemetry.StaleSeconds`): `StaleSeconds >= MeasurementDelaySeconds +
  SnapshotSeconds` and `MaximumMeasurementAgeSeconds <= StaleSeconds` (review
  correction). Otherwise every confirmed window is already stale at read time, or
  the policy declares an age the collector will never accept. Explicit bypass-only
  settings (for example multiplier one) and documented long-window diagnostics stay
  valid when their horizon covers the holdback.

### Desired precedence

| Order | Input | Desired result |
|---|---|---|
| 1 | User stopped/paused | Inactive state; clears recovery evidence and the protection anchor |
| 2 | Clock domain fault/reversal | Bypass; no decision from unreadable time |
| 3 | Fresh provisional native FPS below minimum (`Available` only) | Protective bypass (`ProvisionalProtection`); may override still-valid confirmed generation; never requests output |
| 4 | Missing/invalid/mismatched confirmed telemetry | Bypass (`TelemetryUnavailable`), even when provisional looks healthy |
| 5 | Confirmed measurement unsuitable by age | Bypass (`MeasurementTooOld`) |
| 6 | Confirmed native FPS below minimum | Protective bypass (`BelowNativeFloor`) |
| 7 | Confirmed native FPS at or above target | Bypass unnecessary interpolation |
| 8 | Maximum effective multiplier equals one | Bypass; never submit native multiplier one |
| 9 | Recovering outside narrower band, without persistence/dwell | Remain bypassed with waiting reason |
| 10 | Recovering after a protective event without newer confirmed evidence | Remain bypassed (`ProtectionRecoveryPending`) |
| 11 | Eligible generation | Request `min(target FPS, native FPS * maximum multiplier)` |

While generating, the request is recalculated every suitable evaluation, including
when the nominal mode is unchanged. Exact minimum FPS is eligible; the low recovery
boundary is inclusive and the saturation recovery boundary exclusive. A bypass is
a desired FG state, never a request to stop/restart capture. Missing telemetry
chooses conservative desired bypass, not inferred low FPS; a failed trace is never
a numeric zero.

### Provisional protection and post-event recovery (D-036)

A fresh provisional observation whose available native rate is below the minimum
native FPS latches a protective event: the desired mode becomes bypassed and any
in-flight recovery evidence is cleared. This is allowed even while confirmed
evidence remains valid and suitable — precedence is by freshness and purpose, not
by the confirmed/provisional label. An available provisional number can still
undercount missing tail events; undercounts may justify conservative protection,
never recovery or increased generation.

Provisional evidence never independently authorizes generation, recovery, or an
increased output target. It is not substituted into the request formula, and it
cannot rescue an unavailable confirmed window or a confirmed floor breach. Reads
with a fault, delivery uncertainty, stale loss check, expired provisional budget,
or a mismatched target are ignored.

Each protective observation records the **provisional publication's evidence
time** (not the evaluation time) and the then-visible confirmed endpoint. Repeated
reads or evaluations of the same provisional publication therefore cannot advance
the anchor; only a new protective publication does, monotonically. This mirrors
the recovery rule that observation time is never evidence (D-038). Recovery afterwards
requires all of:

- an advancing confirmed endpoint strictly newer than the protection endpoint, and
- a last observed native present event newer than the protection anchor, and
- the normal advancing-evidence persistence, gap and dwell rules.

Automatic-only delivery (`--flush-ms 0`) never supplies provisional evidence: the
view is `AutomaticOnly` with no rate, so protection comes only from confirmed
evidence.

Pre-event confirmed endpoints and pre-event native activity can never complete
recovery, even if they remain within the confirmed age budget. Repeated reads or
publications of the same snapshot cannot satisfy persistence. Manual stop/pause, a
settings change and a target replacement create a new epoch and clear the anchor;
on resume the ordinary recovery evidence rules apply again.

Threshold oscillation is bounded by this latch: alternating provisional protection
moves the anchor forward and keeps the desired mode bypassed, so generation can
only resume after post-anchor confirmed evidence has persisted. A severe drop during
active generation is therefore a bypass on the next fresh provisional observation,
not a confirmed-holdback delay.

## Integration constraints

- INT-001 integrated the collector; INT-002 merged Phase 3 `728bd8b` onto
  `integration/telemetry-controller`, resolved R-1/R-3..R-7 and added the
  protective-only provisional input. The branch is **not merged to main**.
- The policy consumes `ProvisionalMeasurement` only through the freshness guard and
  only for protection. Confirmed-only recovery evidence is preserved.
- The provisional delivery tolerance (`DeliveryOptions.MaximumDeliverySeconds`,
  100 ms default) and the confirmed holdback (`TelemetryOptions.MeasurementDelaySeconds`,
  1.25 s adapter default) remain independent. Do not widen the provisional tolerance
  to match the holdback.
- Native actuation, strict cap enforcement, capture-preserving bypass, and Windows
  response budgets remain Phase 4/6 gates; policy output is not native evidence.

## Verification

On `integration/telemetry-controller` after the INT-002 review follow-up: `4563`
policy checks and `43` combined telemetry/policy checks pass, alongside `153`
telemetry and `1396` delivery checks. The Phase 3 branch's `4449` policy count is
preserved and extended; the combined suite and the deterministic simulation are
new. The follow-up adds automatic-only, stale-horizon and recovery-anchor
regressions. A reproducible timing
simulation (`experiments/policy-simulation`) reports simulated protective response
and recovery under varying delivery delays. These are managed results and
simulations, not Windows behavior. Commands and acceptance gates:
[VALIDATION](./VALIDATION.md).

## Change rules

1. Keep policy pure and deterministic; no Windows/native dependencies or calls.
2. Keep measurement validity separate from decision-age suitability.
3. Never derive recovery, generation, or increased targets from provisional,
   repeated, or non-advancing evidence; fresh provisional evidence may only
   protect, and recovery must follow a protective event with new confirmed evidence.
4. Never equate a desired bypass with capture-off or a proven native action.
5. Validate settings atomically and define epoch/reset behavior for every input.
6. Establish measured Windows response budgets before tuning or claiming
   responsiveness.
