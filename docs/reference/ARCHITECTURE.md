# Architecture analysis

**Metadata** — Scope: full architecture analysis of the main baseline, plus a dated cross-branch overlay. Status: current reference (main analysis at `a382695`/`6d3b4f5`; overlay 2026-12-02; INT-001 collector integration 2026-12-02). Load: design/native/controller deep dives. Related: [PROJECT_STATE](../PROJECT_STATE.md), [BRANCH_AUDIT](./BRANCH_AUDIT.md), [DECISIONS](./DECISIONS.md).

Analysis date: 2026-12-01. Source baseline: `a382695fe853500479d8eba393653744b36f6ac2`.

Cross-branch audit update: **2026-12-02**. Sections 1–9 retain the original
application/main analysis, not the union of feature branches. The code baseline
`6d3b4f503b1e87b99c6efcfc11897893481b2a18` includes the isolated Phase 1 probe;
main later advanced to `e964920` through a documentation-only merge, and its
production frontend still matches that analyzed baseline. The INT-001 collector
integration (retired `integration/telemetry-controller`; content consolidated on
`development` 2026-12-03) replaces section 3's telemetry on
that line; the pure-policy implementation remains absent from main but is
consolidated on `development`. Use [PROJECT_STATE.md](../PROJECT_STATE.md)
for exact branch heads and [the reconciliation section below](#cross-branch-architecture-and-reconciliation)
before applying any baseline defect or “proposed” statement to a feature branch.

Delivery update: the retired `integration/telemetry-controller` (content on
`development`) integrates Phase 2, the
measurement-age fix `789e254` and low-latency `bd7c4f4`. Section 3 now describes
explicit flushing and separate provisional/confirmed views. [Investigation and
Windows runbook](./TELEMETRY_LATENCY.md) record official/upstream evidence,
alternatives, instrumentation and unverified targets. No controller behavior is
added.

Development repository: [lafiean/openls](https://github.com/lafiean/openls).
Original project: [Jossec101/openls](https://github.com/Jossec101/openls).

This document describes the existing implementation and the constraints on the
first feature: latency-aware adaptive frame generation. Input responsiveness takes
priority over increasing the displayed FPS counter. Proposed work is tracked in
[ROADMAP.md](./ROADMAP.md); decisions and unknowns are in
[DECISIONS.md](./DECISIONS.md); current state is in [PROJECT_STATE](../PROJECT_STATE.md); history is in [the archive](../history/PROGRESS_ARCHIVE.md).

## Evidence and scope

This is a static analysis of all application sources, project definitions, the
manifest, task recipes, and repository documentation. No production code was
changed to conduct the analysis. The analysis environment was not a Windows
graphics test environment; no build, native engine experiment, ETW session, or
latency benchmark was performed.

Evidence is classified as follows:

- **Source-verified:** behavior directly visible in the managed implementation.
- **Repository-reported:** statements about the original application, decompilation,
  native ABI, or past experiments recorded in comments and the README.
- **Unverified:** native behavior or proposed behavior requiring further evidence.

The native binary and decompiled original application are absent from this
checkout. The [README](../../README.md) reports that the native contract was recovered
from the original managed application and an export table. That report does not
verify every installed engine version. No undocumented native capability is
assumed in the implementation plan.

## 1. Existing frame generation architecture

The application is a CLI frontend. The native engine owns capture, interpolation,
scaling, and output presentation. There is no managed frame loop, texture access,
capture object, interpolation queue, or shader implementation.

The control path is:

```text
CLI settings / hotkey / automatic policy
                 |
                 v
       STA dispatcher and message pump
                 |
                 v
       Native settings and activation calls
                 |
                 v
       Opaque capture / FG / presentation pipeline
                 |
                 v
       Native status callbacks
```

An independent ETW path measures process presentation activity and feeds the
automatic policy and optional console FPS output.

| Source | Relevant functions and responsibilities |
|---|---|
| [Program.cs](../../openls/Program.cs) | `Main`, `InitCore`, `ReportCapabilities`, `StartFpsFeatures`, `FpsLine`, `ToggleOnCoreThread`, `OnStatus`, `CleanExit`: CLI and lifecycle coordination |
| [Native.cs](../../openls/Native.cs) | `LoadCore`, `VerifyExports`, `StatusListener`, `ApplySettings`, `Activate`, `LastNativeError`: native ABI and platform helpers |
| [Profile.cs](../../openls/Profile.cs) | `Default`, `Apply`, `ParseCaptureApi`: profile values and native argument mapping |
| [CoreThread.cs](../../openls/CoreThread.cs) | `Start`, `ThreadMain`, `RunPump`, `DrainQueue`, `Invoke`, `Post`, `Dispose`: native thread ownership |
| [AutoFrameGen.cs](../../openls/AutoFrameGen.cs) | `Options`, `Evaluate`, `BeginSwitch`, `AdvanceSwitch`, `CurrentMode`: automatic mode selection and restart sequence |
| [EtwFps.cs](../../openls/EtwFps.cs) | `Start`, `OnEvent`, `SampleLoop`, `FlushLoop`, `Snapshot`, `Rate`, `Dispose`: ETW collection adapter for the portable telemetry library |
| [Hotkey.cs](../../openls/Hotkey.cs) | `RegisterHotkeyEngine`, `PollHotkeyEngine`: registered hotkey and polling fallback |
| [Startup.cs](../../openls/Startup.cs) | `Install`, `Uninstall`: per-user startup command registration |
| [app.manifest](../../openls/app.manifest) | `asInvoker`, PerMonitorV2, Windows compatibility declarations |
| [probe/Program.cs](../../probe/Program.cs) | Standalone Win32 window-class layout probe; not an FG test |

Normal startup parses arguments, finds and loads the native engine, checks expected
exports, starts the core STA, initializes the engine, starts FPS features, and
registers the hotkey. When inactive, a hotkey applies the profile and toggles
activation on the foreground window. A later hotkey toggles it off.

The default profile is LSFG3 adaptive, target 144, fixed multiplier 2, WGC capture,
default synchronization, G-Sync enabled, FPS overlay enabled, GPU/display 0,
`MaxFrameLatency = 3`, and `QueueTarget = 1`. These last two values are configuration
inputs; their exact native meaning and latency effect are not established here.

## 2. Native integration and capability boundary

[Native.cs](../../openls/Native.cs) declares eleven engine exports, all using Cdecl.
Native boolean values use one-byte marshaling where declared. The settings argument
order is part of the ABI and must remain unchanged without verified contract data.

| Export | Declared use |
|---|---|
| `Init` | Initialize with a status callback |
| `UnInit` | Tear down the core |
| `Activate` | Toggle activation; zero window handle means foreground target |
| `ApplySettings` | Submit a complete 33-argument profile; returns void |
| `GetForegroundWindowEx` | Query the engine's foreground target |
| `GetAdapterNames`, `GetDisplayNames` | Retrieve name lists |
| `GetDwmRefreshRate` | Query DWM refresh |
| `IsWindowsBuildAtLeast` | Test the Windows build |
| `SetDriverSettings`, `SetWindowsSettings` | Driver/Windows settings; not used by the automatic controller |

The FG parameters are type, size, mode, multiplier, target, and flow scale. The
profile also supplies capture API, synchronization, maximum frame latency, queue
target, GPU/display, cropping, and `setupPhase`.

The profile mapping represents FG off as 0, LSFG3 as 1, and LSFG3 fixed/adaptive
modes as 0/1. Other represented engines are LSFG2, LSFG1, LSFI, and LSFI1. The
automatic policy is specifically written for LSFG3.

The status callback carries status, target window, input/output dimensions,
resizing, spatial scale, and an error code. Represented statuses are off, paused,
and active; known errors are resize failure, large offset, and capture failure.
The spatial scale value is not an FG multiplier.

Important limits:

- Export verification checks expected names, not signature compatibility, engine
  version, parameter ranges, or runtime behavior.
- No FPS, actual applied settings, GPU timing, queue occupancy, or input latency
  readback is declared.
- A successful settings call cannot acknowledge which settings were adopted.
- The multiplier parameter is not verified as an adaptive-mode upper bound.
- A float parameter does not prove arbitrary fractional multiplier support.
- No per-frame bypass, capture-preserving FG toggle, interpolation flush, or
  capture-session identifier is declared.
- Existing callers use `setupPhase = 0`. Its other values are undocumented here;
  it must not be repurposed as a presumed live-update control.
- FG type 0 is represented, but live transition to/from it without capture
  disruption remains unverified. Multiplier 1 is not proven equivalent to bypass.
- Native DLL dependencies and native worker-thread behavior cannot be inspected
  from this checkout.

`LoadCore` loads the selected engine with its directory on the dependency search
path. `LastNativeError` recovers thread-local COM/WinRT error details, so error
capture must occur on the thread that made the failing call.

The README reports that the original application reapplies profiles while paused.
That is not evidence that active live updates preserve capture resources.

## 3. FPS monitoring and telemetry

[EtwFps.cs](../../openls/EtwFps.cs) enables Microsoft-Windows-DXGI, keyword `0x2`, level
5, and counts event ID 42. Provider/event selections are repository-reported as
having been observed with the existing `--fps-dump` diagnostic. They were not
revalidated in this analysis.

The single `ProcessTrace` consumer reads header PID/provider/ID/raw QPC only.
Matching target/output records enter a fixed SPSC queue; no normal-path dictionary,
logging, payload parsing, process lookup, or lock is used there. Callback QPC is
also captured in each queued value record. A dedicated measurement thread owns
aggregation, process handles and publication; its interruptible wait requests
10ms. A separate normal-priority worker requests explicit ETW flushes and loss
queries every 20ms, independent of the one-second automatic flush timer.
Neither worker overlaps itself, spins, changes priority or changes timer resolution.
`--fps-dump` alone maintains capped
diagnostic dictionaries (256 PIDs and 256 event keys); its whole-collection rates
are unqualified diagnostics and are not controller inputs.

The immutable object graph contains publication timestamp, measurement endpoint,
clock frequency, separate computation/publication timestamps, target HWND/generation, both PID/creation-time identities,
collection health, three windows, counts, coverage seconds/fraction, last-event
age, attribution, validity, ratio, and resource/loss counters. Publication is an
atomic reference write; readers retain snapshots without locks or mutable arrays.
An optional separately typed `Provisional` view is part of that immutable graph;
it never replaces the confirmed windows or the legacy rate facade.
All durations use an injectable monotonic clock. UTC process creation time is
only an identity token. Windows requests raw QPC records, sharing Stopwatch's
clock domain; that integration still needs Windows verification.

Windows experimental confirmed defaults are 250ms/1s/5s windows, 100ms publication, a 2s
last-event freshness limit, and a 1.25s event-delivery allowance. A rate counts
events in `(measurementEnd - window, measurementEnd]` divided by the full window.
The endpoint is captured owner time minus the allowance, clamped to target start;
publication time is recorded separately.
Only full windows are eligible. The delivery owner sorts per-stream pending events
before the confirmed endpoint and uses that exact drained endpoint even if QPC
advances during processing. Late records crossing it invalidate the epoch;
same-stream equal timestamp keys are ambiguous and fail closed. Future timestamps
or clock reversal also invalidate it. The underlying aggregator retains its strict
ordering contract. The allowance is a hypothesis for testing buffered ETW
delivery, not a verified bound or a latency budget. It adds to detection delay.

The fast view counts delivered event times over the short window ending now,
published nominally every 25ms. It is always provisional: an undelivered tail
can bias the count downward. Per-stream statuses distinguish warmup, unsupported,
available, delivery uncertainty, stopped and fault. Full coverage, recent event
and loss-query evidence, no backlog and no recent delivery/owner stall beyond
100ms are required for numbers. Delayed delivery suppresses numbers for a full
short window; reads also age endpoint/event/loss-check evidence. No dynamic
watermark is implemented. On the integration branch the pure policy consumes this
view only for protective bypass (INT-002); it never supplies recovery, generation
or a target. The old long-window selector and console remain confirmed. Neither a
successful flush nor a recent QUERY acknowledges callback completeness.

The integration branch validates flush ownership explicitly: the 20 ms explicit
request is primary and `TelemetryOptions.EtwFlushSeconds` (default 1 s) is the
fallback. Disabling explicit flushing (`--flush-ms 0`) is a supported
confirmed-only diagnostic condition; the provisional view reports
`AutomaticOnly` with no rate rather than pretending the 100 ms tolerance was met
(D-038). `TelemetryFreshness.AtRead` requires both the confirmed and provisional
age budgets; the provisional default was removed (R-5). Health and loss reports
freeze one endpoint, drain eligible pending records while the epoch is healthy,
then latch and publish at that same endpoint, so a failure cannot advance the
confirmed endpoint past undrained records (R-7). The policy anchors recovery at
the provisional publication's evidence time, so repeated evaluation cannot
advance protection without new provisional evidence (D-038).

Native and output are **process present-start estimates**, aggregating all swap
chains. The effective ratio exists only for two valid windows from the same
target epoch with a positive native denominator. It does not prove settings
adoption, synthetic-frame identity, displayed cadence, input latency, or a strict
FG cap. Child renderers, multi-chain isolation, Vulkan/OpenGL and displayed-frame
attribution remain unsupported. The library computes interval count, mean,
minimum, maximum and population standard deviation only when a caller provides
reliably isolated single-swap-chain events. The current header-only Windows
adapter never claims that attribution; its frame-time statistics remain null.

Attribution and quality limitations:

Only the two bound processes retain history (32768 timestamps each by default).
Time retention is long-window plus delivery allowance, with fixed capacity as a
second bound. Additional bounded pending and fast histories support the dual
views; default managed array payload is approximately 2.75MiB, including the
8192-record callback queue. Normal events allocate no objects. Overflow invalidates the epoch
instead of silently biasing rates. New target/session generations reset both
streams. Process handles and creation-time tokens protect identity; the owner
checks handle exit and HWND ownership each tick. It refuses to reattach a reused
PID under the old request; a new off/on or target request is required. Buffered
events predating binding and old-generation queue records cannot enter the new
epoch. Status observations invalidate readers immediately, before next-tick lookup.

Each instance creates a unique session name and stops only a successfully owned
session handle. It never reclaims another instance's session by name. Abnormal
process death may leave a session requiring operator cleanup. Session loss counters
are queried by the flush worker after each request (once per second only when
explicit flushing is disabled for comparison); consumer exit is observed immediately. Read-time
health and event-time freshness guards suppress failed or expired measurements.
[TelemetryFreshness.cs](../../telemetry/TelemetryFreshness.cs) checks monotonic
`readTime - MeasurementTimestamp` against the configured freshness limit, so
delivery allowance and publication age share the same budget. It also adds time
since publication to each stream's last-event age. Expiry clears affected rates,
frame times and ratios without changing the stored snapshot; inconsistent clock
domains or future endpoints are clock errors. The existing `Rate` facade uses
this guard, so automation holds its mode when measurements expire. This does not
make a delayed long window current: at default publication time it covers events
roughly 1.25s to 6.25s old. The 2s endpoint freshness limit remains experimental
and is not a drop-response budget. Shutdown
cancels and joins measurement/flush workers, stops the owned session, closes the consumer and
joins its thread. If the three-second join expires, callback state stays rooted.

Optional fixed-memory pipeline histograms are disabled by default. The standalone
[Windows utility](../../experiments/telemetry-latency/Program.cs) measures callback,
queue, both publication paths, snapshot reads, endpoint age, flush cadence/cost,
ordering/loss and workload-marker threshold response. There is no integrated
Phase 3 controller to time yet. Median/p95/p99 require sufficient samples;
Windows measurements, ETW buffer behavior, CPU budgets and sub-100ms delivery
remain acceptance gates, not claims from managed simulation or cross-publishing.

The `asInvoker` manifest and normal hotkey behavior are unchanged. Startup ETW
failure disables FPS features/automation while scaling remains available. The
existing controller now receives null until a complete, fresh long window exists,
and during failures or target changes; its policy/settings logic is unchanged.
The former wall-clock rings, indefinite PID maps and shared fixed session name
are historical baseline defects replaced by this implementation. Windows
acceptance, process API behavior and shutdown guarantees remain pending runtime
evidence; managed checks do not establish them.

## 4. Existing automatic and adaptive logic

There are two different concepts: the native engine's adaptive mode, whose internal
algorithm is opaque, and the frontend's automatic selection of adaptive or fixed
mode. Neither should be described as the proposed latency policy.

`Evaluate` runs nominally once per second. Normal CLI defaults are threshold 60,
band 5, dwell 20 seconds, target 144, and five-second FPS averaging. The options
record independently defaults threshold to 72; normal startup explicitly passes
60, leaving a maintenance inconsistency.

| Current mode | Condition | Action |
|---|---|---|
| Adaptive | Source below 55 FPS | Enter fixed mode |
| Fixed | Source at least 65 FPS | Enter adaptive mode |
| Either | Source unavailable | Hold current mode |
| Either | Minimum dwell not elapsed | Hold current mode |

On entry to fixed mode, x3 is selected when `source * 3 <= target + band`, otherwise
x2, unless the fixed choice is pinned. The band is used both for hysteresis and
permitted target overshoot.

Current gaps:

- Low native FPS still receives FG, potentially x3; there is no eligibility floor.
- There is no automatic low-FPS or high-FPS bypass.
- There is no maximum effective multiplier policy.
- Fixed x2/x3 is selected only when crossing the mode boundary. It is not
  recalculated while remaining fixed.
- The initial profile is adaptive before valid source telemetry is available.
- Dwell limits switch frequency; it is not a continuous-condition persistence test.
- Paused status is eligible for evaluation because only status zero is excluded.
- The refresh query is logged at startup, not used for automatic target selection
  or updated when the target moves between displays.

The parsed `--fg-target` is passed into controller options but is not applied to
the initial profile. It reaches the profile only upon a later transition back to
adaptive mode. It can therefore remain unapplied indefinitely, including when
automation is disabled. This is an identified source defect, not a completed fix.

`--no-auto-fg` disables automatic selection; it does not disable frame generation.

## 5. Switching, threading, and synchronization

Current switching is a capture restart spread over three one-second ticks:

1. Toggle off and apply the profile.
2. On the next tick, attempt reactivation.
3. On the following tick, inspect status and log the result.

This deliberately waits nominally one second before requesting reactivation,
plus native teardown/startup time. Failure only produces a log message. There is
no automatic rollback or bounded retry.

Comments report that a previous back-to-back restart was dropped during
asynchronous capture teardown, leaving scaling off until a later foreground
event. This historical observation was not reproduced here. The current sequence
does not meet seamless switching.

[CoreThread.cs](../../openls/CoreThread.cs) starts one STA thread, initializes OLE,
creates a Win32 message queue, and dispatches native work through a concurrent
queue. Preserve this ownership model. Existing comments attribute a prior native
exception to violating apartment/thread ownership.

| Execution context | Work |
|---|---|
| Main thread | Startup, waiting, shutdown |
| Core STA | Native calls, message pump, registered hotkey |
| ETW consumer thread | Trace events |
| Telemetry workers | Serialized queue/measurement/publication owner and separate flush/query worker |
| Thread-pool timers | Automatic evaluation, console FPS output |
| Optional polling thread | 20-ms hotkey polling fallback |
| Native callback context | Status delivery; actual callback thread identity is unverified |

Native calls are serialized, but the overall control state is not:

- Timer evaluations can overlap when an earlier callback blocks. Phase, pending
  target, and mode fields have no reentrancy guard.
- The controller mutates the shared profile outside the STA; hotkeys apply it and
  logging reads it elsewhere.
- Status, target window, readiness, and exit state do not form one synchronized
  snapshot across callbacks, timers, and hotkeys.
- Pending automatic reactivation can conflict with a user's manual stop. There
  is no session generation or operation cancellation.
- Desired mode and dwell time are updated before reactivation succeeds.
- A nonzero status, including paused, is treated as successful resumption; the
  callback cannot confirm the applied FG configuration.
- The hotkey activation path sets active status optimistically even when activation
  returns false and can overwrite a synchronous callback result.
- Timer disposal does not await in-flight callbacks before native shutdown.
- `Invoke` waits indefinitely; a blocked native call also blocks the STA hotkey.
- `Post` ignores message-post failure, and errors in asynchronous work lack an
  observer. Queue and dispatcher shutdown require explicit lifecycle handling.

## 6. Runtime configuration

CLI arguments are parsed once. There is no live command channel, reload mechanism,
settings watcher, or persisted profile store. Controller options are immutable
after construction; automatic changes mutate the profile. Startup registration
only persists the executable command line in the per-user Run key.

Validation is incomplete. Target, band, dwell, and FPS window lack comprehensive
finite-value and range checks. Some integer options truncate floating-point
inputs before validation. There is no coherent cross-setting validation.

A future configuration path should validate an immutable settings snapshot,
publish it atomically, and reevaluate on the controller's serialized execution
context. Policy updates and capture/backend changes need separate capability
rules. Changing a policy option must not implicitly restart capture.

## 7. Performance and technical limitations

These are source-derived risks, not measured bottleneck rankings:

| Risk | Consequence |
|---|---|
| Capture restart on each mode switch | Visible interruption and possible failure to resume |
| Five-second averaging, one-second evaluation, ETW delivery, remaining dwell | Delayed response to sustained changes |
| Native GPU/capture/interpolation work | Likely substantial cost; implementation and timing are unavailable |
| Blocking native calls and synchronous logging | Can delay the STA pump and user controls |
| System-wide ETW callbacks and dictionary updates | Managed work scales with presenting processes and event volume |
| Indefinitely retained process histories | Growing memory and sampling work over long sessions |
| Frequent future settings updates | Could repeatedly trigger expensive native reconfiguration |

There is no direct input-to-display latency measurement. Native FPS and frame
generation limits are responsiveness heuristics. Higher output FPS alone is not
evidence of lower latency. `MaxFrameLatency`, `QueueTarget`, synchronization, and
flow scale must not be tuned under an unsupported claim of guaranteed latency.

The proposed target policy `min(requested target, averaged native FPS * cap)` can
bound the requested output against an estimate, subject to native behavior. It
cannot guarantee an instantaneous effective cap after an abrupt source-rate drop.
Strict enforcement requires verified native support or per-frame control.

## 8. Dependencies and validation coverage

[openls.csproj](../../openls/openls.csproj) targets .NET 10 for Windows, x64, with
nullable reference types, implicit usings, unsafe code, and no package references.
Runtime dependencies include a separately installed native engine and its
uninspected dependencies, Windows graphics support, and Win32/COM/ETW APIs.
The README lists Windows 10 build 19041 or newer as the runtime requirement.

[app.manifest](../../openls/app.manifest) sets `asInvoker` and PerMonitorV2. It does
not supply FPS telemetry, adaptive policy, or switching functionality. Physical
pixel/DPI correctness should be preserved.

[justfile](../../justfile) provides build, publish, probe, diagnostic, FPS dump, and
synthetic-hotkey recipes. There is no automated policy test suite. The separate
Win32 probe is not an FG or telemetry validation harness.

The synthetic-hotkey path is a smoke test without policy or continuity assertions.
The one-shot activation wait uses a shared event without resetting it immediately
before activation; an initialization callback can satisfy the wait.

## 9. Proposed boundaries and feasibility

Separate three responsibilities in future implementation:

| Responsibility | Contract |
|---|---|
| Measurement | Rates, identity, timestamps, sample coverage, attribution, health |
| Policy | Validated settings plus measurement/state produce a desired FG state and reason |
| Native application | Serialize verified operations, preserve manual intent, track pending/applied state and failure |

Keep FG bypass separate from capture being off. Proposed states include awaiting
telemetry, bypassed below minimum, bypassed because native FPS is sufficient,
generating, paused, and faulted. These are design proposals, not existing types.

The managed policy can support configurable cap, minimum FPS, bypass rules,
hysteresis, and averaging. Actual native enforcement and capture-preserving
application remain capability gates. A capture restart must never be labeled
seamless. Follow the phased plan before modifying production code.

## Phase 1 follow-up

[PHASE1.md](./PHASE1.md) records the subsequent unmodified-source build experiment
and isolated native-probe proposal. SDK 10.0.404 builds both managed projects;
same-location rebuild DLL/PDB hashes match, and Windows x64 framework-dependent
publishing succeeds. These are compilation/packaging results from macOS ARM64,
not Windows runtime evidence. Live FG enable/disable, adaptive target updates,
and scaling independence still require the documented Windows/GPU experiments.
The original static-analysis scope above remains the historical baseline.

### Isolated diagnostic implementation

The [native FG probe](../../experiments/native-fg-probe/README.md) now implements the
proposal independently of the production executable. Its
[project](../../experiments/native-fg-probe/native-fg-probe.csproj) links Native,
Profile, CoreThread, Hotkey, and the manifest unchanged. No production controller,
ETW reader, or hotkey engine is started. All native lifecycle/settings calls use
the existing STA/OLE/message-pump owner. The explicitly loaded and hashed module
is bound through a diagnostic-only DllImport resolver.

[Trial.cs](../../experiments/native-fg-probe/Trial.cs) validates complete experiment
inputs and constructs fresh settings for each submission. Target, fixed
multiplier, mode, FG type, and multiplier-one trials each alter exactly one
native argument and record both directions. Baseline, identical-profile, and
explicit-restart controls are separate. Probe bounds are experimental guardrails,
not verified engine ranges. FG off/on trials keep both mode fields fixed at zero.

[Program.cs](../../experiments/native-fg-probe/Program.cs) serializes calls and checks
target identity, foreground state, cancellation, and observed active status
before live changes. It does not automatically recover/restart capture. A parent
watchdog bounds hung calls and teardown; a shared Windows event propagates stop
even if the child misses the console signal. A return to the initial request is
another unacknowledged submission, not a confirmed rollback.

[Journal.cs](../../experiments/native-fg-probe/Journal.cs) queues callback records
without disk I/O or serialization on the callback thread. A bounded queue reports
dropped records; an independent writer flushes JSONL. Request/start/return QPC,
UTC anchors, dispatch/operation durations, return kind/value, complete arguments,
thread IDs, dimensions, callbacks, and errors are retained. Thread-local native
error information is read immediately on the caller STA. The delegate remains
rooted until process exit; post-UnInit callback guarantees remain unverified.

[analyze.py](../../experiments/native-fg-probe/analyze.py) consumes an external
per-present trace with explicit QPC/PID/swap-chain attribution. It reports phase
rate estimates, gap distributions, boundary-crossing gaps, censoring, trace
health, and partial journals. Internal capture lifecycle, displayed-frame
continuity, interpolated-content identity, settings adoption, and latency are not
inferred. Recording/trace tools and clock/schema verification are supplied by the
Windows operator. This is diagnostic instrumentation, not Phase 2 production
telemetry. Windows runtime validation of the utility and native behavior remains
pending; compilation and deterministic checks do not resolve native questions.

## Cross-branch architecture and reconciliation

This dated overlay records inspected implementations without replacing the
historical analysis above. Commit-pinned links identify source/runbooks at their
original branch commits; local documentation links remain relative and are now
present on the integration branch. See [branch audit](./BRANCH_AUDIT.md) for full
heads and path overlaps.

| Delivery | Relationship to the architecture above |
|---|---|
| Phase 1 diagnostic | Merged standalone observer/experiment runner, not a production controller or telemetry replacement. Links unchanged ABI/profile/STA owner and uses external attributed presentation records. Windows capability trials remain pending. |
| [Phase 2 telemetry](./PHASE2_TESTING.md) (from `2e2ef97`/`789e254`) | Replaces section 3's legacy rings on the integration branch: portable monotonic aggregation, bounded event handoff/history, immutable full-window measurements, process/session epochs, provider filtering, explicit health/loss and uniquely owned traces. Integrates snapshots/target binding into the frontend; does not change AutoFrameGen or native application. |
| [Measurement-age correction](https://github.com/lafiean/openls/blob/789e254c5a269d0f39e8819710f5b0765c3f5888/telemetry/TelemetryFreshness.cs) | Extends Phase 2 consumption guards to endpoint age and advancing event age. Defaults include 1.25s delivery holdback inside the 2s freshness limit. New publication is not new evidence. Does not accelerate delivery or averaging. |
| [Dual-path low-latency telemetry](./TELEMETRY_LATENCY.md) (from `bd7c4f4`) | Separate 20ms flush/query worker, dedicated 10ms measurement owner, bounded reorder layer, 25ms provisional delivered-count view, diagnostics/utility. Retains 100ms confirmed publication, 1.25s holdback and read-age guard. Actual Windows latency remains unverified. |
| [Phase 3 pure policy](./PHASE3_TESTING.md) (from `728bd8b`, merged `1d5f220`) | Independently descends from age fix. Portable settings/state/intent plus confirmed snapshot produce desired bypass or `min(target, native estimate * cap)`. Independent age suitability, floor/saturation, separate recovery bands/persistence/gaps/dwell. |
| INT-002 policy/telemetry reconciliation (`302a82c`) | Requires an explicit provisional protection budget (R-5), cross-validates the confirmed budget against holdback + cadence (R-4), accepts a separately aged provisional input for bypass only, and requires post-protection confirmed evidence for recovery (D-036/D-037). Health/loss publications drain before publishing (R-7); flush ownership is validated with automatic-only confirmed-only diagnostics (R-6, D-038); validity-horizon and evidence-time anchor corrections are included (D-038). No native calls or frontend wiring; section 4's legacy behavior remains. |
| S1/S2 shadow-only integration (`development`, 2026-12-04) | Adds a separate serialized policy evaluator and `--fg-shadow` decision log. It does not instantiate the S1 `FrameGenController`, apply profiles, authorize native operations, or change capture lifecycle. Legacy `AutoFrameGen` remains enabled by default; `--no-auto-fg` disables only that separate selector. Status callback identity is receipt-tagged and cannot rule out delayed same-HWND callbacks, so the output is non-authoritative. |
| Phase 4 native application | Still proposed. Must serialize state/settings/native submissions, preserve STA/OLE ownership, invalidate stale session operations and implement only verified native changes. No capture-preserving bypass is established by policy output. |

The two future data/control paths are conceptually:

```text
Windows ETW -> bounded measurement owner -> confirmed immutable windows
                                      \-> provisional delivered-count view
confirmed evidence -> portable policy -> desired request (unintegrated with native)
provisional evidence -> protective-only policy input -> desired bypass (no target)
desired request -> serialized Phase 4 native owner (not implemented)
```

**The provisional path is reconciled by INT-002 but remains unwired.** The fast
view may undercount missing tail events; even `Available` status does not certify
completeness. The policy may conservatively request bypass from fresh provisional
evidence, but it never uses provisional observations to prove recovery or increase
generation. Confirmed recovery after a protective event requires an advancing
confirmed endpoint and a native present newer than the protection instant;
repeated reads/publications and pre-event evidence cannot satisfy persistence.
Windows response budgets and native application remain open.

The [reconciliation matrix](./BRANCH_AUDIT.md#reconciliation-required-before-controller-integration)
identifies overlapping TelemetryOptions/snapshot/adapter/test changes, seconds
versus milliseconds flush settings, independent read-age budgets and conflicting
status summaries/decision reservations. Preserve both suites and history; do not
resolve these interfaces through this documentation delivery.

On Phase 2 descendants the legacy section 3 health/history/session defects are
replaced. Header-only process aggregation, child-renderer/non-DXGI blind spots
and Windows provider/QPC acceptance remain limitations. Section 6's FPS-window
validation defect is corrected there, but legacy target/band/dwell and initial
profile/controller issues remain. New policy validation does not repair CLI
validation or legacy state ordering. Section 8's “no policy test suite” applies
to main; the unmerged Phase 3 branch contains portable executable assertions.

Native settings adoption, adaptive cap semantics, accepted ranges and internal
capture continuity remain unknown across all branches. Manual stop/session
replacement precedence is a requirement, not a completed legacy-controller
guarantee. Native calls stay on the existing owner, and no automatic restart may
be substituted for seamless bypass. See [environment/checks and Windows gates](../subsystems/VALIDATION.md#windows-handoff-and-evidence-checklist).
