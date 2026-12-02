# Policy and controller subsystem

**Metadata** — Scope: adaptive FG selection and responsiveness policy. Status:
legacy logic current on main; pure replacement unmerged. Load: policy/controller
tasks. Related: [ARCHITECTURE §4/§9](../reference/ARCHITECTURE.md#4-existing-automatic-and-adaptive-logic),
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

## Unmerged pure policy

[policy/ResponsivenessPolicy.cs](https://github.com/lafiean/openls/blob/728bd8b46fc64731edaefda5919a28149e975831/policy/ResponsivenessPolicy.cs)
on `origin/development/phase3-responsiveness-policy` (`728bd8b`) references only
the portable telemetry library. It has no timer, shared profile, Windows
dependency, or native call. Inputs: complete immutable settings, previous state,
measurement snapshot, monotonic clock, explicit user intent, and expected target
identity. Outputs: next state, reason, optional requested output FPS, and
measurement assessment. It is not wired into the frontend.

Policy numbers are managed safety bounds, not native accepted ranges: FPS 1..1000,
policy multiplier 1..10, durations 0..60 s with a positive age budget. Fractional
caps are abstract calculations with no native conversion or acknowledgment.
Recovery bands must leave a nonempty eligible band; recovery gaps must be at least
the publication cadence. Invalid settings throw before new state.

| Precedence | Desired result |
|---|---|
| User stopped/paused | Inactive state; clear recovery evidence |
| Missing/invalid/mismatched telemetry, clock fault, unsuitable age | Bypass; clear recovery |
| Native FPS below minimum | Protective bypass, ignoring ordinary dwell |
| Native FPS at or above target | Bypass unnecessary interpolation |
| Maximum effective multiplier equals one | Bypass; never submit native multiplier one |
| Recovering outside narrower band | Remain bypassed; clear recovery |
| Recovering without persistence/dwell | Remain bypassed with waiting reason |
| Eligible generation | Request `min(target FPS, native FPS * maximum multiplier)` |

While generating, the request is recalculated every suitable evaluation, including
when the nominal mode is unchanged. Exact minimum FPS is eligible; the low recovery
boundary is inclusive and the saturation recovery boundary exclusive. A bypass is
a desired FG state, never a request to stop/restart capture. Missing telemetry
chooses conservative desired bypass, not inferred low FPS.

Recovery requires advancing measurement endpoints and newly observed native
activity. Repeated reads/publications of the same endpoint, or advancing windows
containing only old activity, cannot finish recovery. Excessive gaps restart the
interval; completing dwell also requires an advancing qualifying observation.
Unsuitable/invalid evidence and protective bypass reset recovery. Settings/target
changes create a new epoch; stop/pause clears pending recovery; clock reversal and
regressing endpoints fail conservatively.

Canonical contract and scenarios: commit-pinned
[Phase 3 testing](https://github.com/lafiean/openls/blob/728bd8b46fc64731edaefda5919a28149e975831/docs/PHASE3_TESTING.md).
Decisions D-026..D-028 and D-035 own the accepted direction and field-observed
operating region.

## Integration constraints

- Phase 3 currently reads confirmed Short/Medium/Long only. Low-latency provisional
  data has no policy input. A future protective-only input must be separately
  designed and reconciled; it may request bypass, never generation/recovery.
- The age-fix/holdback relationship (R-2..R-5) must be validated with the policy so
  a legal configuration cannot be permanently bypassed or silently adopt a
  provisional-age default.
- Add the direct telemetry project reference for `tests/policy-checks` (R-1) when
  integrating.
- Preserve confirmed-only recovery evidence, independent age/health/generation
  precedence, and both branches' tests/settings.
- Native actuation, strict cap enforcement, capture-preserving bypass, and Windows
  response budgets remain Phase 4/6 gates; policy output is not native evidence.

## Verification

Phase 3 reported `4449` policy + `153` telemetry assertions. A later audit found
the policy-check project failed to build as committed (`CS0234`/`CS0246`) until a
direct telemetry reference was added, after which all `4449` passed on the audit
host. A trial merge of Phase 3 into low-latency passed `153 + 1358 + 4449`. These
are managed results, not Windows behavior. Commands and acceptance gates:
[VALIDATION](./VALIDATION.md).

## Change rules

1. Keep policy pure and deterministic; no Windows/native dependencies or calls.
2. Keep measurement validity separate from decision-age suitability.
3. Never derive recovery from provisional, repeated, or non-advancing evidence.
4. Never equate a desired bypass with capture-off or a proven native action.
5. Validate settings atomically and define epoch/reset behavior for every input.
6. Establish measured Windows response budgets before tuning or claiming
   responsiveness.
