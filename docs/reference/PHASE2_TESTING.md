# Phase 2 telemetry contract and validation

**Integration status (2026-12-02):** merged via
`integration/telemetry-controller` `74ac748` (retired; content on `development`);
the content below remains the
Phase 2 contract and Windows runbook. The low-latency follow-up adds the current
collection architecture. No Windows acceptance has been performed.

**Delivery follow-up (2026-12-02):** the baseline behavior/evidence below is
retained as history. On `development/low-latency-telemetry`, explicit 20ms flush
requests, a dedicated measurement owner, bounded reordering and a separate
25ms provisional view supersede the collection architecture described below.
Confirmed windows, the 1.25s holdback and the measurement-age fix remain.
Use [TELEMETRY_LATENCY.md](./TELEMETRY_LATENCY.md) for the current contracts,
alternative comparison, deterministic checks, benchmarks, Windows utility and
reproducible acceptance procedure. No Windows improvement is claimed yet.

Date: 2026-12-02. Owner: local development agent. Branch:
`development/phase2-fps-telemetry`. Starting commit:
`6d3b4f503b1e87b99c6efcfc11897893481b2a18` (inspected `origin/main`).
That merge includes Phase 1 diagnostic delivery
`e9d0ebd8699fe93c118cf28bb16f15ad3e8ba40c` from
`investigation/phase1-native-capabilities`. Both remote heads were fetched before
implementation. The diagnostic, its check project, native ABI/profile/STA owner,
hotkey, manifest, original Win32 probe and license are preserved. No concurrent
implementation edits were observed; pre-existing untracked Finder metadata was
left untouched. This branch depends on the merged diagnostic baseline, not on
successful Phase 1 Windows experiments. Native questions remain unresolved.

See [architecture](./ARCHITECTURE.md#3-fps-monitoring-and-telemetry),
[decisions](./DECISIONS.md), [roadmap](./ROADMAP.md), and
[progress](../history/PROGRESS_ARCHIVE.md). The [Phase 1 Windows runbook](../../experiments/native-fg-probe/README.md)
continues to govern native settings experiments.

## Implemented contract

[Telemetry.cs](../../telemetry/Telemetry.cs) defines the portable clock, options,
identities, health/validity and immutable snapshots. [Frame aggregation](../../telemetry/Telemetry.cs)
has one writer; concurrent consumers read `Latest`. Windows collection uses
[EtwFps.cs](../../openls/EtwFps.cs) and a [bounded SPSC queue](../../telemetry/PresentEventQueue.cs).
No native DLL or Windows API is required by the portable library/checks/benchmark.
There are no new package dependencies.

Each window provides native/output process present-start estimates, counts,
coverage duration/fraction, age of last accepted event at publication, attribution,
validity, optional frame-time statistics, and a ratio only when both rates are
valid and native is positive. Snapshot timestamp and measurement endpoint are
separate monotonic ticks with an explicit frequency. Target identity includes
window, generation, both PIDs and UTC creation-time tokens. UTC is never used
for duration calculations. Sample count means presents in the window; coverage
means elapsed observation in this target epoch, not verified displayed frames
or a statistical confidence interval. Counts/coverage remain diagnostic when
invalid; consumers must use validity/rates, not infer a rate from those fields.

The rolling interval is open at its start and closed at its endpoint. No partial
window rate is exported. Short/medium/long durations, cadence, freshness, delivery
allowance and capacities are configurable through immutable `TelemetryOptions`
and validated together. Production CLI compatibility retains `--fps-window` for
the long window (finite 0.1..30 seconds); shorter configured long windows clamp
the other two durations. This task adds no runtime settings interface.

| State | Numeric rate | Meaning |
|---|---|---|
| Warmup | null | Full requested event-time window not yet covered |
| Valid | present count / window seconds | Complete fresh observation, supported process attribution |
| ZeroActivity | 0 | Complete quiet window with supported attribution and no freshness expiry |
| Stale | null | Measurement endpoint or last event older than the freshness bound at consumption |
| UnsupportedAttribution | null | No observed matching process DXGI activity; renderer/API support cannot be inferred |
| TraceFailure | null | Session/query/consumer/sampler failed; zero native FPS is not inferred |
| PermissionFailure | null | ETW start/provider/open or process-identity access denied |
| EventLoss | null | ETW-reported loss, queue/history overflow, or event arriving behind published endpoint |
| ClockError | null | Clock reversal, future timestamp or per-stream timestamp reversal |
| TargetExited | null | Retained process exited or HWND no longer belongs to it |
| Stopped | null | No active telemetry target, explicit stop, or completed disposal |

Before observing events, the Windows adapter uses unsupported attribution. Seeing
matching events establishes process aggregation only. A quiet stream is never
assumed supported just because a trace is running. Valid zero is possible after
previous activity and before freshness expiry; after expiry it is stale. Pure
tests can explicitly supply trusted attribution for a silent known stream.
Health failures latch for the epoch; a new target generation starts a new epoch.
An actual trace failure/loss requires a new collector instance, not just a target
change. The adapter does not retry/restart capture or trace automatically.

Present-starts do not prove display, unique frame content, capture consumption,
native profile adoption or latency. All chains in the matching PID are summed.
Even one visible chain does not prove the HWND owner is the renderer. Child GPU
processes, isolated swap chains, Vulkan/OpenGL and displayed-frame timing remain
unsupported. Frame-time count/mean/min/max/population standard deviation are
implemented for caller-verified `SingleSwapChain` streams only. Windows payloads
are not parsed, so this backend never supplies those statistics. No percentile,
GPU time, input-latency or synthetic-frame claim is made.

## Window and delivery investigation

Candidate defaults are 250ms, 1s and 5s, published nominally every 100ms. These
are experimental parameters, not production timing or performance requirements.
With a simulated steady 100 FPS stream dropping to 20 FPS at t=5s, at t=5.25s:

| Window | Estimate | Full replacement time after a sustained step | One-present quantization |
|---|---|---|---|
| 250ms | 20 FPS | 250ms | 4 FPS |
| 1s | 80 FPS | 1s | 1 FPS |
| 5s | 96 FPS | 5s | 0.2 FPS |

The tests also verify recovery and warmup boundaries. Snapshot scheduling adds
up to one nominal cadence under an unstalled scheduler. Backend delivery adds
separate delay. These calculations are simulated filter response, not Windows
response or controller acceptance budgets. A long window smooths estimates but
can hide a severe drop; selecting policy inputs is Phase 3 work.

The Windows session requests QPC (`ClientContext=1`), and the consumer requests
`PROCESS_TRACE_MODE_RAW_TIMESTAMP`. Header timestamps use the Stopwatch/QPC
domain. The trace currently uses a one-second ETW flush timer. Publishing every
100ms cannot manufacture undelivered records. The adapter therefore experiments
with a **1.25s delivery allowance**: windows end that far behind publication time.
The pure aggregator defaults to zero allowance for synchronous simulated streams.
Windows defaults need approximately 1.5s/2.25s/6.25s for first full short/medium/long
coverage after binding, plus scheduler delay. Last-event age is measured at
publication, not at the delayed endpoint.

The read guard in [TelemetryFreshness.cs](../../telemetry/TelemetryFreshness.cs) is
shared by snapshot consumers and the legacy controller's `Rate` facade. At read
time `R`, publication `P`, measurement endpoint `E`, frequency `F`:

- Endpoint age is `(R - E) / F`, including delivery allowance plus publication age.
- Last-event age is its recorded age at `P` plus `(R - P) / F`, independently per stream.
- An age **greater than** the configured freshness limit invalidates the affected
  numeric rates, frame-time statistics and ratio. The exact boundary remains eligible.
- Clock reversal, mismatched frequency or an endpoint later than publication
  yields a clock error. Existing collection failures retain their failure state.

With the default 1.25s allowance and 2s freshness limit, a retained snapshot has
only about 750ms left before its endpoint expires, even if events newer than that
endpoint were accepted. A new publication cannot renew an unchanged endpoint.
The interval's oldest events are another window length behind that endpoint:
at publication, default short/medium/long windows span ages 1.25..1.5s,
1.25..2.25s and 1.25..6.25s respectively. The guard bounds endpoint age, not the
age of every event in an average. It suppresses expired control inputs; it does
not make the existing long-window selector responsive to short FPS drops.

The allowance is not a verified ETW upper bound. Any arrival at/before an already
published endpoint invalidates measurement; the implementation does not silently
revise a previously valid snapshot. Inter-stream ordering is independent;
per-stream reversal is a clock/order fault. Windows trials must determine whether
this conservative scheme is useful at all and whether another collection or
watermark approach is needed for responsive control. There is no promise of
sub-250ms detection from this backend. Loss queries are once per second, so
reported loss can invalidate previously provisional observations retroactively.

Default managed storage is two arrays of 32768 timestamps (512KiB payload total)
and 8192 queued value records (192KiB payload), independent of unrelated system
PID count. Objects, process/trace buffers and snapshots add overhead. History is
pruned to long-window plus delivery allowance even without regular publication;
capacities remain hard bounds if rates exceed that budget. Overflow is explicit
measurement loss. Diagnostic dump dictionaries cap distinct keys at 256 each;
dump output is diagnostic only. ETW buffers are separately bounded at 8..64 x
64KiB, subject to Windows allocation behavior. No measured Windows memory claim
is implied by these configured bounds.

## Reproduce managed verification

Use .NET 10 SDK, Release, no debugger, from the repository root. Select **10.0.404**
to reproduce this run (runtime 10.0.15). The checks are intentionally executable
assertions with nonzero failure exit, rather than a NuGet-dependent test framework;
`dotnet test` is not the runner. Both checks and benchmark run on macOS or Windows.

```sh
dotnet build tests/telemetry-checks -c Release
dotnet run --project tests/telemetry-checks -c Release --no-build
dotnet build experiments/telemetry-perf -c Release
dotnet run --project experiments/telemetry-perf -c Release --no-build
dotnet build openls -c Release
dotnet build probe -c Release
dotnet build experiments/native-fg-probe -c Release
dotnet build experiments/native-fg-probe-checks -c Release
dotnet run --project experiments/native-fg-probe-checks -c Release --no-build
dotnet publish openls -c Release -r win-x64 --self-contained false -o openls/bin/phase2-win-x64
dotnet publish experiments/native-fg-probe -c Release -r win-x64 --self-contained false -o experiments/native-fg-probe/bin/phase2-win-x64
```

Check each exit code. An offline run can add `--configfile` pointing to a temporary
NuGet configuration with `<packageSources><clear /></packageSources>` for build
and publish, with the SDK/reference packs and implicit Windows x64 apphost pack
already provisioned. Framework-dependent publishing requires a Windows .NET 10
x64 runtime on the destination. Outputs above are ignored by existing rules.
Packaging is not Windows execution. Raw private logs and binaries stay untracked.

Deterministic checks in [Program.cs](../../tests/telemetry-checks/Program.cs) cover
steady rates and ratio, drop/recovery, sparse/quiet/stale streams, exact time
boundaries, count/coverage, unsupported attribution, reliable interval statistics,
wall-clock independence, reversed/future/out-of-order/forward-jump clocks,
permission/trace/loss/stop/exit states, delayed/late events, PID reuse/target
generations, immutable concurrent reads, concurrent queue wraparound/overflow,
history/time bounds, full configuration validation, provider filtering and zero
event-loop allocation. Process creation/exit and ETW failure inputs are simulated;
tests do not invoke Windows process or trace APIs.

Measurement-age follow-up: all **150** deterministic assertions pass with SDK
10.0.404/runtime 10.0.15 on macOS ARM64. New cases exercise the same read guard
used by `Rate`: delayed endpoint versus recent publication, exact age boundaries,
delivery allowance plus read delay, republished old intervals, advancing
per-stream last-event age, expired valid zero, ratio invalidation, retained
snapshot immutability, clock faults and invalid freshness budgets. These are
portable read-guard checks, not Windows adapter or controller actuation tests.

## Managed performance characterization

[Benchmark source](../../experiments/telemetry-perf/Program.cs): one full warmup,
five measured repetitions per case, fixed operation counts, explicit checksums,
current-thread allocation counters, Stopwatch duration and GC between repetitions.
Event cases use 1,000,000 operations; snapshot cases use 10,000; read case uses
1,000,000. Event timestamps are simulated; no real-time sleep or timer is measured.
Snapshot-only cases preload five seconds at 1000 native + 2000 output presents/s.
Setup/JIT warmup is excluded. Single-chain statistics are an optional synthetic
case, not enabled in the Windows adapter. No benchmark result is a CI threshold.

Final characterization: macOS 27.2.1, ARM64, SDK 10.0.404, runtime 10.0.15, Release,
no debugger. This is managed-only evidence, with no Windows ETW, native engine,
graphics workload, GPU measurement or end-to-end timer cost.

| Case | Median ns/op | Min..max ns/op | Median bytes/op |
|---|---|---|---|
| Header predicate + same-thread queue enqueue/dequeue | 12.85 | 12.28..13.16 | 0 |
| Aggregation event, 1000 events/s simulated | 6.75 | 6.70..6.76 | 0 |
| Snapshot, process aggregate | 1778.13 | 1761.63..1788.45 | 800 |
| Snapshot, isolated chain statistics | 97279.12 | 96950.82..97838.17 | 1136 |
| Atomic snapshot read | 2.18 | 2.12..2.25 | 0 |
| Event plus snapshot every 100 events | 9.25 | 8.86..9.51 | 8.00 |

The normal snapshot object graph allocates 800 bytes in this runtime, about
8000 bytes/s at a steady ten publications/s, excluding lifecycle, timer and query
work. Mean callback cost is not measured: the filter/queue case omits unmanaged
callback dispatch, marshaling, thread contention and ETW. Allocation-free event
processing is additionally checked deterministically. Managed microbenchmarks
can be affected by tiering, caches, power state, scheduling and JIT optimization;
repeat on the target system with source/toolchain/conditions recorded.

### Focused performance-pattern review

Applied the .NET performance-analysis skill to the entire collector and three
portable implementation files, excluding generated/test/benchmark sources.
Scan execution checklist (exact matches, before finding classification):

| Recipes | Hits |
|---|---|
| IndexOf(string), Substring, StartsWith/EndsWith(string), Contains(string) | 0 each |
| ToLower/ToUpper(), three-Replace chains, params signatures, LINQ on chars | 0 each |
| async void, static Dictionary, static FrozenDictionary | 0 each |
| new List, new Dictionary, CurrentCulture comparer | 0 each |
| Select/Where/Cast/Take/Aggregate | 2, both diagnostic summary methods |
| Sealed / unsealed leaf classes | 5 / 0 (5 of 5 sealed) |
| Result/Wait/GetResult | 1, disposal awaits sampler completion synchronously |
| Task.Run | 1, one sampler at startup |
| ContainsKey | 2, capped diagnostic counters; no ContainsKey-plus-indexer pattern |
| stackalloc, string.Format, Regex, JsonSerializer, HttpClient | 0 each |

Manual review also checked repeated awaits/enumeration, temporary arrays, boxing,
string chains and adjacent shared counters. There is no normal event-path LINQ,
I/O, logging, lock, per-event reference allocation or per-event process discovery.
Cold diagnostic LINQ/counters stay as-is. Fixed lifetime history/queue arrays are
intentional; pooling would complicate ownership without removing per-event work.

Info: one synchronous disposal wait is intentional to serialize shutdown. The
sampler runs on the thread pool and uses `ConfigureAwait(false)`; no callback or
UI synchronization context is awaited. Windows API call hangs and actual teardown
still require runtime trials. Adjacent SPSC indices may share cache lines; no
padding optimization is claimed without cross-thread target measurements.

| Severity | Unresolved findings | Top item |
|---|---|---|
| Critical | 0 | None found in focused review |
| Moderate | 0 | None found in focused review |
| Info | 1 | Intentional synchronous disposal wait; validate on Windows |

This AI-assisted pattern review can miss issues or produce false positives;
benchmarks, runtime validation and human review remain necessary.

## Windows acceptance runbook (not executed here)

Use native Windows x64 with a suitable GPU, known DXGI workload, pinned external
observer and .NET 10 SDK/runtime. Record exact commit/SDK/runtime, Windows build,
CPU/GPU/driver, display/refresh, workload/render PID/swap chains, observer version,
trace settings/loss and elevation/group membership. For frontend output tests,
record the legitimately installed engine version/SHA-256 and full settings.
Test WGC and DXGI independently with `--no-auto-fg`; no FG behavior is being
validated by this task. Keep other applications/private titles out of reports.

1. Reproduce builds/checks/publishing above. Run `--fps-dump 15` on a controlled
   DXGI workload and independently verify provider GUID, event ID/version, keyword,
   raw-QPC units/frequency/epoch and one-count-per-start. Compare to pinned observer
   records; exclude stop events and unrelated same-ID providers. Record missing
   APIs as unsupported; do not guess payload layouts.
2. Run `--no-auto-fg --fps-line 100 --fps-window 5`. Establish correct source HWND
   and render PID, frontend output PID and any additional chains. Use stable
   externally verified caps (e.g. 30/60/120 FPS), then controlled drops/recovery,
   sparse presents and complete pauses. Use the **same event-time intervals** to
   compare the three snapshot windows; do not compare delayed estimates with
   observer current-time rates. The console shows only the long window; a debugger
   or small test caller can inspect all three immutable windows.
3. Before acceptance, derive numeric tolerances from event-count quantization
   (`1 / windowSeconds` per event), observer timestamp error and measured delivery
   lateness. Report counts, coverage, errors and outliers. Measure raw-event to
   callback delay, publication delay/jitter and time to full windows. Validate or
   reject the 1.25s allowance and 2s freshness bound under CPU/GPU load. Do not
   accept the 100ms cadence as an event-delivery guarantee.
   Complete the dedicated delivery-age investigation below before accepting
   these defaults for a responsiveness policy.
4. Test unknown/child renderers, multiple chains and non-DXGI workloads; verify
   unsupported attribution stays null. Verify initial warmup, fresh valid zero,
   stale data, trace termination, access denied, process-identity access denied,
   reported ETW loss and overload all remain distinguishable. External trace stop
   must immediately disable numeric reads, without native settings/capture calls.
5. Close the source, rapidly replace targets and exercise real PID reuse. Verify
   old handles/creation tokens remain bound to old instances, old buffered events
   cannot seed new histories, off/on resets both streams, and repeated status
   callbacks for one target do not reset warmup. After same-PID replacement, the
   old request remains invalid until a new explicit session/target request.
6. Start two collector instances and compare unique session ownership. Dispose
   either, deny provider/start access, force consumer failure, then interrupt
   startup/shutdown repeatedly. Verify no other session is stopped, no callbacks
   access freed state, no handles accumulate and sampler exits before teardown.
   Test Ctrl+C and abrupt process death separately. Do not stop broad session-name
   prefixes; inspect and remove only a confirmed orphan owned by the test process.
7. Measure managed CPU/time/allocation, process handles/private bytes, ETW buffers,
   loss and snapshot jitter with monitoring off/on, dump separately, both capture
   APIs and increasing event rates. Run long sessions and repeated target changes.
   Compare native workload FPS/pacing to an observer-only baseline. Set response,
   overhead and pacing budgets from those measurements before marking acceptance.
   The current benchmark excludes timers, process checks, native trace queries,
   buffer delivery, callback cost and GPU/native work.

### Delivery-age and drop-response investigation

This is an explicit pending Windows gate (Q-024), independent of the rate-count
accuracy check. Run with automatic native switching disabled. Use externally
timestamped sustained FPS drops/recovery (for example 120 to 20 and back), short
100ms/250ms/1s dips, sparse frames and complete pauses. Repeat under idle,
CPU pressure, GPU saturation and competing ETW traffic; test WGC and DXGI
independently. Retain raw observations privately and publish sanitized summaries.

1. In a diagnostic caller/debugger, record event QPC, callback arrival QPC,
   publication QPC, measurement endpoint and consumer-read/evaluation QPC. Record
   target generation, selected window, counts/coverage, last-event age, validity,
   trace loss and known workload-step QPC. Keep this instrumentation out of the
   normal ETW callback hot path. Verify the shared QPC clock domain first.
2. Report event-to-callback delay, allowance (`P - E`), publication-to-read delay,
   endpoint-to-read age and oldest interval age (endpoint age plus window length).
   Include p50/p95/p99/max, outliers, scheduling stalls, bursts and arrivals behind
   published endpoints. Do not treat 1.25s as a measured bound or freshness as a
   guarantee that the selected average reflects current performance.
3. From the known drop/recovery instant, measure time until each window first
   changes, crosses the intended policy threshold and fully replaces the old
   interval. Record endpoint age at each decision in a dry-run evaluator with no
   native calls. Report delivery, averaging, publication/evaluation scheduling,
   persistence and remaining dwell separately; native actuation delay is a later
   capability-dependent measurement. Repeated publications of old evidence must
   not be counted as independent recovery observations.
4. Retain a snapshot for more than 750ms beyond publication at the default delay;
   reads past the 2s endpoint bound must be stale even when last-event age at
   publication was low. Also exercise fresh publications of old endpoints and
   per-stream last-event expiry with a still-young endpoint. Verify null rates,
   cleared ratios, unchanged retained snapshots and no new mode decision from
   expired data. Separately measure trace failures/loss; never interpret them as
   zero native FPS.
5. Establish measured response budgets before accepting any defaults. If delivery
   or filtering hides consequential drops, reject the settings/backend for that
   policy and investigate a validated lower-delay collection/watermark approach.
   Changing the 100ms publication interval alone cannot solve delayed ETW data.
   Keep Phase 3 policy and Phase 4 capture-preserving actuation gates open.

No controlled Windows workload, ETW permission/loss/lifecycle test, raw-QPC runtime
verification, native frame-generation/capture continuity, GPU overhead or input
latency test has run on this Mac. Phase 2 Windows acceptance remains pending.
