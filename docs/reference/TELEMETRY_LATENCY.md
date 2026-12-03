# ETW delivery latency investigation and Windows validation

**Integration status (2026-12-02):** merged via
`integration/telemetry-controller` `82399a1` (retired; content on `development`);
this runbook remains the
delivery contract and Windows validation procedure. Windows acceptance is still
pending.

Implementation date: 2026-12-02. Base: measurement-age fix
`789e254c5a269d0f39e8819710f5b0765c3f5888`. Branch:
`development/low-latency-telemetry` (retired; commit `bd7c4f4`). This is a collection/measurement change;
no Phase 3 controller, native settings change or capture restart is added.
Windows acceptance is **pending**. No Windows latency percentile is available.

## Root cause and evidence

The base adapter requests real-time ETW, raw QPC, 64KiB buffers, minimum 8 and
maximum 64 buffers, and `FlushTimer=1`. A dedicated `ProcessTrace` thread invokes
callbacks; a thread-pool `PeriodicTimer` drains the queue and publishes every
100ms. The aggregator then deliberately ends every interval 1.25 seconds behind
publication. That holdback was a conservative hypothesis for one-second buffered
delivery plus slack, not a measured upper bound. A 250ms window describes old
activity when its endpoint is 1.25 seconds old. The five-second legacy average
adds another independent smoothing delay. Freshness rejection fixes neither.

[Microsoft's session properties documentation][properties] specifies seconds,
a minimum automatic flush interval of one second, and a default one-second
timeout for real-time `FlushTimer=0`. It also describes per-processor buffers
(at least two per logical processor unless disabled) and Windows adjustments to
requested buffer counts. Sparse events distributed across CPUs may take a long
time to fill individual buffers. Smaller buffers alone cannot bound that wait.
The old 8..64 request was not necessarily the effective allocation on larger CPUs.

[ControlTrace][control] supports explicit flushes of active buffers. It returns
session statistics, but a successful flush is not a documented callback-completion
barrier or proof that every earlier event was delivered. [ProcessTrace][processing]
serializes callbacks and attempts timestamp ordering, with documented exceptions.
Its scheduling and the provider's logging work remain Windows variables; there
is no documented hard sub-100ms delivery guarantee. QPC avoids wall-clock changes.

Reviewed Intel PresentMon at
[`926d41068172fdfa277efed8a8f8c70c99c8f5f0`][presentmon]:
[trace session][pm-session] requests 64KiB and 256..1024 buffers for its broader
provider workload. The [real-time service][pm-realtime] has an explicit
`EVENT_TRACE_CONTROL_FLUSH` operation and separate consumer/output threads; the
output worker blocks on events-ready/quit signals. The older console
[output worker][pm-output] sleeps 100ms. These are different output architectures;
copying the console cadence or its multi-provider analysis does not solve ours.
[Maintainer investigation #640][pm-cpu] reports the CPU cost of precise waiting
and an observed delivery penalty around twice the flush-period increase on their
test systems. Those are upstream observations, not openls measurements.

[CapFrameX's capture service][capframe] and [OCAT's consumer][ocat] also use
PresentMon infrastructure. Neither establishes a separate, guaranteed immediate
cross-process presentation API. No upstream code or dependencies were imported.

## Technical alternatives

Latency and overhead below are engineering expectations unless explicitly marked
as source behavior. They require the Windows comparison below.

| Approach | Expected latency | CPU/memory cost | Reliability, compatibility and complexity | Decision |
|---|---|---|---|---|
| Automatic real-time ETW only | Sparse buffers can wait approximately the one-second timer, plus processing | Lowest periodic control cost; per-CPU buffer pool | Same DXGI coverage; simple, no subsecond timer option | Retain as diagnostic comparison, unsuitable fast-path basis |
| Smaller 4/16/32KiB buffers | Earlier fills under sufficient traffic; no sparse-stream bound | More buffer turnovers, smaller events must fit; potentially lower memory | Windows can adjust; large events can be lost; low complexity | Utility supports 4..64KiB; preserve 64KiB default pending evidence |
| Explicit timed flushing | Target event-to-callback <100ms with 20ms requests; not guaranteed | At most roughly 50 flush requests/s plus 50 queries/s, slower when calls/waits stall; extra worker | Supported existing Windows API; no callback-completion guarantee; moderate complexity | Selected; ordinary interruptible waits, no timer-resolution change/spin |
| Adaptive flushing | Potentially similar active latency with fewer idle calls | Additional control state; estimating demand during silence is difficult | Slowdown exactly when FPS falls can hide a drop; needs hysteresis and Windows evidence | Defer until fixed-period baseline is measured |
| Disable per-CPU buffering | Could reduce sparse buffer fragmentation | Shared producer contention; system-dependent | Not a delivery SLA; changes producer scheduling tradeoffs | Keep per-CPU default; measure explicit flushing first |
| Short/dynamic confirmed watermark | Removes some measurement holdback, not delivery time | Small estimator cost | Recent delay percentiles cannot bound unseen tail events; silence is ambiguous; retroactive faults likely | Reject automatic shrinkage without a progress/completeness contract |
| Provisional + confirmed views | Fast view available after delivered records and nominal 25ms publication; confirmed remains delayed | Fixed extra histories and snapshot objects | Explicit uncertainty; fast undercount possible; confirmation retains late/loss guards; moderate complexity | Selected; no recovery or controller actuation uses fast data |
| Embed PresentMon analysis/service | Upstream real-time flush/event-ready architecture; IPC/analysis add cost | Larger provider set, memory and deployment/dependency burden | Better renderer/chain/API analysis; significant integration and compatibility work | Next backend experiment if narrow ETW fails, not silently added |
| DXGI frame statistics / waitable swap-chain object | Potentially immediate for an owned swap chain | Low local query cost | [Statistics][dxgi] need a swap-chain interface and have presentation/multi-monitor restrictions; HWND alone supplies no interface to another process | Not an external game observer with this ABI |
| DWM/capture callbacks | Compositor or capture cadence | Different work and resources | [Modern DWM timing][dwm] requires null HWND; capture/output cadence is not native game presentation | Cannot substitute for native FPS attribution |
| Application instrumentation / Present hook | Could avoid ETW delivery buffering | IPC or injected-hook overhead | Requires workload cooperation or injection/anti-cheat compatibility; new product boundary | Cooperative workload is ground truth for tests; no production hook introduced |

## Implemented architecture and uncertainty

```text
DXGI present-start / QPC
  -> ETW per-CPU buffers <- separate 20ms explicit flush + QUERY worker
  -> normal-priority ProcessTrace callback (capture callback QPC)
  -> fixed SPSC queue
  -> dedicated single measurement owner (interruptible nominal 10ms wait)
     -> provisional event-time count, no delivery holdback, nominal 25ms publication
     -> bounded per-stream reorder storage
        -> confirmed 1.25s endpoint, nominal 100ms publication
  -> one immutable snapshot reference, two explicitly separate contracts
```

See [adapter](../../openls/EtwFps.cs), [delivery measurement](../../telemetry/DeliveryMeasurements.cs),
[configuration/contracts](../../telemetry/DeliveryOptions.cs),
[aggregator](../../telemetry/Telemetry.cs), and [read guards](../../telemetry/TelemetryFreshness.cs).

- `Short`, `Medium`, `Long`, `Rate(pid)` and console rates remain confirmed.
  The 1.25s holdback and event-time read freshness fix remain. The old selector
  still uses the long window; it has **no new protective decision path**.
- `Provisional` is a separate object with `Provisional` or `Unavailable`
  confidence and per-stream status. Its count covers delivered event times in
  `(now-shortWindow, now]`. An undelivered tail biases it downward, even with
  `Available` status. It is a potentially conservative protective observation,
  **never proof of actual zero, complete telemetry, or recovery**. There is no
  correction based on assumed missing-event rates, and no dynamic watermark.
- Fast numbers require full warmup, observed process attribution, recent native
  event time and loss query, no queue backlog, and no recent >100ms delivery or
  owner-publication stall. A delivery breach suppresses that stream for a full
  short window. Read-time guards also advance fast endpoint/event/loss-check age.
  `MaximumObservedDeliverySeconds` is the epoch maximum of observed callback lag,
  not a bound on unobserved events. Missing activity remains uncertain.
- Pending records are sorted independently by stream before confirmation. Normal
  append is O(1); reordered insert is a bounded O(n) shift. Cross-stream order is
  independent. Same-stream equal timestamps are counted as **ambiguous**, never
  silently counted twice. Without a verified sequence/chain identifier, identical
  headers cannot distinguish duplication from two real same-tick presents.
  Both cases invalidate this epoch. Delayed duplicate keys behind the confirmed
  endpoint are late-event loss. This is detection of ambiguity, not universal
  deduplication of provider records whose timestamps differ.
- The confirmed drain endpoint is captured once. Aggregation uses exactly that
  endpoint and its retention boundary even if QPC advances during processing.
  Late arrivals behind that endpoint, queue/history overflow, native loss and
  clock faults invalidate rates. No previously confirmed interval is revised.
- Target generation, HWND ownership, retained process handles/creation tokens,
  pre-binding record rejection, manual off/on invalidation and unique session
  ownership remain. Process checks/draining are single-owner; flush calls cannot
  block that owner. Shutdown cancels/joins both workers before stopping the
  owned trace. Native `ControlTrace` itself has no added timeout; shutdown under
  a stuck OS call remains a Windows test, with external watchdog supervision.
- Only the narrow existing DXGI process attribution is supported. No payload
  schema, swap-chain association, native ABI, capture API or manifest changed.

Defaults reserve two confirmed arrays (512KiB payload), four ordered timestamp/
consumption-time arrays (2MiB), and 8192 queued 32-byte value records (256KiB):
approximately 2.75MiB payload plus objects/snapshots/process handles/ETW buffers.
All capacities are validated hard bounds; histories are pruned. Snapshot graphs
allocate at publication, not per normal event. ETW requests minimum 8 and maximum
`clamp(2*Environment.ProcessorCount,64,1024)` 64KiB buffers, allowing Windows to
adjust. Query results above 64KiB or 1024 buffers fail closed; configured limits
are not a claim about total kernel memory. No aggressive busy-wait/high-resolution
timer or priority change is used. Existing `--fps-dump` behavior is preserved.

## Optional instrumentation

[PipelineDiagnostics](../../telemetry/PipelineDiagnostics.cs) is null/disabled normally.
The standalone [utility](../../experiments/telemetry-latency/Program.cs) enables it
explicitly. Histograms/counters separately record:

| Stage | Clock observations / sampling |
|---|---|
| Event -> callback | Raw event QPC to callback QPC, matched bound processes only |
| Callback -> consumption | Queued callback QPC to owner Add time |
| Consumption -> publication | Owner consumption to first provisional publication; separately to confirmation |
| Publication -> consumption | `PublishedTimestamp` to first snapshot read for each publication, separately per path |
| Actual step -> observable response | Workload-authored QPC marker to first read crossing a specified threshold; per path |
| Endpoint age | Read QPC minus each measurement endpoint |
| Flush cadence/cost | Actual request spacing, call duration/count/error; effective buffer counts/writes from QUERY |
| Loss/ordering | ETW events/buffers lost, queue drops/high-water sample, late callback count, late/ambiguous/reordered counts |

`Timestamp` retains computation-time provenance for freshness. `PublishedTimestamp`
marks publication separately; stores and timestamp reads are adjacent, not a
nanosecond-level atomic timing primitive. Fixed histogram upper bounds have 1ms
resolution, exact observed maximum, and explicit >10s overflow. Median requires
20 samples, p95 100 and p99 1000; unavailable percentiles are null. Histograms
are cumulative for the collector lifetime. Ten histograms plus two bounded
diagnostic timing arrays consume approximately 910KiB payload at default queue
capacity. Diagnostic overflow is counted and makes a complete-population claim
invalid. Record counters and failed/unavailable trials, not just successful tails.

There is no new Phase 3 controller, so read latency currently measures this utility
or legacy readers. The same hook is available for a future controller. Diagnostic
CSV output, process-memory sampling and histogram updates add overhead; benchmark
them separately from normal operation. Process working set excludes ETW kernel
pool accounting. Sparse/unsupported streams must not produce invented percentiles.

## Reproduce portable validation

Use .NET 10 SDK and Release, no debugger. These are executable assertion runners,
not `dotnet test` projects; there are no package dependencies.

```sh
dotnet build tests/telemetry-checks -c Release
dotnet run --project tests/telemetry-checks -c Release --no-build
dotnet build experiments/telemetry-perf -c Release
dotnet run --project experiments/telemetry-perf -c Release --no-build
dotnet build experiments/telemetry-latency -c Release
dotnet publish openls -c Release -r win-x64 --self-contained false -o openls/bin/latency-win-x64
dotnet publish experiments/telemetry-latency -c Release -r win-x64 --self-contained false -o experiments/telemetry-latency/bin/latency-win-x64
```

The unchanged 150 assertions are still executed first. [Additional checks](../../tests/telemetry-checks/DeliveryChecks.cs)
cover immediate/burst/delayed delivery, independent confirmation, sudden drops,
short dips/recovery, reordered/ambiguous/late events, queue/history saturation,
clock errors, CPU-owner stalls, stale loss queries, trace failure and new epochs,
target generations, retained immutable fast snapshots, zero normal event
allocation, advancing QPC during publication, histogram evidence thresholds,
and 1000 simulated seconds of bounded retention. These are not Windows tests.

Verified 2026-12-02 on macOS 27.2.1 ARM64, SDK 10.0.404/runtime 10.0.15, Release:
150 original telemetry assertions, 1358 delivery assertions, and 54 existing probe
checks pass. Application, telemetry library/checks, benchmark, Windows utility and
native probe/checks build with zero warnings/errors. The unchanged Win32 probe
builds with its existing CS8632 nullable warning, zero errors. Application, latency
utility and native probe publish as framework-dependent Windows x64 packages;
all three apphosts are inspected as PE32+ x86-64. None was executed on Windows.

Managed benchmark (1,000,000 events, 10,000 snapshot operations, 1,000,000 reads,
one full warmup and five repetitions, current-thread allocation accounting):

| Operation | ns/op min / median / max | Median bytes/op |
|---|---|---|
| Header filter + queue round trip | 11.82 / 11.92 / 12.24 | 0 |
| Original aggregator event | 7.66 / 7.69 / 7.80 | 0 |
| Process-aggregate snapshot | 1709.44 / 1721.67 / 1763.78 | 816 |
| Single-chain snapshot (synthetic only) | 97066.01 / 97197.98 / 97287.02 | 1152 |
| Atomic read | 2.13 / 2.14 / 2.19 | 0 |
| Original event + 100ms snapshots | 8.93 / 9.21 / 9.65 | 8.16 |
| Dual path + 25ms/100ms publications | 34.65 / 35.88 / 62.73 | 22.88 |
| Dual path + diagnostics + publications | 58.73 / 61.11 / 80.41 | 22.88 |

The last two rows use 1000 simulated presents/s, 1.25s confirmation delay and
process attribution. Their bytes/op amortize snapshot allocations; separate
tests confirm zero normal Add allocations with diagnostics both off and on.
Times are throughput costs, not per-event latency percentiles or Windows overhead.

Deterministic 100->20 FPS step at t=2s, recovery at t=4s, 20ms delivery bursts,
250ms fast window, 25ms fast/100ms confirmed publication: delivery delay parameters
0/20/80ms all yield the first provisional `<50` observation at +150ms; the confirmed
short window first crosses at +1500ms. Delivery parameters 250/1000ms suppress the
fast number and retain confirmed correctness. The 80ms case has a downward-biased
delivered baseline, so its simulated return-toward-baseline test uses 60 FPS;
0/20ms cases use 90 FPS. These are not comparable recovery guarantees. Confirmed
recovery returns to 100 FPS in every case. The 50ms no-present dip yields 80 FPS
in the fast view and later recovers. A 1000-second managed simulation retains
bounded history/pending counts without loss. No OS scheduler or ETW is simulated
as a verified Windows implementation.

Focused performance scan checklist before classification: string IndexOf/
Substring/StartsWith/EndsWith/Contains-literal/ToLower/ToUpper/Replace patterns 0;
params arrays 0; per-call List/Dictionary 0; static Dictionary/FrozenDictionary
0/0; regex 0; hot-path LINQ 0 (two existing diagnostic-only Select calls);
string.Format/stackalloc/sync-over-async/network patterns 0; leaf classes sealed
10/10. Eight fixed array declarations are persistent storage, not event allocations.
No actionable API allocation-pattern finding remains in the event path. Static
inspection is supplemented by measured allocation assertions and the benchmark;
it is not a Windows performance certification. Worst-case reordered O(n) insertion
and native flush/query overhead still require loaded Windows trials.

## Windows procedure and acceptance gates

1. Record branch/SHA, OS build, CPU/logical cores, GPU/driver, power mode,
   display/refresh/VRR, runtime, workload/API/PID/creation token/HWND and swap-chain
   count. Use Windows x64 .NET 10. Run with ETW permissions (administrator or
   Performance Log Users). Keep results outside tracked source. No DLL is needed
   for this standalone collector. For later WGC/DXGI integration trials, record
   the legitimately installed engine version/hash and settings separately.
2. Use a controlled **single-chain DXGI** workload that logs actual `Present`
   starts and rate changes using `QueryPerformanceCounter`. For example, instrument
   the [Microsoft D3D11 tutorial workload][workload] with a paced `Present` loop.
   At the exact rate-change assignment, append the QPC marker; log each actual
   present too. Record 100->20->100 FPS, >=3s between steps, plus 50/100/200ms dips,
   paused/quiet windows and 30/60/120/240 FPS baselines. A limiter setting or a
   keypress alone is not the actual observed FPS change. Verify actual workload
   intervals and process attribution against its journal and an independent
   PresentMon trace. Sleep pacing jitter belongs in the workload evidence.
3. Get the workload's actual top-level HWND (decimal). A simple PowerShell lookup
   is `$targetWindow = (Get-Process -Id <workloadPid>).MainWindowHandle.ToInt64()`;
   reject zero or an owner that is not the renderer. Do not substitute a browser
   HWND for its renderer subprocess. Start recording before the workload steps:

   ```powershell
   .\telemetry-latency.exe --hwnd $targetWindow --seconds 120 --csv .\flush20.csv --steps .\steps.csv
   ```

   `--steps` is optional. The workload writes it during the run; the utility reads
   it afterward. Header: `qpc,direction,threshold_fps`. Subsequent rows contain
   ascending actual step QPC, `below` or `above`, and positive threshold, e.g.
   a 100->20 drop with threshold 50 and a later recovery with threshold 90.
   Use actual QPC integers from that workload, not illustrative timestamps.
   Each response also requires a fresh pre-step rate on the other side of the
   threshold; already-crossed/missing baselines are ineligible. Drop and recovery
   distributions are separate. [Portable response checks](../../tests/telemetry-checks/DeliveryChecks.cs)
   protect against crediting old endpoints or invalid samples as fast response.
   The utility never changes workload pace or FG settings. It writes snapshot
   CSV, `.summary.json`, and optional `.responses.json`; existing files are refused.
   Nonzero exit means failed collection/configuration, not a passed trial.
4. Repeat each condition at least five times with fresh collectors and files.
   Isolate changes: `--flush-ms 0` keeps automatic one-second delivery as a
   confirmed-only comparison; the provisional columns are then explicitly
   unavailable (`AutomaticOnly`) and must not be read as fast telemetry. Compare
   10/20/50/100ms. Compare buffers with `--buffer-kb 4`, `16`, `32`, `64`.
   To also approximate prior owner cadence use `--drain-ms 100 --fast-ms 100`;
   this is an experimental control using the new adapter, not the exact old
   binary. Keep `--confirmed-delay-ms 1250`; smaller values are research trials
   that may fail late-event checks, never an automatically selected watermark.
5. Run idle, CPU-saturated, GPU-limited, foreground/background, multi-core
   migration, unrelated high-present-rate apps, multiple displays and long
   sessions. Use an external watchdog for stuck shutdown. Inspect callback,
   queue, publication and read distributions separately; report median/p95/p99/
   maximum only at sufficient sample counts, plus all losses, unavailable reads,
   unmatched steps and ambiguity. The summary includes CPU core-percent (100%
   equals one full core), sampled working set and managed allocation, with
   diagnostic overhead included. Compare against external measurements with
   normal diagnostics disabled before adopting an overhead budget.
6. Validate target exit/HWND reuse, off/on generation replacement, ETW permission
   denial, forced stop of the **owned** session, queue saturation and recovery
   using a new collector. Trace failure never reports zero. Then test WGC and
   DXGI **independently**, using the real application: unchanged dump/readout,
   no extra capture lifecycle operations, correct native/output attribution.
   This utility's own PID normally has no output presents and stays unsupported.

Targets to evaluate, not results: event->callback p95/p99 <100ms where achievable;
protective fast threshold observation around <=250ms for a specified severe step;
no unnoticed losses/duplicates/order errors; stable bounded memory after warmup;
low CPU cost relative to no-explicit-flush control. Agree a measured overhead
budget before release. Report full-window replacement separately (250ms plus
delivery/publication/read delay); threshold crossing can precede replacement.
No inference of improved input latency follows from FPS telemetry alone.

If <100ms fails, first locate the stage: low flush spacing but high callback lag
implicates provider/ETW/ProcessTrace scheduling; small callback lag with high
queue delay implicates the owner; high publish/read delay implicates consumers.
Use WPR/WPA to distinguish provider logging, per-CPU flush and consumer scheduling
under the exact failing workload. Compare PresentMon's real-time service on that
same machine. If its delivery succeeds while ours fails, investigate its session,
filtering and event-ready path; if both fail, trial a cooperative presentation
channel before considering injection. Do not lower a watermark to hide failure.
Q-024 and Windows acceptance remain open until this evidence exists.

[properties]: https://learn.microsoft.com/en-us/windows/win32/api/evntrace/ns-evntrace-event_trace_properties
[control]: https://learn.microsoft.com/en-us/windows/win32/api/evntrace/nf-evntrace-controltracew
[processing]: https://learn.microsoft.com/en-us/windows/win32/api/evntrace/nf-evntrace-processtrace
[presentmon]: https://github.com/GameTechDev/PresentMon/commit/926d41068172fdfa277efed8a8f8c70c99c8f5f0
[pm-session]: https://github.com/GameTechDev/PresentMon/blob/926d41068172fdfa277efed8a8f8c70c99c8f5f0/PresentData/PresentMonTraceSession.cpp
[pm-realtime]: https://github.com/GameTechDev/PresentMon/blob/926d41068172fdfa277efed8a8f8c70c99c8f5f0/IntelPresentMon/PresentMonService/RealtimePresentMonSession.cpp
[pm-output]: https://github.com/GameTechDev/PresentMon/blob/926d41068172fdfa277efed8a8f8c70c99c8f5f0/PresentMon/OutputThread.cpp
[pm-cpu]: https://github.com/GameTechDev/PresentMon/issues/640
[capframe]: https://github.com/CXWorld/CapFrameX/blob/master/source/CapFrameX.PresentMonInterface/PresentMonCaptureService.cs
[ocat]: https://github.com/GPUOpen-Tools/ocat/blob/master/PresentMon/PresentData/PresentMonTraceConsumer.cpp
[dxgi]: https://learn.microsoft.com/en-us/windows/win32/api/dxgi/nf-dxgi-idxgiswapchain-getframestatistics
[dwm]: https://learn.microsoft.com/en-us/windows/win32/api/dwmapi/nf-dwmapi-dwmgetcompositiontiminginfo
[workload]: https://github.com/microsoft/DirectX-SDK-Samples/tree/main/C%2B%2B/Direct3D11/Tutorials
