# WIN-001 Windows testing runbook

Source commit `{{SOURCE_COMMIT}}`. Package built `{{BUILT_AT}}`.

This runbook executes the Windows windows that remain open for Phase 1 native
capabilities, Phase 2/low-latency telemetry, and the INT-002 reconciled policy.
It does not authorize Phase 4 native actuation and does not merge anything to main.

---

## 1. Evidence vocabulary

| Label | What it establishes |
|---|---|
| Source-verified | Code/contract at the packaged commit; not native execution |
| Managed result | Assertion runner or benchmark on this Windows host; deterministic code only |
| Simulation | Modeled clock/events; no Windows scheduling, ETW, GPU or native calls |
| Native runtime evidence | Engine version/hash + Windows/GPU/workload conditions + observation |
| Proposal | Needs separate authorization and acceptance evidence |

A probe exit code of 0 means the **observation schedule completed**. It does not
mean the engine adopted settings. An active status callback does not confirm
adoption. Continuous presents do not prove capture-resource preservation. A trace
failure is never zero native FPS. Higher output FPS is not lower input latency.

## 2. Preconditions and record keeping

Record for every session:

- package `PROVENANCE.json` source commit, Windows build, CPU, logical cores, power plan;
- GPU name, driver version/date, display resolution/refresh, VRR and HDR state;
- engine path, SHA-256, file/product version (the path is sanitized later);
- capture API (WGC or DXGI), workload configuration, target PID/HWND;
- elevation / *Performance Log Users* membership and whether other capture tools run;
- every failed, interrupted, unavailable or ambiguous trial.

Do not modify the installed application, engine files, system graphics settings, or
security configuration. Close other Lossless Scaling/openls instances before probes.
Keep one display configuration while comparing conditions.

## 3. Tools

| Tool | Purpose |
|---|---|
| `openls.exe` | Frontend CLI; `--probe`/`--diagnose` establish engine load/init on this PC |
| `probe.exe` | Isolated Win32 `RegisterClassExW` regression probe |
| `native-fg-probe.exe` | Native FG capability diagnostic with watchdog and JSONL journal |
| `native-fg-probe-checks.exe` | Deterministic probe configuration/scenario checks |
| `presentation-workload.exe` | Controlled animated DXGI workload with QPC Present log and step markers |
| `presentation-workload-checks.exe` | Portable workload timeline checks |
| `step-marker-checks.exe` | Portable live-marker/shared-read regression checks (both telemetry consumers) |
| `telemetry-latency.exe` | Low-latency ETW diagnostic, delivery histograms, step-response analysis |
| `policy-simulation.exe` | Deterministic policy/collector timing simulation |
| `policy-observer.exe` | Runs the real policy library against real ETW, **no native actuation** |
| `telemetry-perf.exe` | Managed throughput/allocation benchmark |
| `telemetry-checks.exe`, `policy-checks.exe`, `integration-checks.exe` | Managed regression assertion runners |
| `python\analyze.py` | External per-present trace analysis for the native probe |
| `python\present_summary.py` | Per-segment workload submission-pacing summary |

All executables are self-contained Windows x64; no .NET runtime is required.
Python 3.9+ is optional and needed only for offline analysis.

## 4. Controlled workload

`presentation-workload.exe` creates a visible animated D3D11 flip-model window,
paces Present calls against QPC, and writes:

- `presents.csv` — `qpc,pid,swapchain` for every submitted Present start;
- `presents-detailed.csv` — frame/segment detail;
- `steps.csv` — `qpc,direction,threshold_fps` at deliberate rate transitions;
- `workload.jsonl` — session, segment transitions, pauses, markers;
- `workload-info.json` — PID, HWND, QPC frequency, paths.

Before any experiment, run the standalone graphics smoke test. It needs no ETW, no
`Lossless.dll` and no policy/controller:

```powershell
.\tools\presentation-workload.exe --graphics-smoke --seconds 3
```

Require `GRAPHICS_SMOKE=PASS`. The output records the selected adapter, feature
level, requested and actual swap-chain descriptor, frame count and average submitted
rate. A failure prints `GRAPHICS_SMOKE=FAIL` plus the failing operation and HRESULT.

Corrected rendering contract: `DXGI_SWAP_EFFECT_FLIP_DISCARD` with a two-buffer
chain, and render-target access **only to buffer 0**. DXGI documents buffer 0 as the
sole read/write buffer for the D3D11 flip models; the runtime rotates the presented
surface. Do not pre-create render-target views for buffers 1..N-1, and do not use
`GetBuffer(1)` as a rendering target. The context vtable slots are also verified in
`experiments/presentation-workload/D3DContract.cs` and covered by
`presentation-workload-checks.exe`.

Configurations in `configs\`:

| File | Purpose |
|---|---|
| `session-baseline.json` | 60 s stable 60 FPS |
| `drop-recovery.json` | 60 → 20 → 60 FPS, short dip, 1.5 s complete pause |
| `fps-ladder.json` | 30/60/120/240 FPS rate-accuracy ladder |
| `pressure-dips.json` | 100 ms / 500 ms / 1 s low-FPS dips |
| `long-run-60fps.json` | 600 s stable 60 FPS |
| `native-session.json` | One-hour stable 60 FPS for the native trial session |

A segment with `fps: 0` is a complete presentation pause: no Present is submitted,
so the collector must not report a zero-FPS measurement. A short low-FPS segment is
a performance dip, not a deliberate step marker.

Useful manual launch:

```powershell
.\tools\presentation-workload.exe --output .\results\manual-workload `
  --config .\configs\drop-recovery.json
```

## 5. First session

Follow [START-HERE.md](./START-HERE.md). The sequence is environment → engine →
telemetry baseline → native baseline. Do not skip the baseline gate.

## 6. Native capability validation

### 6.1 Baseline gate

```powershell
.\scripts\Test-NativeBaseline.ps1 -Capture wgc
.\scripts\Test-NativeBaseline.ps1 -Capture dxgi
```

The script launches the workload, focuses it, runs `--trial baseline`, checks the
probe watchdog and a stable workload submission rate, then writes
`results\last-baseline-<api>.json`. A settings-change trial is not valid without a
passing baseline for the same capture API and engine hash within 24 hours.

Keep the workload window foreground until the probe finishes. Do not click the
console. The probe validates target ownership and a structured foreground policy
before activation and before each live settings submission. The default
`-FocusPolicy strict` accepts only the exact target HWND.

A transient null Win32 foreground immediately after activation is not treated as
valid focus. The probe runs one bounded post-activation settlement: it samples
every 15 ms for at most 250 ms and continues only while the target is still owned
by the expected PID, the callback is active and error-free for it, the engine
resolves the exact target, and no foreground window exists. Any actual foreground
is evaluated by the normal policy; a null foreground at the deadline aborts with
`settlement-timeout`. Settlement never submits settings and is not repeated later
in the active phase. Each transition is in `focus_settlement` records next to the
`focus` records.

If the baseline aborts with an `engine-output-focused-strict-policy` or
`foreground-not-target` code,
inspect the `focus`/`focus_settlement` records in `probe.jsonl` (target, Win32
foreground and `GetForegroundWindowEx` HWND/PID/class/visibility, callback
status/error/HWND/age). Only after that review confirms the engine-host output
window may you repeat the same baseline with the opt-in, provisional policy. A
`settlement-timeout` or a null Win32 foreground is not an engine-output identity
and must not be retried with the opt-in policy:

```powershell
.\scripts\Test-NativeBaseline.ps1 -Capture wgc -FocusPolicy engine-output
```

### 6.2 Independent experiments

`Test-NativeCapabilities.ps1` runs these with fresh probe sessions:

| `--trial` | Change observed |
|---|---|
| `baseline` | None; observation markers only (no live ApplySettings) |
| `noop` | Identical settings submitted twice |
| `target` | Adaptive target A→B→A (default 144→120→144) |
| `multiplier` | Fixed multiplier A→B→A (default 2→3→2) |
| `mode` | Fixed→adaptive→fixed |
| `fg-disable` | Fixed LSFG3→type 0→fixed LSFG3 |
| `fg-enable` | Type 0→fixed LSFG3→type 0 |
| `multiplier-one` | Fixed×2→multiplier 1→fixed×2 |
| `restart` | Separate control: Activate off, wait 1 s, unchanged apply, Activate on |

`restart` is not seamless live update and must be reported separately. Accepted
evidence for a restart trial is exactly two accepted, ordered stop/start pairs in
the journal (`restart_stop`/`restart_start` with their focus and callback
records). A `returned=false` stop is not success by itself, and the journal reader
fails a restart trial on missing, duplicate, unordered or contradictory evidence
and on a paused `2 → 1` callback transition. A restart activation requires the
exact target foreground before the call and the ordinary active policy
immediately after; no settlement grace is used. Multiplier one is not assumed to
equal bypass. FG off/on is not the same experiment as multiplier one.

If a post-restart focus rejection is followed by `restart_stability_*`
diagnostic records, the trial remains failed even if three consecutive samples of
one engine-output identity are confirmed inside the fixed 250 ms deadline. That
bounded observation makes only read-only diagnostic queries; it cannot resume or
authorize the restart. The journal reader validates the complete sequence and
still rejects the trial, and normal cleanup still follows. It requires every
sample strictly between one begin/end, a distinct visible engine-output identity
owned by the session `outputPid` (never the target), the immutable deadline under
the probe's integer QPC math, accepted-only spacing, a non-empty non-shrinking
callback tail with a matching non-regressing watermark, a consistent
consecutive/verdict state machine, strict field presence, the retained rejection
and failure record, and the actual error-free `UnInit` call. Do not treat it as
settings adoption, output, capture continuity or latency evidence. Legacy
`restart_focus_*` records remain rejected.

```powershell
.\scripts\Test-NativeCapabilities.ps1 -Capture both -Repeat 1 -FocusPolicy strict
# Only after a passing baseline with the reviewed opt-in policy:
.\scripts\Test-NativeCapabilities.ps1 -Capture both -Repeat 1 -FocusPolicy engine-output
```

Run WGC and DXGI as separate conditions; also test with the real frontend if the
operator wants application-level context. `Test-NativeCapabilities.ps1` enforces the
baseline gate for the same focus policy unless `-SkipBaseline` is explicitly
supplied.

### 6.3 What the evidence can and cannot say

Each trial result records four separate columns:

- **settings submission** — calls returned; schedule completed;
- **observable adoption** — unclassified until visible content and (ideally) an
  external per-present trace are reviewed;
- **presentation continuity** — unclassified; continuous presents alone is not proof;
- **capture lifecycle** — unclassified; no capture-session identifier is declared.

Classify each operation as observed update, no observable change, interruption,
error/rejection, crash/hang, or inconclusive. Keep the restart control separate.
A returned call, active callback, or continuous presents does not prove adoption or
internal capture-resource preservation.

### 6.4 Optional external Present trace

For transition evidence independent of the workload's own log, capture all-process
raw-QPC present events with a pinned PresentMon (or equivalent) before starting the
probe. Export `qpc,pid,swapchain` columns, then:

```powershell
python .\python\analyze.py <probe.jsonl> <presents.csv> `
  --source-chain 0xworkload --output-chain <engine-chain> `
  --trace-health clean --output <summary.json>
```

Set `--trace-health clean` only after reviewing observer loss/coverage. QPC must be
raw same-boot ticks, not seconds or time since trace start. The workload cannot
identify the engine's output chain; that must come from the observer.

## 7. Telemetry validation

### 7.1 Contracts and modes

- Explicit flushing (10–1000 ms) is the primary diagnostic path.
- Automatic-only (`--flush-ms 0`) is a supported **confirmed-only** condition. The
  provisional view must report `AutomaticOnly` and must not be treated as fast
  telemetry. Verify that availability is not silently widened.
- The 100 ms provisional delivery tolerance and the 1.25 s confirmed holdback are
  independent. Do not widen one to satisfy the other.
- Percentiles are reported only with sufficient samples (20 median, 100 p95,
  1000 p99); null means insufficient evidence.

### 7.2 Baseline and flush matrix

```powershell
.\scripts\Test-TelemetryBaseline.ps1 -Repeat 2
.\scripts\Test-TelemetryLatency.ps1 -Repetitions 5
```

The latency matrix runs automatic-only and 10/20/50/100 ms explicit flushing on the
`drop-recovery` scenario, with markers at the actual 60→20 and 20→60 transitions.
Add the buffer comparison at 20 ms:

```powershell
.\scripts\Test-TelemetryLatency.ps1 -Repetitions 5 -IncludeBufferMatrix
```

Continue to hold `--confirmed-delay-ms 1250`; smaller values are research trials, not
an automatic watermark. Compare buffers 4/16/32/64 KB. Keep the default short/medium/
long windows and the 2 s freshness bound unless a documented experiment changes them.

### 7.3 Drops, recovery, dips, pauses

```powershell
.\scripts\Test-FpsDropRecovery.ps1 -Repetitions 3
```

The generated scenario contains a sustained drop/recovery, a 250 ms dip, a 1 s
complete pause, and a post-pause recovery. Drop and recovery response distributions
are separate. A complete pause produces no presents and must not be interpreted as
zero game FPS or a trace failure.

### 7.4 CPU and GPU pressure

```powershell
.\scripts\Test-FpsDropRecovery.ps1 -Repetitions 3 -CpuLoad 8 -GpuLoad 8
```

`--cpu-load` starts busy worker threads; `--gpu-load` issues extra 4K render-target
clears per frame. Both are approximate pressure generators; record the values and do
not treat them as standardized stress levels. Repeat idle and loaded conditions
separately and compare the same flush/buffer configuration.

### 7.5 Long run, event loss, target replacement

- Long run: `.\scripts\Test-TelemetryLatency.ps1 -Scenario long-run-60fps.json -FlushValues 20 -Repetitions 1 -Seconds 590`
- Event loss / overload: add competing ETW activity or close/relaunch the workload
  during collection. Retain the run; `EventLoss` is not zero FPS.
- Target replacement: close the workload window while the collector is running,
  then launch a new workload. The old HWND must not be reused, and old buffered
  events must not seed the new target. Start a fresh collector for the new target.
- Permission failure: run once without elevation and confirm the diagnostic reports
  permission failure rather than a fabricated rate.

### 7.6 Stage separation

The `.summary.json` diagnostic histograms separately report event→callback,
callback→queue, consumption→publication, publication→read, endpoint age, flush
cadence and loss. Marker→threshold response includes delivery, averaging window
coverage, publication and evaluation cadence. Native actuation delay is not measured
or performed. Record all losses, unavailable reads, unmatched markers and ambiguity.

### 7.7 Observational policy decisions

```powershell
.\scripts\Test-PolicyObservation.ps1 -Repetitions 3
```

This runs the reconciled policy library against real ETW with no engine loaded and
no settings submitted. It records **desired** decisions, distinctly from **actual**
engine behavior:

- provisional decisions can only protect, never generate/recover/raise a target;
- confirmed recovery must be new evidence after a protective event and includes the
  1.25 s holdback;
- automatic-only produces confirmed-only protection.

Compare desired decisions with separately observed output rate/content. Do not label
a desired decision as engine behavior, and do not infer adoption.

### 7.8 PHASE4-S2 shadow-only physical harness

This is a separate harness for the self-contained `4a920f7` application package.
It always runs the app with an explicit engine path, `--capture wgc`,
`--no-auto-fg`, `--fg-shadow`, `--fg-target 60`, `--fg-threshold 25`,
`--fg-band 5` and `--fps-line 1000`. The packet's 480 Hz virtual display is
intentional (VibeShine transfer); never change display mode, resolution, refresh
or the virtual display configuration for this harness.

```powershell
# Deterministic parser/fixture/package checks; no Windows or native execution.
.\scripts\Test-ShadowHarness.ps1

# Physical Windows run. Point -AppDirectory at package\app.
.\scripts\Test-ShadowPolicy.ps1 `
  -AppDirectory 'D:\OpenLS\phase4-s2-selfcontained\package\app' `
  -EnginePath 'D:\SteamLibrary\steamapps\common\Lossless Scaling\Lossless.dll' `
  -Capture wgc -Scenario all
```

The deterministic checks must report `Passed: 36; failed: 0`. The harness runs
stable 45 FPS, stable 60 FPS and 60 -> 20 -> 60 FPS drop/recovery scenarios. Every
config ends in a marked hold segment; the harness never waits for workload exit
before the manual stop. For each run it verifies the workload foreground HWND and
owner PID, the policy-only/submission-disabled/legacy-disabled startup markers,
the activation callback HWND/PID, ordered post-activation Running decisions that
target the workload with no workload-targeted Paused/Stopped interruption
before the stop request, the scenario terminal evidence, and a new manual-stop
`status=0` callback followed by a changed-epoch `Stopped/UserStopped` decision
with no later Running decision.

Terminal evidence uses the app's default 20s dwell (the harness does not pass
`--fg-dwell`). Stable45 must reach `Generating/Generating` with
`requestedOutputFps=60.0` after at least 20s; stable60 must reach
`Bypassed/NativeSufficient` with `none`; drop/recovery must show baseline
`NativeSufficient`, a `BelowNativeFloor` or `ProvisionalProtection` drop, then
recovered `NativeSufficient`. Intermediate averaging, throttle-coalesced reasons
and protective precedence are allowed; do not require one exact intermediate
sequence. The 60.0 request is hypothetical: it is not a 1.33x multiplier,
adoption, output-FPS or latency result.

A result is shadow evidence only. It records `adoption=Unknown`,
`nativeSubmission=NotAttempted` and `outputFpsInference=NotAttempted`; output FPS,
engine adoption, capture continuity and input latency are not inferred. The
result keeps `schedule` separate from `policyAcceptance` and records `--fps-line`
present-rate context without treating it as output-FPS acceptance. The package
manifest must cover the expected self-contained source; when a ZIP is available,
pass `-PackageArchive` to verify the published SHA-256. Keep every run directory,
including failures. Graceful shutdown is attempted only for a distinct owned main
window; otherwise forced termination after manual stop is recorded, not called
clean.

## 8. Diagnostic overhead

```powershell
.\scripts\Test-Overhead.ps1 -IncludeObserver
```

Reports CPU core-percent (100% = one busy core), sampled working set and managed
allocation for the workload-only control, the low-latency collector and the policy
observer. Diagnostic CSV/histogram/process-sampling overhead is included. This is
not GPU cost, engine overhead, or input latency. Establish a budget from measured
baselines before adopting any default.

## 9. Managed checks on Windows

```powershell
.\scripts\Invoke-ManagedChecks.ps1 -IncludeInformational
```

Runs the deterministic assertion runners, workload timeline checks, and Python
analysis tests on the Windows host. These are managed simulations; they do not
verify ETW delivery, GPU behavior or the native ABI.

## 10. Results and transfer

Each run is a uniquely named directory under `results\` containing:

- `run.json` — experiment, host, package source commit;
- `workload\` — workload info, presents, steps, journal;
- `probe*.jsonl` and `.watchdog.jsonl` for native trials;
- `telemetry*.csv`, `.summary.json`, `.responses.json`;
- `*.stdout.txt` / `*.stderr.txt`;
- a per-run `result.json`/`baseline-result.json`.

Sanitize and package:

```powershell
.\scripts\Collect-Results.ps1
```

The archive replaces the engine path, user profile path and computer name with
placeholders, excludes binaries/engine DLLs, and adds `SANITIZED-MANIFEST.json`.
Review before transfer. Keep raw results local.

## 11. Acceptance gates and non-claims

This toolkit can support, but not by itself complete, these gates:

1. **Native capability matrix** — exports/ABI verified; target, multiplier, mode,
   FG type, FG off/on and multiplier one tested independently; WGC and DXGI separately;
   resource recreation and asynchronous behavior recorded.
2. **Telemetry attribution/clock** — provider GUID, event ID/version, raw QPC units/
   frequency/epoch, one count per present start, observer agreement.
3. **Telemetry health/lifecycle** — warmup, valid zero, stale, trace/permission
   failure, event loss, clock faults, target exit/PID reuse, rapid replacement,
   session ownership, teardown.
4. **Delivery/drop response (Q-024)** — event→callback, provisional allowance,
   publication→read, endpoint age, replacement, decision delay under idle/CPU/GPU/
   competing-ETW load, with p50/p95/p99/max where evidence permits.
5. **Continuity and cost** — transitions, focus, closure, permissions, shutdown,
   memory/CPU/GPU cost, long runs; failed trials preserved.
6. **Input latency** — requires a dedicated measurement. Not provided here.

Explicit non-claims:

- No seamless bypass, capture preservation, or instantaneous multiplier cap.
- No proven `<100 ms` delivery, 1.25 s holdback, or 2 s freshness; these are
  investigation targets until measured.
- No production controller wiring or Phase 4 actuation.
- No native settings adoption from a status callback or continuous presents.

## 12. Package replacement and launcher regression

The launcher uses a directly owned `System.Diagnostics.Process` for captured tools,
not `Start-Process` alone. This avoids two Windows PowerShell 5.1 defects recorded in
the initial WIN-001 session: an empty `-ArgumentList` was rejected, and
`Start-Process -PassThru` with `-NoNewWindow`/redirection left `ExitCode` null after
`WaitForExit()`. The workload launcher still uses `Start-Process` because it must
outlive the script; it caches the native handle so its exit code is readable.

Run the focused regression on the Windows host:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-Launcher.ps1
```

It covers no arguments, explicit empty and null arrays, multiple arguments, spaces,
quotes, trailing backslashes, an executable path with spaces, stdout/stderr capture,
zero/nonzero exit, owned-process exit code, timeout and process cleanup, the
Microsoft Store Python-alias filter, Steam path composition, and Python unittest
progress on stderr. A failure here blocks every experiment.
`Test-Environment.ps1` runs the same checks.

### Journal-reader regression

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-JournalReader.ps1
```

`93` checks over `fixtures\journal\`. They cover the real probe JSONL schema
(`kind`/`qpc`/`utc`/`managedThread`/`nativeThread`/`data`, `session_end` with
`data.FileVersion`, flat `journal_end` with `droppedRecords`), a healthy
`session -> session_end -> journal_end` sequence, a failure record with a non-zero
exit, truncation with and without a partially written trailing record, dropped and
duplicated terminal records, an unterminated call, malformed/empty journals, empty
callback/call/phase collections, and engine/trial/policy/HWND/PID mismatches. The
watchdog sidecar checks require one `watchdog_start`, one final `watchdog_exit` and
an exit code that matches the probe.

The capability and baseline launchers fail a trial unless the journal is complete,
has no dropped/failure records and its session identity matches the run. A completed
observation schedule is not adoption evidence.

### Telemetry matrix reporting regression

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-TelemetryMatrixReporting.ps1
```

`126` checks over `fixtures\telemetry-matrix\`. They cover independent flush and
buffer grouping, buffer-key presence, collection-exception and missing/unparsable
response retention in every denominator, eligibility/measurement/unobserved
counts, the 20/100/1000 sample rule for medians and percentiles, the
automatic-only provisional expectation, and a child-process check that a rejected
record set exits nonzero. `Test-Environment.ps1` runs the same checks.

### Overhead launcher regression

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-OverheadChecks.ps1
```

`17` checks over `OverheadSupport.ps1`. They cover the workload-duration
calculation and its bounds, the startup/settling/collection liveness guard,
missing/malformed/partial/non-finite/negative/fractional collector summaries,
short collection windows, collector exit codes and the missing-summary path. A
failed check means the diagnostic overhead numbers must not be used.
`Test-Environment.ps1` runs the same checks in a child process.

### Graphics smoke gate

```powershell
.\tools\presentation-workload.exe --graphics-smoke --seconds 3
```

Require `GRAPHICS_SMOKE=PASS` before telemetry or native work. Add
`-RunGraphicsSmoke` to `Test-Environment.ps1` to run it as part of environment
verification. A `GetBuffer(1)`/`DXGI_ERROR_INVALID_CALL` failure means an old
workload build that pre-created views for every flip-chain buffer; use this package.

To replace an earlier toolkit without losing evidence:

- **Incremental update (preferred):** extract the update ZIP over the package root.
  It contains only changed files and metadata, and never includes `results\`.
- **Clean installation:** extract the complete ZIP into a new folder and copy the
  old `results\` folder into it.
- Run the launcher regression, `Test-Environment.ps1 -RunGraphicsSmoke`, and the
  graphics smoke command above; require all three before experiments.
- Keep the old folder until the new environment check passes.

## 13. Troubleshooting

| Symptom | Check |
|---|---|
| `Cannot validate argument on parameter 'ArgumentList'` | Old launcher; use the WIN-001-C1+ scripts or updated package |
| Tool reported failed with a blank exit code | Old launcher; run `Test-Launcher.ps1` and use the corrected scripts |
| `IDXGISwapChain.GetBuffer(1)` / `DXGI_ERROR_INVALID_CALL` | Old workload; FLIP_DISCARD only exposes buffer 0 for writes. Use this build and run `--graphics-smoke` |
| Graphics smoke fails before rendering | Read `GRAPHICS_SMOKE=FAIL` diagnostics: adapter, feature level, requested/actual swap chain and HRESULT |
| Python tests skipped | Microsoft Store `WindowsApps` alias only; install Python or use `py.exe -3` |
| Workload fails to start | D3D11/DXGI/d3dcompiler_47 present; visible desktop; GPU driver |
| Probe aborts "foreground-not-target" | Read the `focus` record: compare target, Win32 foreground and engine `GetForegroundWindowEx` HWND/PID/class. Do not click the console. |
| Probe aborts "settlement-timeout" | The Win32 foreground stayed null past the bounded 250 ms post-activation window even though the engine resolved the target and the callback was active. This is a diagnostic failure, not an engine-output identity; do not retry with `-FocusPolicy engine-output` without new evidence. |
| `focus_settlement` shows `engine-mismatch` | Null foreground but the engine did not resolve the exact target; fail-closed. Inspect the record and keep the run as negative evidence. |
| `focus_settlement` shows `callback-not-active` or an ownership code | Target/callback validity failed during settlement; do not retry blindly. |
| Probe aborts "engine-output-focused-strict-policy" | Strict policy rejected a verified engine-host output window. Review the record, then rerun the baseline with `-FocusPolicy engine-output`. |
| Probe aborts "callback-not-active" | Callback was missing, paused, errored, or named another HWND; do not retry blindly |
| Probe aborts "target-not-window" or "target-owner-changed" | Window closed or PID reused; start a fresh workload |
| Watchdog forced termination | Engine hang or deadline; retain sidecar and logs |
| ETW access denied | Elevated shell or *Performance Log Users* |
| `AutomaticOnly` on explicit flush | Provisional delivery unavailable; inspect loss/queue/diagnostics |
| Present summary missing | Python absent or analysis failed; see `present-summary.stderr.txt` |
| Workload rate far from plan | Display/VRR limit, GPU saturation, focus/occlusion, frame pacing |

Do not delete failed runs. Do not lower a documented tolerance to make a run pass.
