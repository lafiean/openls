# Native FG capability probe

Experimental Windows x64 executable. No production automation is linked or
changed. Native capabilities remain **undetermined until Windows evidence is
reviewed**. A completed run means calls and observation finished, not that the
engine adopted settings. See [Phase 1](../../docs/reference/PHASE1.md) for the historical
build baseline and experiment protocol.

The project links the existing [ABI](../../openls/Native.cs),
[profile mapping](../../openls/Profile.cs), [STA/OLE owner](../../openls/CoreThread.cs),
and its [hotkey compile dependency](../../openls/Hotkey.cs) unchanged. It reuses
the existing [manifest](../../openls/app.manifest); no hotkey, controller, timer,
or production FPS reader is started. All Init/ApplySettings/Activate/UnInit calls
run on that STA. Delays and observation run on the main thread with the message
pump free. A parent process bounds hangs, including Init and cleanup, and kills
only its own child tree if necessary. The hashed, explicitly selected engine
module is used for all engine imports; no DLL is copied into the repository.

## C11 restart focus stability observation (diagnostic only)

After an engagement has been classified, the ordinary post-restart `ActiveTarget`
guard still runs immediately. Only a foreground denial starts C11; target or
callback guard failures do not. `restart_engagement` records engagement separately
from accepted `restart_start`. The original focus denial and
`restart_start_rejected` precede diagnostic sampling. A confirmed stability
observation never accepts the restart: the original exception is rethrown and
normal `UnInit` cleanup follows. Cancellation retains its existing failed/cancelled
exit semantics. No status may be read as output, settings adoption, capture
continuity or input-latency success.

The fixed deadline is **250 ms from the native restart return**, computed once as
`restartReturnedQpc + frequency * 250 / 1000` and never extended or reset. Waits
are at most 15 ms clipped to remaining time, and no observation starts at or after
the deadline. Native calls cannot be preempted: an overlong query/STA dispatch is
still bounded by the unchanged process watchdog, not a guaranteed 250 ms cleanup
duration. The observation performs only read-only foreground/window/engine
queries; there are no settings, activation or cleanup calls inside it.

C11 requires **three consecutive observations of the same verified engine-output
identity** (HWND, PID, visibility, root HWND, root-owner HWND and class), at least
10 ms apart; the 15 ms sampling wait normally keeps them closer to 15 ms. Every
sample must still see the exact original target identity, engine resolution of
that target or the observed output, and a fresh ordered active callback for the
target as the latest callback. A new callback is not required on every sample.

`restart_stability_begin`, every `restart_stability_sample`, an optional
`restart_stability_error`, and `restart_stability_end` log return/deadline QPCs,
the required sample count and minimum separation, the observation interval,
consecutive/candidate state, raw foreground HWND/validity, target/class/root
identity and engine resolution, callback watermark, full ordered tail/count,
drops/publication state, contradictions and terminal reason. Raw `null` and
`invalid-nonzero` remain distinct. An invalid handle has **no verified owner or
output identity**, even if its value matches a prior output HWND. Both are
unresolved, never recovered: they break the consecutive run while retaining the
pinned candidate so a later different output identity still fails closed.

A valid unrelated, console, hidden/child, target-process-other or strict-policy
foreground, a changed output identity, target identity changes, engine
errors/mismatch, missing/reversed/gapped/contradictory callbacks,
callback-history/journal loss, overlapping/incomplete callback publication,
cancellation and the deadline all terminate the diagnostic. A confirmed stability
sequence is evidence about foreground identity only; it is never restart
acceptance or a resumed output.

Callback entry is timestamped before serialized publication of sequence, status,
history and journal enqueue. Overlap or publication failure poisons restart
evidence; no lock is held across native calls. The restart-start watermark does
not depend on nullable status and callbacks cannot be silently discarded across
the stop/apply/start boundary. Initial activation settlement and focus decisions
are unchanged; `rawKind` is an additive diagnostic field. HWND/PID/class/root
observations cannot prove lifetime continuity or exclude indistinguishable handle
reuse, and this observation does not measure generated frames, display pacing or
latency.

The journal reader validates a C11 sequence in full: exactly one begin/end with
every sample strictly between them, at least three accepted samples of one
distinct visible top-level engine-output identity (never the target itself, and
owned by the session `outputPid`), an immutable 250 ms deadline computed with the
probe's integer QPC arithmetic, the minimum separation applied only to accepted
samples, a non-empty non-shrinking cumulative callback tail whose watermark
matches the latest callback and never regresses, and a consistent
consecutive/verdict state machine. Every security-relevant field must be present
with a usable type; a missing counter or timestamp is a problem, never a passing
zero. It also requires the rejecting `restart_start_rejected` before the
observation, no `call_*`/`restart_*`/`focus`/`session`/`phase`/`cleanup_failure`
record inside it, the retained failure record after it, exit code 3, the actual
`UnInit` call sequence with an error-free `call_end`, and `journal_end` with zero
dropped records. A forged confirmation, incomplete or out-of-order sequence, or
lost failed-trial/cleanup evidence is reported as a stability problem. Legacy C10
`restart_focus_*` records still fail closed. No production, DXGI, ABI or watchdog
change is included.


## Prepare the Windows gaming PC

Use native Windows x64 with a working graphics desktop, .NET 10 x64 runtime/SDK,
a legitimately installed engine, and a known working windowed/borderless DXGI
workload. Close the original Lossless Scaling app and all openls instances.
Keep the engine externally installed. Do not run overlapping probes.

Record engine file/product versions and SHA-256, Windows build, GPU/driver,
display refresh/resolution, VRR, HDR, scaling, sync, queue settings, workload and
source frame cap, source window/render PID, observer version/configuration/event
loss, and commit/SDK/runtime versions. Do WGC and DXGI in separate sessions.
GDI, renderer subprocess attribution, other engines/APIs, arbitrary target or
fractional multiplier support, and latency are outside this utility's evidence.

Use a stable moving pattern/game with visible frame IDs and spare GPU capacity.
Verify source attribution and a distinct output swap chain first. Choose target
A/B and multipliers from values verified in the installed vendor UI. Diagnostic
numeric guardrails are deliberately bounded; they do not establish native ranges.
Source FPS, display limits, VSync/VRR and GPU saturation must allow different
expected outputs. Otherwise a target/multiplier test may be inconclusive.

## Establish a reproducible build before capture

From a clean checkout of this feature branch, record `git rev-parse HEAD`,
`git status --porcelain`, `dotnet --info`, and `dotnet --version` privately.
Select SDK **10.0.404** to reproduce the recorded baseline; a different SDK is a
separate build condition. Do not test an unrecorded or dirty source version.
Run these PowerShell commands from the repository root:

```powershell
dotnet build openls -c Release
dotnet build probe -c Release
dotnet build experiments/native-fg-probe -c Release
dotnet build experiments/native-fg-probe-checks -c Release
dotnet run --project experiments/native-fg-probe-checks -c Release --no-build
if ($LASTEXITCODE -ne 0) { throw 'Configuration/scenario checks failed' }

$assemblies = @(
  'openls/bin/Release/net10.0-windows/openls.dll',
  'probe/bin/Release/net10.0/probe.dll',
  'experiments/native-fg-probe/bin/Release/net10.0-windows/native-fg-probe.dll'
)
$before = @($assemblies | ForEach-Object { (Get-FileHash $_ -Algorithm SHA256).Hash })
dotnet build openls -c Release --no-restore -t:Rebuild
dotnet build probe -c Release --no-restore -t:Rebuild
dotnet build experiments/native-fg-probe -c Release --no-restore -t:Rebuild
$after = @($assemblies | ForEach-Object { (Get-FileHash $_ -Algorithm SHA256).Hash })
if (Compare-Object $before $after) { throw 'Repeat build hashes differ' }
$after

dotnet publish experiments/native-fg-probe -c Release -r win-x64 --self-contained false -o experiments/native-fg-probe/results/publish
```

Check **every command's exit code**, and save logs and hashes outside tracked
files. A Windows host pack may need restore; there are no application package
references. Same-location repeat hashes do not imply cross-path/cross-host
identity. Record the published probe hash as well. Python 3.9+ is needed only for
offline trace analysis/tests: `python -m unittest discover -s experiments/native-fg-probe -p test_analyze.py`.

Run the unchanged frontend's existing `--probe`/`--diagnose` first to establish
engine loading/init on this PC; exit it before the isolated probe. Ordinary
frontend capture tests must use `--no-auto-fg`. The Win32 probe and hotkey smoke
test do not establish FG capabilities. Export presence is checked by this probe;
ABI compatibility and transitive native dependencies still require engine-scoped
inspection/runtime evidence.

## Trials and scheduling

Every invocation is a fresh session: apply initial settings while inactive,
activate the exact HWND once, require a matching active callback within 15s, run
the bounded post-activation focus settlement described below, observe baseline for
10s, submit B, observe for 10s, submit A, observe for 10s, then UnInit. The return
to A is a second experiment, not confirmed rollback. Values other than the named
argument stay identical. `setupPhase` remains zero.

| `--trial` | Initial A -> first change B -> second change A |
|---|---|
| `baseline` | Fixed x2; observation markers only, no live ApplySettings |
| `noop` | Fixed x2; identical settings submitted twice |
| `target` | Adaptive target A -> B -> A (default 144 -> 120 -> 144) |
| `multiplier` | Fixed multiplier A -> B -> A (default 2 -> 3 -> 2) |
| `mode` | Fixed -> adaptive -> fixed; multiplier and target unchanged |
| `fg-disable` | Fixed LSFG3 -> FG type 0 -> fixed LSFG3 |
| `fg-enable` | FG type 0 -> fixed LSFG3 -> FG type 0 |
| `multiplier-one` | Fixed x2 -> fixed multiplier 1 -> fixed x2; FG type stays LSFG3 |
| `restart` | Separate control: Activate off, wait 1s, unchanged apply, Activate on, twice |

The restart control deliberately interrupts capture and cannot prove live-update
support. Its one-second interval is an exploratory reference, not a verified
teardown completion wait. Both FG-off/on trials keep LSFG2/3 mode arguments zero
to avoid a second change through the existing profile mapping. Off/on is tested
separately from multiplier one. The multiplier-one experiment does not assume
that one is accepted or provides bypass. Only fixed-mode multiplier one is tested.

### Restart stop classification (WIN-001-C9)

The engine's `Activate` returns `false` for the intentional toggle-off in the one
observed Windows sample, while emitting `status=0 error=0 hwnd=0` inside the call.
The restart control therefore classifies the stop instead of rejecting `false`
generically, and it does **not** accept `false` on its own:

- A dedicated `restart-stop-N` path keeps the native call window and lets the
  pure `ActivateOutcome` classifier decide. Every other call (`Init`, initial
  `Activate`, `ApplySettings`, `restart-start-N`, `UnInit`) still rejects `false`.
- The pre-stop focus guard, the observed-status sequence check and the native
  call run on the native STA with no dispatch between them. A sequence change
  between the guard and the call aborts instead of bypassing the guard.
- Status callbacks are recorded with a monotonic sequence and QPC and kept in a
  bounded history. A history overflow is a hard failure before any callback is
  accepted for the transition.
- The stop is accepted only when all of these hold: `false` return, no
  thread-local native error, target still a window owned by the expected PID, an
  allowed `ActiveTarget` pre-stop decision, an active pre-stop callback with
  QPC/sequence evidence, a **first fresh** callback that is `status=0 error=0
  hwnd=0`, no contradictory or unordered late callback during the interval, and
  the actual callback arrival (QPC delta from the native call start) inside the
  bounded five-second deadline. A `true` return, missing/stale callback,
  `status=1`/`2`, nonzero error, nonzero HWND, target loss, denied precheck,
  native error or timeout is rejected and logged as `restart_stop_rejected`
  before the failure is raised.
- `restart-apply-N` has an explicit ownership-only pre-call check. `restart-start-N`
  keeps the generic `false` rejection and requires a fresh `status=2 error=0
  hwnd=<target>` callback. The ordinary `ActiveTarget` policy must then allow the
  state immediately: restart activation reuses **no** settlement grace and no
  relaxed foreground kind. A transient null or external foreground fails closed.
- A false `restart-start` return fails in the generic call path (recorded in
  `call_end`), before classification.
- Both waits are bounded at five seconds per transition, inside the existing
  watchdog slack; the watchdog timeout and Ctrl+C behavior are unchanged.

Accepted transitions write `restart_stop`/`restart_start` records with the
`returned` value, decision code, call-start QPC, actual elapsed and deadline,
before/after/late callbacks and the target snapshot; `restart_stop_precheck`
records the on-thread guard sequence check. A passing classification is still
only diagnostic: it does not prove teardown completion, settings adoption,
capture continuity, seamless update, output FPS or input latency.

The journal reader requires a restart trial to contain exactly two accepted,
ordered stop/start pairs with their focus/callback evidence, and rejects missing,
duplicate, unordered or contradictory records, a paused `2 -> 1` callback
transition (the DXGI strict failure shape), and any `false` `Activate` return
outside an accepted `restart-stop-N`. Failed trials remain in the denominator.

At every live submission the target HWND/PID must still match, the last callback
must be active/error-free for that target, and the foreground requirement is
evaluated by the focus guard described below. Baseline aborts if these conditions
fail. Observation after a change continues through off/paused/error statuses to
retain evidence; a later submission requires active status again. No automatic
restart/recovery occurs. A target closure or Ctrl+C prevents subsequent changes;
teardown uses UnInit on the owner. If the engine hangs, the parent records a forced
termination after its deadline (180s default); Ctrl+C allows eight seconds before
forced termination. Callback rooting lasts until process exit; callback data
arriving during teardown is still logged. Callback age is observable but not a
native heartbeat or completion signal.

## Foreground diagnostics and focus policy

The C2 Windows baseline (engine 3.2.2.0, WGC) completed Init, the initial profile,
and Activate, then aborted immediately in the active guard: the callback was
`status=2 error=0` for the correct target HWND/PID, but Win32
`GetForegroundWindow()` was no longer that HWND. The suspected cause is that the
engine creates and focuses its own output window; that was **not** confirmed and
must not be assumed. The probe therefore keeps a fail-closed guard and records the
evidence needed to classify the transition.

Every guard evaluation has two independent inputs:

1. **Ownership and callback:** the target is still a window owned by the expected
   PID, and the latest callback is `status=2`, `error=0`, and names that target.
   A target closure/ownership change, callback error, non-active or wrong-target
   callback, cancellation, or watchdog termination is never accepted.
2. **Foreground identity:** the requirement is `ownership-only` (inactive waits),
   `target-foreground` (before activation), or `active-target` (live submissions).

`--focus-policy strict` is the default and accepts only the exact target HWND. On
failure the journal contains a structured `focus` record with the requirement,
policy, verdict, machine-readable code, and these facts: target/foreground/
engine foreground HWND, PID, class, visibility, root/root-owner, callback
status/error/HWND/age, probe PID, and console HWND. Window titles are deliberately
not collected.

`--focus-policy engine-output` is an **opt-in, provisional** policy for the
suspected engine-output transition. It accepts a non-target foreground window only
when all of these hold:

- the window belongs to the probe process that loaded `Lossless.dll` (the engine
  host), is visible, is top-level, and is not the probe console;
- the engine's `GetForegroundWindowEx` (queried on the native STA with re-entrant
  dispatch, and with its thread-local error information drained) returns either
  that foreground HWND or the source target HWND;
- the target and callback requirements above still pass.

An unrelated foreground application, a target-PID sibling window, the console, an
invisible or child window, an engine query failure, or an engine answer that
matches neither window is rejected even under the opt-in policy. The opt-in policy
does not prove settings adoption or capture continuity; it only permits the
observation schedule to continue after reviewing the identity evidence. The
default remains strict until Windows evidence supports a corrected default.

### Bounded post-activation focus settlement

Win-001-C3's strict WGC baseline (`20261204-010200-native-baseline-wgc-r1`)
recorded a precise transition: 4 ms after `Activate` returned true, Win32
`GetForegroundWindow()` was `0` with no window, while `GetForegroundWindowEx` on
the native STA still resolved the exact target and the callback was
`status=2 error=0` for that target. The fail-closed guard denied, correctly, but
the evidence could not distinguish a transient activation transition from a lost
foreground. The probe therefore adds one bounded settlement decision after a real
activation.

- The window starts when the matching active callback is observed after `Activate`
  returns true and lasts at most `250` ms, sampled every `15` ms.
- Settlement continues only while **all** of these hold: Win32 foreground is null,
  the target is still a window owned by the expected PID, the callback is
  `status=2`, `error=0` for that target, and the engine's
  `GetForegroundWindowEx` resolves the exact target HWND.
- Any actual foreground ends settlement immediately and is evaluated by the
  ordinary `FocusGuard` with the configured policy, so strict and opt-in
  engine-output semantics are unchanged. An unrelated app, target-PID sibling,
  console, engine-output window under strict, engine disagreement, target
  closure/ownership change, callback error/non-active state, cancellation or
  watchdog termination aborts immediately.
- A null foreground that persists to the deadline aborts with
  `settlement-timeout`; sustained null is never accepted as valid focus.
- Settlement never submits settings. It runs once per initial activation, never
  during an ordinary active phase, so a later transient null still fails normally;
  restart activation is a separate control and does not reuse this grace. A
  restart activation requires the exact target foreground immediately before the
  call and the ordinary `ActiveTarget` policy immediately after, with no relaxed
  foreground kind.

Each decision transition and terminal outcome writes a `focus_settlement` journal
record with the phase, window/sample, elapsed and activation-age milliseconds,
verdict, code, detail, and the same target/foreground/engine/callback facts as the
`focus` record. `focus_settlement_begin` records the bounded parameters. The
settlement is diagnostic: it does not prove that Windows ever restores the target
foreground, and a passing baseline still requires the ordinary active guard to
hold for the rest of the schedule.

Recommended Windows sequence:

```powershell
# 1. Diagnostic-first: keep the fail-closed default, collect the focus snapshot.
.\scripts\Test-NativeBaseline.ps1 -Capture wgc

# 2. Only after reviewing focus records, repeat the baseline with the opt-in policy.
.\scripts\Test-NativeBaseline.ps1 -Capture wgc -FocusPolicy engine-output

# 3. Settings-change trials remain gated on a passing baseline for the same policy.
.\scripts\Test-NativeCapabilities.ps1 -Capture wgc -FocusPolicy engine-output
```

Example (substitute the real external DLL path, HWND and window-owner PID):

```powershell
$probe = '.\experiments\native-fg-probe\results\publish\native-fg-probe.exe'
& $probe --dll 'D:\SteamLibrary\steamapps\common\Lossless Scaling\Lossless.dll' --hwnd 0x123456 --pid 1234 --capture wgc --trial target --target-a 144 --target-b 120 --output experiments/native-fg-probe/results/wgc-target-01.jsonl
```

The console shows the **worker/output PID**, distinct from the watchdog PID.
Focus the workload within the initial five-second delay; do not interact with
the console during capture. Use a known HWND from your window inspection tool;
the probe validates HWND ownership and never selects an arbitrary foreground
window. The default strict policy also rejects engine-created output unless the
explicit `--focus-policy engine-output` opt-in and its identity checks are used.
Use `--delay-seconds` to allow more time. `--help` lists all settings.
`--scaling-type ls1 --scale 1.5` can select a previously validated nonidentity
scaling profile; preserve the same geometry/settings across trials and record
visible scaling/content evidence. The default raw-scaling profile alone cannot
prove nonidentity scaling persists.

Run `baseline` first and externally verify stable output and moving content.
Then run `noop`, `target`, `multiplier`, `mode`, `fg-disable`, `fg-enable`, and
`multiplier-one` independently, with fresh output filenames. Run the separate
restart control last. Repeat on DXGI. Start with one paired trial per scenario;
if reliable, repeat 20 paired trials with matched source conditions. Record all
failures/timeouts; do not discard failed trials from the denominator. The C9
correction is diagnostic and was not executed on Windows; no bypass or DXGI
restart trial is part of that change, and a DXGI strict `2 -> 1` paused
transition fails the reader until separate evidence exists.

## Observe presentation gaps

There is no per-frame/settings-readback export in the declared ABI. Presentation
timing is supplied by an **external observer**, not by status callbacks. This
utility deliberately excludes the production rolling ETW reader, whose averages
cannot resolve short interruptions.

Use a pinned PresentMon or equivalent ETW observer; inspect that version's help
for an all-process capture and **absolute raw QPC ticks** for every present start.
Begin capture before starting the probe and stop after cleanup. All-process
capture avoids missing a short-lived worker; filter the source and output PIDs
afterwards. Save observer version, event-loss/health data, trace start/end, time
units, and event semantics. Elevation/Performance Log Users may be necessary.
Keep the observer settings constant across baseline and transition trials.

Export a CSV with this contract (or map equivalent columns using the analyzer
flags):

```csv
qpc,pid,swapchain
123456789000,1234,0xsource
123456789010,5678,0xoutput
```

These example values are placeholders. QPC must be the same machine/boot's raw
integer counter used by Stopwatch, **not seconds, milliseconds, UTC, or time since
trace start**. Verify the observer's timestamp contract and frequency. For a
PresentMon version exposing `CPUStartQPC`, confirm it is raw QPC ticks in that
version, then map it with `--qpc-column CPUStartQPC`; similarly map PID and
swap-chain headers. No observer CLI/version/schema is silently assumed. If only
relative timestamps are available, obtain a validated clock calibration before
converting. Never align traces by guessing offsets from first-present time.

```powershell
python experiments/native-fg-probe/analyze.py experiments/native-fg-probe/results/wgc-target-01.jsonl presents.csv --output-chain 0xoutput --source-chain 0xsource --trace-health clean --output experiments/native-fg-probe/results/wgc-target-01-summary.json
```

Set `--trace-health clean` only after reviewing observer event loss/coverage.
The default is `unknown`. Select one validated swap chain per PID; the analyzer
does not sum swap chains. If the output swap chain changes, analyze each chain
and inspect the union/lifecycle externally; otherwise a replacement chain looks
like missing output. Source rendering in a different PID requires independent
attribution; HWND ownership alone is insufficient and that trial is inconclusive.

The analyzer records per-phase present counts, rate estimates, median/p95/max
inter-present gaps, and output/source ratios. Complete gaps inside each phase
form its pacing distribution; a separate boundary-inclusive maximum captures
gaps crossing a transition. Window-gap lower bounds and censoring retain an
unfinished gap when there is no later present. Missing data yields an unknown
rate, never zero native FPS. QPC/PID overlap is checked, but observer coverage,
wrong time scales that happen to overlap, clock calibration, and swap-chain
identity still require operator verification.

The journal records request/start/end QPC, UTC anchors, dispatch delay,
synchronous operation duration, return kind/value, native error info, exception
HRESULT, thread IDs, callbacks/dimensions/status/errors, and the 33 arguments.
ApplySettings/UnInit have **void** returns. Synchronous timing includes managed
wrapper work and does not measure adoption/GPU completion. Pre-existing native
error info is drained separately; post-call errors are recovered immediately on
the calling STA. The journal writer runs outside callbacks; dropped records and
write failures invalidate evidence. A hung/crashed worker may leave a partial
JSONL; the watchdog sidecar remains the completion authority. Exit 0 means the
observation schedule completed, 2 startup/arguments, 3 experiment/cleanup failure,
4 cancellation, 124 deadline kill, and 125 cancellation kill.

## Classify and report evidence

For each direction report engine/conditions, exact arguments, baseline gap
distribution, largest transition gap, response/settling time from an explicitly
chosen request/start origin, callbacks, errors, trace health, sample counts,
and evidence links. Compare unchanged-profile and restart controls. For repeated
trials, report median/p95/max durations and error/timeout counts. The automated
summary deliberately leaves adoption and capture continuity unclassified.

Classify each operation as observed update, no observable change, interruption,
error/rejection, crash/hang, or inconclusive. Confirm content with visible source
frame IDs, recording or high-speed observation: output cadence alone cannot
distinguish interpolation from repeated frames or verify FG disable. Predetermine
a settling condition (initial proposal: within the workload's baseline variation
for two seconds, within a ten-second observation). A returned call, active
callback, or continuous presents does not prove settings adoption or internal
capture-resource preservation. No capture-session identifier/lifecycle readback
is declared, so internal continuity remains unknown without separate evidence.

Raw traces, logs and native error strings stay private in ignored `results/` or
outside the checkout. Review sanitized summaries before adding any to shared
docs; never commit the DLL, proprietary sources, raw private diagnostics,
machine-specific paths, credentials, or recordings of unrelated windows.
