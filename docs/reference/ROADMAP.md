# Implementation roadmap

**Metadata** — Scope: phases, acceptance criteria, dependencies. Status: current
plan, 2026-12-06; implementation status only in
[PROJECT_STATE](../PROJECT_STATE.md). Load: planning/acceptance. Related:
[DECISIONS](./DECISIONS.md), [VALIDATION](../subsystems/VALIDATION.md).

This page owns **acceptance criteria and dependencies**, not current counts. When a
phase status below names evidence, it is a pointer; exact current results and
labels live in [PROJECT_STATE](../PROJECT_STATE.md). Do not copy assertion counts
or physical-run results here.

First feature: latency-aware adaptive frame generation. Prioritize input
responsiveness and native frame pacing over increased output FPS.

This is a plan, not a statement that implementation or Windows testing has
completed. See [ARCHITECTURE.md](./ARCHITECTURE.md) for source evidence,
[DECISIONS.md](./DECISIONS.md) for constraints and open questions, and
[PROJECT_STATE](../PROJECT_STATE.md) for current status and the [archive](../history/PROGRESS_ARCHIVE.md) for handoffs.

Cross-branch status audit: **2026-12-06**. [PROJECT_STATE.md](../PROJECT_STATE.md)
and [BRANCH_AUDIT.md](./BRANCH_AUDIT.md) identify exact remote commits. “Implemented”
below can mean unmerged managed work; it never substitutes for Windows acceptance.
This documentation update authorizes no feature merge or production change.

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

Production defaults and allowable native values remain open. The unmerged pure
policy chooses desired bypass for missing/unsuitable telemetry; native application
is still gated. Existing adaptive/fixed thresholds are not automatically the new
minimum-FPS eligibility threshold.

## Phase 1: Establish native capabilities

Status: blocked on native evidence. Unmodified-source build/rebuild checks passed;
the isolated [native FG probe](../../experiments/native-fg-probe/README.md) is
implemented with serialized STA calls, paired independent trials, a process
watchdog, JSONL instrumentation, and external presentation-trace analysis.
Deterministic configuration/scenario and gap-analysis checks passed. Windows
trials reach an active callback but fail the fail-closed foreground guard and have
not produced an accepted per-operation capability matrix; see the current result
in [PROJECT_STATE](../PROJECT_STATE.md) and the toolkit record in
[WIN001_TOOLKIT](./WIN001_TOOLKIT.md). See [PHASE1.md](./PHASE1.md) for the build
evidence, capability matrix, and limitations. Production sources and behavior remain unchanged. This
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

Status: the telemetry core, measurement-age fix and low-latency collector are
integrated on `development` (INT-001, reconciled by INT-002), with the opt-in
first-fault diagnostic at `9880fe6`. Windows acceptance remains blocked: the
preserved physical stable-45 runs and the latest Disabled/Enabled diagnostic pair
fail with ETW `EventLoss`, and the firing counter/cause is inferred, not
established. Exact counts, hashes and conditions are in
[PROJECT_STATE](../PROJECT_STATE.md); do not copy them here. This proceeds
independently of the native capability experiments; it does not close Phase 1. See
the [Phase 2](./PHASE2_TESTING.md) / [delivery](./TELEMETRY_LATENCY.md) runbooks.

Behavior on `development`: monotonic immutable full-window estimates, bounded
ownership/health/identity, read-time endpoint/event-age correction, and separate
provisional/confirmed views with explicit timed flush requests. The legacy
selector still uses confirmed long-window rates. The fast view's undelivered tail
can undercount; no protective controller uses it yet. Validate or reject the
experimental timing settings with actual Windows delivery/drop tests. macOS
throughput/simulation and Windows x64 packaging cannot do so.

Expected area: [EtwFps.cs](../../openls/EtwFps.cs) and FPS integration in
[Program.cs](../../openls/Program.cs).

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

Status: implemented and reconciled on `development` (INT-002; Phase 3 merge
`1d5f220`, contract `302a82c`, review corrections `cb4b338`), **not on main**. The
policy reads confirmed measurements and a separately aged, protective-only
provisional input; it has no frontend/native wiring. See the
[policy contract](../subsystems/POLICY.md), the pre-reconciliation
[Phase 3 runbook](./PHASE3_TESTING.md) and the
[integration record](../subsystems/INTEGRATION.md). Current managed counts and
labels are in [PROJECT_STATE](../PROJECT_STATE.md).

The requirements below are the acceptance checklist. Deterministic policy,
configuration, recovery-ordering, provisional-precedence and combined-subsystem
checks pass, and a deterministic timing simulation is committed. Windows response
budgets, measured delivery/latency and native actuation remain open; simulations
are not runtime evidence.

Extract decisions from [AutoFrameGen.cs](../../openls/AutoFrameGen.cs) into logic that
can run without Windows or the DLL. Inputs should be validated settings, a
measurement snapshot, monotonic time, user intent, and current policy state.
Outputs should be desired settings, state, and reason.

Define settings for target FPS, maximum effective multiplier, minimum native FPS,
averaging, bypass/recovery hysteresis, persistence, dwell, and missing telemetry.
Keep units explicit and do not reuse one band for unrelated target overshoot.

Behavior implemented in that pure policy, still subject to native mapping and
Windows validation:

```text
invalid/unsuitable telemetry -> desired bypass; never assume zero FPS
fresh provisional FPS below the floor -> protective bypass only (never a target)
native FPS below eligibility floor -> bypass FG
native FPS sufficient for requested target -> bypass unnecessary interpolation
otherwise -> request min(target, averaged native FPS * maximum multiplier)
```

The formula limits a request based on an estimate. An instantaneous hard cap needs
native enforcement. Restrict requests to verified native values. Reevaluate the
desired settings even when the nominal mode has not changed.

The pure policy implements separate recovery boundaries/persistence and protective
bypass overriding ordinary dwell; these are not legacy application behavior.
Recovery needs advancing endpoints and new native activity. Select/tune windows
using Windows evidence, separately from freshness safety and provisional delivery.

Acceptance: tests for threshold boundaries, hysteresis, dwell, persistence,
sustained/transient drops, target saturation, cap one, fractional/unsupported
values, missing/stale telemetry, configuration changes, paused state, and user
stop. No native calls in policy tests.

## Phase 4: Serialize state and apply supported changes

Status: S1/S2 shadow-only observer and the physical harness are integrated on
`development`; no physical stable-45 run or Disabled/Enabled diagnostic pair has
passed acceptance. Native application remains not started. Depends on phases 1
and 3 for any native actuation. Latest harness/result labels are in
[PROJECT_STATE](../PROJECT_STATE.md); toolkit detail is in
[WIN001_TOOLKIT](./WIN001_TOOLKIT.md).

Also depends on the explicit Phase 3/dual-path telemetry reconciliation above.
Manual stop/session replacement must invalidate pending work before any settings
submission. If seamless bypass is unsupported, record the capability blocker;
an automatic capture restart is not an acceptable silent substitute.

Expected areas: [AutoFrameGen.cs](../../openls/AutoFrameGen.cs),
[CoreThread.cs](../../openls/CoreThread.cs), [Profile.cs](../../openls/Profile.cs), and
lifecycle integration in [Program.cs](../../openls/Program.cs).

The shadow observer is diagnostic only. It neither instantiates the S1
`FrameGenController` nor exercises its dispatcher/actuator path. Legacy
`AutoFrameGen` remains enabled unless `--no-auto-fg` is supplied. The status
callback does not expose an origin session token or owner PID; delayed
same-HWND callbacks remain an identity limitation and cannot support active
control or adoption claims.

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

### Future handoff: continuous fractional/odd target curve (not authorized)

Requested 2026-12-04 during the S2 self-contained packaging follow-up (source
context `4a920f7827f9d87473e2b7fa9f62c764d1107624`); the local handoff note is
`artifacts/phase4-s2-selfcontained/FUTURE-CONTINUOUS-FRACTIONAL-FPS-CURVE.md`
(ignored, not a tracked authority). This is a future feature request, not an
implemented capability or an authorization to start it.

- Expose a continuous target curve instead of only integer/even multipliers, so
  fractional and odd effective output FPS targets are representable.
- Reduce generated FPS smoothly toward the measured native floor rather than
  stepping between coarse multipliers. The floor remains a protected limit, not
  a generation target.
- Use asymmetric recovery: recovery toward a higher target is slower and more
  conservative than reduction away from it.
- Make the curve capability-dependent. Apply only behavior supported by verified
  native capability, status, range and acknowledgment evidence. Unknown
  capability remains non-authorizing.

Acceptance still needs Windows/engine runtime evidence with the engine
version/hash and workload conditions, including native granularity/rounding and
whether odd/fractional targets are honored or silently quantized. Measurement,
pure policy and native application stay separate; complete settings snapshots
including fractional bounds and units must be validated; manual stop/shutdown
override and capture continuity remain required. Phase 3 and dual-path telemetry
reconciliation must precede controller use of provisional measurements. Do not
treat output FPS as input-latency proof, equate bypass with multiplier one, or
treat a fractional request as a hard cap without verified contract evidence.

## Phase 5: Add startup and runtime configuration

Status: not started. Depends on the policy and serialized application contracts.

Expected areas: CLI parsing in [Program.cs](../../openls/Program.cs), profile mapping
in [Profile.cs](../../openls/Profile.cs), and startup argument handling in
[Startup.cs](../../openls/Startup.cs).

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

Supporting delivery: the [WIN-001 toolkit](./WIN001_TOOLKIT.md) (prepared
2026-12-03) supplies the controlled workload, native/telemetry/policy launchers and
sanitized-result packaging. It enables the validation below; it does not itself
establish any Phase 6 acceptance result.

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

Use [AGENTS.md](../../AGENTS.md) for repository-wide requirements and
[PROJECT_STATE.md](../PROJECT_STATE.md) for onboarding. Coordinate local
and GitHub agents through commits and the shared documents. Record the base
commit, task scope, active branch/PR, checks, blockers, and next action in progress
updates. Do not claim another agent's unmerged work as completed.
