# Implementation roadmap

First feature: latency-aware adaptive frame generation. Prioritize input
responsiveness and native frame pacing over increased output FPS.

This is a plan, not a statement that implementation or Windows testing has
completed. See [ARCHITECTURE.md](./ARCHITECTURE.md) for source evidence,
[DECISIONS.md](./DECISIONS.md) for constraints and open questions, and
[PROGRESS.md](./PROGRESS.md) for current status.

## Target behavior

- Configurable maximum effective FG multiplier, with its enforcement semantics
  stated honestly.
- Configurable minimum native FPS below which FG is bypassed.
- Automatic bypass when native FPS already makes interpolation unnecessary.
- Configurable hysteresis, recovery persistence, and minimum dwell.
- Rolling native FPS averaging with explicit validity and freshness.
- Runtime policy changes and FG switching that preserve capture when native
  capability is verified.
- User stop commands always override pending automatic actions.
- No claim of improved input latency based solely on increased output FPS.

Exact defaults, allowable native values, and missing-telemetry behavior remain
open decisions. Existing adaptive/fixed thresholds are not automatically the new
minimum-FPS eligibility threshold.

## Phase 1: Establish native capabilities

Status: in progress. Unmodified-source build/rebuild checks passed; the isolated
[native FG probe](../experiments/native-fg-probe/README.md) is implemented with
serialized STA calls, paired independent trials, a process watchdog, JSONL
instrumentation, and external presentation-trace analysis. Deterministic
configuration/scenario and gap-analysis checks passed. Native Windows/GPU trials
remain pending. See [PHASE1.md](./PHASE1.md) for the build evidence, capability
matrix, and limitations. Production sources and behavior remain unchanged. This
phase remains a prerequisite for claiming seamless operation or strict caps.

On Windows with a legitimately installed engine:

1. Record engine version or binary hash, Windows build, graphics driver, capture
   API, and relevant settings in a sanitized experiment report.
2. Verify expected exports and ABI against that engine. Document accepted values;
   do not infer support from parameter types alone.
3. Test active changes to target, fixed multiplier, mode, and FG type independently.
4. Test FG off/on and, separately, multiplier-one behavior. Do not equate them
   without evidence.
5. Determine whether changes rebuild capture, presentation, or interpolation
   resources and whether updates are asynchronous.
6. Determine what can actually be observed or acknowledged. Active status alone
   cannot confirm settings adoption or capture continuity.

Acceptance: a per-operation capability matrix with evidence, known engine scope,
accepted ranges, and explicit unknowns. Capture continuity needs observable
lifecycle evidence where available and frame/presentation continuity analysis.
If internal continuity cannot be observed, record that limitation rather than
marking the requirement proven.

If no operation supports capture-preserving FG changes, record the requirement as
blocked by the native interface. Any reduced-scope restart implementation needs
an explicit product decision; it cannot satisfy the seamless requirement. A new
backend or native support would be a separate scope decision.

## Phase 2: Make telemetry trustworthy

Status: managed implementation and deterministic/performance characterization
implemented on `development/phase2-fps-telemetry`; Windows acceptance pending.
Based on merged main `6d3b4f503b1e87b99c6efcfc11897893481b2a18`, including the
Phase 1 diagnostic. No native capability dependency was waived. See
[testing evidence and Windows runbook](./PHASE2_TESTING.md).

Expected area: [EtwFps.cs](../openls/EtwFps.cs) and FPS integration in
[Program.cs](../openls/Program.cs).

Implemented: portable aggregation and immutable snapshots, raw-QPC collection,
bounded queue/history, single sampler ownership, explicit validity/health,
process/session generations, owned trace shutdown, deterministic simulated
streams, and reproducible managed microbenchmarks. The 250ms/1s/5s windows and
100ms cadence are experimental, with a separate experimental 1.25s delivery
allowance. Header-only DXGI attribution cannot supply trustworthy per-chain
frame times; those remain unavailable in the Windows adapter.
Read-time freshness now includes endpoint age (delivery allowance plus publication
age) and advancing last-event age. This guard does not establish timely drop
detection; the dedicated [Windows investigation](./PHASE2_TESTING.md#delivery-age-and-drop-response-investigation)
must validate or reject those defaults and measure the full response delay.

- Use monotonic time for durations and define how ETW timestamps/delivery affect
  measurements.
- Publish immutable measurement snapshots with source identity, rates, sample
  interval, last-event age, window coverage, and health.
- Distinguish warmup, valid zero activity, unsupported attribution, stale data,
  trace failure, and permission failure.
- Filter by provider and event identity. Keep broader API support separate unless
  validated provider parsing is available.
- Monitor trace-consumer exit and event-loss diagnostics; avoid presenting failed
  telemetry as zero native FPS.
- Handle PID reuse, target changes, old process histories, session ownership, and
  orderly sampler/trace shutdown.
- Validate numeric configuration and bound resource allocation.

Acceptance: deterministic measurement tests plus a controlled Windows presentation
workload, with tolerances and sampling conditions documented. Confirm no duplicate
frame counting and correct failure-state propagation.

## Phase 3: Build a pure responsiveness policy

Status: portable policy and deterministic checks implemented on
`development/phase3-responsiveness-policy`, based on reviewed
`fix/telemetry-measurement-age` (`789e254`). Application integration and Windows
timing validation remain pending. See [contract and checks](./PHASE3_TESTING.md).
This phase depends on the defined measurement contract, not live native actuation.

Extract decisions from [AutoFrameGen.cs](../openls/AutoFrameGen.cs) into logic that
can run without Windows or the DLL. Inputs should be validated settings, a
measurement snapshot, monotonic time, user intent, and current policy state.
Outputs should be desired settings, state, and reason.

Implemented independently in [ResponsivenessPolicy.cs](../policy/ResponsivenessPolicy.cs);
the existing application selector remains unchanged until Phase 4. The policy
retains read-time validity checks and requires a separate configurable maximum
decision age. Valid but unsuitable measurements request conservative desired
bypass. Recovery needs advancing endpoints and native activity, with configurable
persistence/gap/dwell. Protective bypass overrides dwell. Window/cadence/delivery
and validity timing remain configurable experiment inputs, not production defaults.
The adapter's ETW flush request is now configurable as a validated integer option,
with its existing one-second default preserved; no policy/native integration is added.

Use measurement endpoint age at evaluation time, not snapshot arrival as evidence
of current performance. Include the selected window's lookback in the response
analysis; the current 2s endpoint freshness limit does not bound the age of every
event in a five-second average. Test fresh publications of old intervals, delivery
bursts/stalls, delayed drops and delayed recovery. Do not let repeated publication
of the same evidence satisfy a recovery-persistence condition.

Define settings for target FPS, maximum effective multiplier, minimum native FPS,
averaging, bypass/recovery hysteresis, persistence, dwell, and missing telemetry.
Keep units explicit and do not reuse one band for unrelated target overshoot.

Implemented pure desired behavior, subject to native validation before actuation:

```text
invalid or unsuitable telemetry -> desired bypass; never assume zero FPS
native FPS below eligibility floor -> bypass FG
native FPS sufficient for requested target -> bypass unnecessary interpolation
otherwise -> request min(target, averaged native FPS * maximum multiplier)
```

The formula limits a request based on an estimate. An instantaneous hard cap needs
native enforcement. Restrict requests to verified native values. Reevaluate the
desired settings even when the nominal mode has not changed.

Use separate recovery boundaries/persistence to prevent flapping. The pure policy
lets responsiveness-protecting bypass override ordinary dwell; native application
is still gated. A shorter detection window alongside a separate rolling average
remains an option to evaluate; this policy selects one configured window.

Acceptance: tests for threshold boundaries, hysteresis, dwell, persistence,
sustained/transient drops, target saturation, cap one, fractional/unsupported
values, missing/stale telemetry, configuration changes, paused state, and user
stop. No native calls in policy tests.

## Phase 4: Serialize state and apply supported changes

Status: not started. Depends on phases 1 and 3 for native actuation.

Expected areas: [AutoFrameGen.cs](../openls/AutoFrameGen.cs),
[CoreThread.cs](../openls/CoreThread.cs), [Profile.cs](../openls/Profile.cs), and
lifecycle integration in [Program.cs](../openls/Program.cs).

- Give one execution context ownership of controller state and profile application.
  Preserve the STA/OLE/message-pump native-call requirement.
- Marshal callback observations to that owner; avoid blocking native callbacks
  with control work or slow output.
- Replace overlapping timer work with serialized evaluation.
- Separate user intent, desired settings, last submitted settings, and observable
  native status. Do not invent readback or acknowledgment.
- Use session/operation generations so manual stop, target replacement, and
  shutdown invalidate pending actions.
- Coalesce changes and avoid no-op profile applications.
- Apply only operations established by the capability matrix; do not silently
  toggle capture as a fallback for seamless mode.
- Define bounded error/recovery behavior and wait for in-flight work during
  shutdown. Preserve failure details on the native calling thread.

Acceptance: simulated ordering/failure tests and Windows transition tests showing
manual-stop precedence, no stale target activation, accurate status reporting,
and the verified continuity guarantees.

## Phase 5: Add startup and runtime configuration

Status: not started. Depends on the policy and serialized application contracts.

Expected areas: CLI parsing in [Program.cs](../openls/Program.cs), profile mapping
in [Profile.cs](../openls/Profile.cs), and startup argument handling in
[Startup.cs](../openls/Startup.cs).

- Consolidate defaults and fix initial target propagation.
- Reject nonfinite, out-of-range, fractional integer, and contradictory inputs.
- Publish complete immutable settings snapshots atomically.
- Choose a small runtime control mechanism in a recorded decision; do not add an
  unsolicited network service or large dependency.
- Apply policy changes without restarting capture. Classify backend/GPU/display
  changes separately based on verified capabilities.
- Preserve existing launch compatibility or document intentional migration.
- Report desired state, last submission, telemetry health, transition reasons,
  and errors. Keep output FPS distinct from synthetic-frame count.

Acceptance: startup settings take effect before first activation; invalid changes
leave the last valid settings intact; updates do not violate user stop or restart
capture implicitly. Documentation and help describe verified behavior.

## Phase 6: Validate and release

Status: not started. Depends on all implemented behavior above.

Test WGC and DXGI separately; treat GDI as unverified until tested. Cover engine
versions actually supported, refresh rates, multiple displays, focus changes,
target closure, FPS steps, hotkeys during updates, permissions, ETW termination,
and shutdown. Broader rendering API coverage must match telemetry capability.

Record response time, transition presentation gaps, frame pacing, achieved rate
ratios, native FPS impact, CPU/GPU overhead, and session stability. Establish
numeric acceptance budgets before release using measured baselines; do not invent
performance results. Input-latency claims require dedicated measurement.

Acceptance: reproducible sanitized results, meaningful automated tests, a completed
capability matrix, documented unsupported cases, no proprietary binaries or
credentials in artifacts, and documentation matching the shipped feature.

## Shared delivery workflow

Use [AGENTS.md](../AGENTS.md) for repository-wide requirements. Coordinate local
and GitHub agents through commits and the four shared documents. Record the base
commit, task scope, active branch/PR, checks, blockers, and next action in progress
updates. Do not claim another agent's unmerged work as completed.
