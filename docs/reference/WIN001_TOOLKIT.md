# WIN-001 Windows testing toolkit

**Metadata** — Scope: transferable Windows test workload, launchers, native and
telemetry runbook packaging. Status: WIN-001-C1 launchers and WIN-001-C2 graphics
smoke ran on Windows; WIN-001-C3 corrected and instrumented the native probe
foreground guard; WIN-001-C4 adds a bounded post-activation focus settlement
diagnostic; WIN-001-C5 corrects the telemetry marker-file sharing failure observed
in the C3 matrix; WIN-001-C6 corrects the native capability launcher's journal
analysis after the C4 package aborted on a valid journal. Load: WIN-001 / Windows
acceptance / packaging tasks.
Verified: starting commit `d2fbf54` (WIN-001 toolkit head on the now-retired
`testing/win001-toolkit`), consolidated on `development` at `d61db95`; C2
implementation commit `907032a`; C3 implementation `6aeb690` and package source
`f27a717` and package source `0dac301`; C4 implementation on top of `1aa260e`;
C5 implementation/package source `c08e3cd`; C6 implementation/package source
`d914cca`.
Related:
[VALIDATION](../subsystems/VALIDATION.md), [PHASE1](./PHASE1.md),
[TELEMETRY_LATENCY](./TELEMETRY_LATENCY.md), [PHASE2_TESTING](./PHASE2_TESTING.md),
[ACTIVE_TASKS](../ACTIVE_TASKS.md), [PROJECT_STATE](../PROJECT_STATE.md).

## Purpose

WIN-001 needs a controlled Windows workload, repeatable native and telemetry
procedures, and a transferable package for the gaming PC. This toolkit supplies
them without wiring the policy into production, loading the engine in the observer,
or claiming that Windows validation has run.

It does **not** add native calls, production actuation, capture API changes, or a
main merge. It reuses the reviewed INT-002 branch unchanged plus new diagnostic
and launcher sources.

## Initial Windows evidence and WIN-001-C1 correction (2026-12-03)

This is actual operator execution on the physical Windows gaming PC, not a macOS
simulation. It covers environment verification and the later C1 launcher rerun.
*Dated correction (C2):* the C1 launchers did subsequently run on Windows with exit
code 0, 30/30 launcher checks and 15 Python tests; see the C2 section below. The
workload then failed at `GetBuffer(1)` before telemetry collection.

### Verified host

- Windows build 26300; AMD Radeon RX 6700 XT; AMD driver 32.0.21045.29003.
- ETW permissions verified.
- All 13 packaged executables verified x64; all 272 original package-manifest
  entries verified.
- Required D3D11 and DXGI dependencies present; no proprietary engine binary is
  packaged.

### Confirmed failure at toolkit commit `427f0ab`

`Test-Environment.ps1` failed in `scripts/Common.ps1`, `Invoke-ToolProcess`
(approximately lines 457–478), before the native probe assertion runner launched:

```
Cannot validate argument on parameter 'ArgumentList'.
The argument is null, empty, or an element of the argument collection contains a null value.
```

The same launcher reported `presentation-workload.exe --validate-config` and
`openls.exe --help` as failed with blank exit codes. Direct execution on that host,
bypassing the launcher, returned exit code 0 for all four smoke commands:

- `presentation-workload.exe --validate-config --config .\configs\session-baseline.json`
  → workload configuration valid.
- `openls.exe --help` → OpenLS startup successful.
- `native-fg-probe-checks.exe` → 54 checks passed.
- `presentation-workload-checks.exe` → 48 checks passed.

The compiled executables are not implicated. The failure is in the PowerShell
launcher contract.

### Root causes and correction

1. **Empty `-ArgumentList`.** `Invoke-ToolProcess` always passed
   `-ArgumentList $quoted`, even when the executable needed no arguments. Windows
   PowerShell 5.1 rejects an empty collection for that parameter. The launcher now
   sets `ProcessStartInfo.Arguments` only when at least one argument exists.
2. **Unusable exit code.** On Windows PowerShell 5.1, `Start-Process -PassThru`
   combined with `-NoNewWindow` and output redirection returns a `Process` object
   that .NET did not create; waiting for termination alone does not populate
   `ExitCode`, which remains null. `Invoke-ToolProcess` now creates and starts its
   own `System.Diagnostics.Process`, copies both redirected byte streams to the log
   files asynchronously, waits for exit, drains the streams and reads `ExitCode`
   from that owned object. The workload launcher must outlive the script, so it
   keeps `Start-Process` but reads `.Handle` immediately; callers use
   `Get-ProcessExitCode` instead of assuming `WaitForExit()` is sufficient.
3. **Argument quoting.** The old helper escaped embedded quotes as `\"` and did not
   double a trailing backslash. That is not Windows `CommandLineToArgvW` quoting.
   `Quote-Argument` now implements the Windows rules for empty arguments, spaces,
   embedded quotes and trailing backslashes.
4. **Cleanup and ownership.** A timeout now terminates only the owned process tree
   (`taskkill /T /F` on Windows, `Kill()` fallback), then drains and closes both
   log streams. The launcher never stops the engine or an unowned PID.
5. **Automatic-variable collision.** `Test-NativeBaseline.ps1` declared `-Pid`,
   which collides with PowerShell's read-only `$PID` automatic variable. It is now
   `-TargetPid` with a `-Pid` alias; the local probe PID was renamed so it cannot
   overwrite the parameter.

Affected scripts: [Common.ps1](../../tools/win001/scripts/Common.ps1) (shared
helpers), [Test-Environment.ps1](../../tools/win001/scripts/Test-Environment.ps1)
(launcher self-test), [Start-Workload.ps1](../../tools/win001/scripts/Start-Workload.ps1)
(exit-code helper), [Test-NativeBaseline.ps1](../../tools/win001/scripts/Test-NativeBaseline.ps1)
(`-Pid`/`-TargetPid` collision), plus new
[LauncherChecks.ps1](../../tools/win001/scripts/LauncherChecks.ps1) and
[Test-Launcher.ps1](../../tools/win001/scripts/Test-Launcher.ps1). The builder
[package.py](../../tools/win001/package.py) gained `--reuse-tools` and
`--correction-zip` for binary-preserving refreshes; C3 adds `--label` so
correction/update documents carry the actual package label instead of a stale
hard-coded one.

### Checks performed for the correction

- Launcher self-test on macOS ARM64 PowerShell 7.7: 30/30 checks pass. Coverage:
  no arguments, explicit empty and null arrays, multiple arguments, arguments with
  spaces, embedded quote, trailing backslash, executable path with spaces, stdout
  and stderr separation, zero/nonzero exit, `Start-OwnedProcess` exit code, timeout
  and owned-process cleanup.
- PSScriptAnalyzer 1.25.0 against the Windows PowerShell 5.1 syntax, command and
  type profiles: no findings; all 17 scripts parse.
- Package manifest and ZIP integrity, regenerated by the package builder.

These are macOS/PowerShell 7 runtime checks plus static Windows PowerShell 5.1
compatibility analysis. They do **not** prove the corrected scripts work on
Windows. The next physical step is rerunning `Test-Environment.ps1`, which now runs
the launcher self-test and must show the four tool invocations returning 0.

## WIN-001-C2 workload runtime correction (2026-12-03)

### Actual Windows evidence after WIN-001-C1

On the physical Windows PC (build 26300, Radeon RX 6700 XT, driver
32.0.21045.29003), the corrected C1 package passed environment verification with
exit code 0 and zero warnings: all 274 manifest entries, all 13 executables, all 30
launcher checks at that revision, and all 15 Python analysis tests (after the local
Python-alias correction) passed. The next experiment failed before telemetry
collection began. Both the automatic-only and 20 ms explicit-flush baselines ended
with the controlled workload exiting with code 3:

```
IDXGISwapChain.GetBuffer(1) failed (0x887A0001)
```

`0x887A0001` is `DXGI_ERROR_INVALID_CALL`. Those runs are retained as failed
diagnostic evidence. There is still no Windows telemetry, native-trial or
input-latency evidence.

### Root cause

Microsoft documents `DXGI_SWAP_EFFECT_FLIP_DISCARD` (and `FLIP_SEQUENTIAL`) as
allowing applications read/write access **only to buffer 0**; the runtime rotates
the presented surface. The workload created a render-target view for every buffer in
the chain (0..2) during initialization, so `GetBuffer(1)` was invalid.

Two additional defects would have prevented correct rendering after creation:
the immediate-context vtable indices omitted the four `ID3D11DeviceChild` methods
(`GetDevice`, `GetPrivateData`, `SetPrivateData`, `SetPrivateDataInterface`), making
every context call four slots early, and the current-back-buffer query used slot 25
(`IDXGISwapChain1::SetBackgroundColor`) instead of slot 36
(`IDXGISwapChain3::GetCurrentBackBufferIndex`). The swap-chain `GetBuffer` (9) and
`Present` (8) slots were already correct.

### Corrected rendering strategy

- Request a two-buffer `DXGI_SWAP_EFFECT_FLIP_DISCARD` chain (documented minimum)
  with `DXGI_SCALING_STRETCH`, `R8G8B8A8_UNORM`, single sample and render-target
  usage.
- Create **one** render-target view from `GetBuffer(0)` and re-bind it after every
  `Present`. Do not pre-create views for buffers 1..N-1 and do not use
  `GetBuffer(1)` as a rendering target. The buffer-0 view remains the writable
  surface across flips.
- Read `IDXGISwapChain1::GetDesc1` after creation, validate the actual descriptor
  and record it. `IDXGISwapChain3::GetCurrentBackBufferIndex` is optional diagnostic
  data only; the workload does not depend on it.
- Select `vs_5_0`/`ps_5_0` for feature level 11+ and `vs_4_0`/`ps_4_0` for 10.x.
- Keep timestamped pre-Present QPC, FPS pacing, transitions/pauses, window/PID
  identification and continuous animation unchanged.

### Diagnostics and smoke test

`experiments/presentation-workload/D3DContract.cs` centralizes the descriptor,
validation, HRESULT names and verified vtable slots. The workload records the
selected adapter, feature level, requested and actual swap-chain descriptors,
`HWND`, client size and optional current back-buffer index. Initialization failures
now include the failing operation, symbolic and numeric HRESULT, and the collected
D3D state.

Standalone gate (no ETW, no `Lossless.dll`, no evidence files):

```powershell
.\tools\presentation-workload.exe --graphics-smoke --seconds 3
```

It prints `GRAPHICS_SMOKE=START`, adapter/feature-level/swap-chain diagnostics,
frame count, elapsed time and average submitted FPS, then `GRAPHICS_SMOKE=PASS`
(exit 0) or `GRAPHICS_SMOKE=FAIL` (exit 3). `Test-Environment.ps1
-RunGraphicsSmoke` runs the same check.

### Verified local PowerShell corrections

- `Get-PythonCommand` ignores `python.exe` under `...\Microsoft\WindowsApps` and
  falls back to `py.exe -3`.
- `Test-Environment.ps1` and `Invoke-ManagedChecks.ps1` run Python `unittest`
  through `Invoke-ToolProcess`, capture stdout and stderr separately, and use the
  actual child exit code. Unittest progress/success written to stderr is surfaced as
  notes and cannot terminate PowerShell.
- `Find-EnginePath` reads `HKCU:\Software\Valve\Steam` (`SteamPath`), the machine
  Steam keys, and `steamapps\libraryfolders.vdf`, then searches
  `steamapps\common\Lossless Scaling\Lossless.dll`.
- Launcher regression grew to 37 checks (alias filter, Steam path composition,
  unittest stderr handling, plus the existing process/quoting checks).

### Build-host checks and packages

Build host: macOS ARM64, .NET SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`; not a
reproduction of SDK 10.0.404/runtime 10.0.15.

- `102` workload checks (48 timeline/config + 54 DXGI/D3D contract assertions);
  `153` telemetry, `1396` delivery, `4563` policy, `43` combined checks.
- `37/37` launcher regression checks on PowerShell 7.7.0.
- PSScriptAnalyzer 1.25.0: no PowerShell 5.1 syntax/command/type compatibility
  findings and no analyzer errors; all 17 scripts parse.
- Full package: 274 files, 79.9 MiB uncompressed, 35.2 MiB ZIP,
  SHA-256 `af0d73569515af6251bf9ac4d7823cc563fa5c8cdea883335404d9820b8f9034`.
- Incremental update against the C1 package (`ca3ae2f`): 18 entries, 258,559 bytes,
  SHA-256 `7309a69f37a0a8ab939c29715a208d357cab3b812f261aa6f088c296a4d3f9cd`.
  It contains the workload/checks binaries, four changed scripts, package docs,
  manifest/provenance/validation metadata and `UPDATE.md`; it contains no
  `results/` path and applying it preserves an existing `results/` tree.
- Binary provenance is mixed by design: eleven tools are byte-identical to the
  verified `ca3ae2f` package; `presentation-workload` and
  `presentation-workload-checks` are republished from `907032a`. The per-project map
  is in `PROVENANCE.json` (`binarySourceCommits`).

These are build-host checks. Windows execution of the corrected workload, graphics
smoke, ETW delivery, native trials and adoption/capture review remain pending. The
expected next results are `GRAPHICS_SMOKE=PASS` and a workload window with continuous
animation; only then can the telemetry baselines be rerun.

## WIN-001-C3 native probe foreground correction (2026-12-04)

This section records operator-reported Windows runtime evidence supplied for C2
and the C3 probe/packaging correction. The C3 build and deterministic checks were
run on the macOS build host. The C3 probe and the new `-FocusPolicy` launcher
wiring have **not** executed on Windows; the two local PowerShell patches were
separately verified on Windows by the operator.

### C2 workload and native baseline evidence

The physical Windows PC (Radeon RX 6700 XT) passed the standalone graphics gate:
D3D11 `FLIP_DISCARD`, 180 frames over 3 s, 60 FPS, engine DLL file version
`3.2.2.0`. The C2 workload correction is therefore runtime-verified for this
graphics-smoke condition; telemetry and native trials were not yet run at that
point.

The first corrected WGC baseline (`20261204-001424-native-baseline-wgc-r1`)
produced:

- all 11 exports present; `Init` true in 20.19 ms; `ApplySettings` returned void in
  0.58 ms; `Activate` true in 28.60 ms;
- callback `status=2 error=0` with target HWND `394726` and source PID `8752`;
- immediate abort in the active focus guard; clean `UnInit`; probe/watchdog exit 3;
- workload submission rate 60.004 FPS over 661 presents.

No settings-change trial is valid before this gate passes. The suspected cause is
that the engine created and focused its own output window, but that identity was
**not confirmed**. The C3 probe therefore keeps the guard fail-closed and
instruments the exact predicate instead of relaxing it.

### Probe correction

`experiments/native-fg-probe` now separates platform observation from a pure
`FocusGuard` classifier and records a structured `focus` journal entry on every
policy transition or failure. The record includes the requirement, policy, verdict,
machine-readable code and detail, target/foreground/engine-foreground
HWND/PID/class/visibility/root facts, callback status/error/HWND/age, probe PID and
console HWND. Titles are not collected.

- The default `--focus-policy strict` accepts only the exact target HWND. Target
  closure, target ownership changes, non-active/wrong-target/error callbacks,
  cancellation and watchdog termination are never accepted.
- `--focus-policy engine-output` is opt-in and provisional. It accepts a
  non-target foreground window only when it belongs to the probe process that
  loaded `Lossless.dll`, is visible, is top-level, is not the console, and the
  engine's `GetForegroundWindowEx` (queried on the native STA) returns either that
  HWND or the source target. Unrelated PIDs, target-PID siblings, hidden/child
  windows, engine query failures and engine disagreement are rejected.
- Engine queries run through `CoreThread` with its re-entrant inline path when the
  guard is already on the STA, so an ApplySettings guard cannot deadlock. Query
  error information is drained on the calling STA before the next native call.
- The pure classifier adds 23 deterministic cases to the existing 54, for `77`
  probe checks. `Test-NativeBaseline.ps1` and `Test-NativeCapabilities.ps1` expose
  `-FocusPolicy strict|engine-output` (default `strict`); the baseline gate is
  keyed by policy.

### Verified PowerShell patches incorporated

The local Windows-verified patches are now source:

- `LauncherChecks.ps1` uses `Get-PythonCommand` and passes its `File`/`Prefix` to
  `Invoke-PythonUnittest` instead of constructing a `python3` command directly
  (37/37 checks passed on Windows).
- `Common.ps1` `Ensure-NativeHelpers` uses `Add-Type -TypeDefinition` with an
  explicit `Win001` namespace instead of passing a complete C# compilation unit
  through `-MemberDefinition`; the helper compiles and collection proceeds.
- `Get-PythonCommand` keeps Windows alias filtering and now also resolves
  `python3`/`python` on non-Windows build hosts, preserving the cross-platform
  launcher regression.

### Windows delivery evidence (operator-reported)

A 50 s run with `--flush-ms 20`, 64 KiB buffers and the 1250 ms confirmed holdback
reported a confirmed median of 60 FPS, `1874` healthy windows, `1816` confirmed
windows and `1865` provisional views available. It recorded `2997`
event-to-callback observations with median 32 ms, p95 42 ms, p99 45 ms and maximum
46.7958 ms, with zero ETW loss, buffers lost, queue drops or late deliveries.

Automatic-only (`--flush-ms 0`) rejected one late event at the 1250 ms holdback
(maximum 1991.7483 ms) and one at the 2500 ms holdback (maximum 2835.0625 ms),
with zero ETW/queue losses. The 2500 ms holdback exceeds the default 2 s freshness
horizon and is diagnostic only. These are single-run operator observations, not a
release budget. Production tolerances are unchanged; the negative automatic-only
results are retained for separate investigation. Q-024 remains open.

## WIN-001-C4 post-activation focus settlement (2026-12-04)

This section records the next Windows run of the C3 package and the C4 diagnostic
correction. The C3 package was applied on the physical Windows host and executed;
the strict WGC baseline failed with a newly precise focus snapshot. C4 changes only
the diagnostic probe and package documentation. It does not relax the strict
policy, does not change engine-output identity checks, and does not add production
actuation.

### C3 package Windows run

The C3 package `0dac301` ran on the same host (Windows build 26300, Ryzen 5 5600X,
Radeon RX 6700 XT, driver 32.0.21045.29003):

- Environment verification passed: all `274` manifest entries, `37/37` launcher
  checks, `15` Python tests, `77` probe checks, `102` workload checks and the
  graphics gate (`GRAPHICS_SMOKE=PASS`, D3D11 `FLIP_DISCARD`, 180 frames/3 s,
  60 FPS). These are the C3 executables, not the C4 build.
- Strict WGC run `20261204-010200-native-baseline-wgc-r1` used engine `3.2.2.0`
  (SHA-256 `626B196D799606CD4250B7B29E04228692AB70CF56A5D1BBB56D748C8219F0EB`).
  Target HWND `1705782`, source PID `11856`; all 11 exports present; `Init` true
  in 20.80 ms; `ApplySettings` void in 0.78 ms; `Activate` true in 29.86 ms;
  callback `status=2 error=0` for the target.
- About 4.5 ms after `Activate` returned, the structured `focus` record
  contained: target HWND `1705782`/PID `11856`, visible and valid, class
  `OpenLS-WIN001-Workload-11856`; Win32 `GetForegroundWindow()` HWND `0`, PID `0`
  with no window; `GetForegroundWindowEx` on the native STA resolving the exact
  target; callback `status=2 error=0` HWND `1705782` age `2` ms. The guard denied
  with `foreground-not-target`/`none`, `UnInit` was clean, and the probe/watchdog
  exited `3`. The workload submitted 593 presents at 60.0075 FPS over the 9.89 s
  baseline segment before teardown.
- This is **not** evidence of an engine-owned output HWND. The engine-output policy
  cannot repair a null Win32 foreground, so C4 does not invoke or recommend it for
  this failure. Native settings adoption and capture continuity remain unknown.

### Settlement design

[FocusSettlement.cs](../../experiments/native-fg-probe/FocusSettlement.cs) is a
pure classifier; [Program.cs](../../experiments/native-fg-probe/Program.cs) owns
the clock, sampling and journal. After the initial `Activate` returns true and the
matching active callback is observed, the probe samples the focus observation every
`15` ms for at most `250` ms and continues only while all of these hold:

- Win32 foreground is null (no window, not merely a hidden window);
- the target is still a window owned by the expected PID;
- the callback is `status=2`, `error=0` for that target;
- `GetForegroundWindowEx` resolves the exact target HWND.

Any actual foreground ends settlement and is evaluated by the unchanged
`FocusGuard` with the configured policy, so `strict` still rejects everything but
the target and the opt-in `engine-output` policy keeps its identity checks. An
unrelated app, target-PID sibling, console, engine-output window under strict,
engine disagreement/query failure, target closure/ownership change, callback
error/non-active state, cancellation or watchdog termination aborts immediately.
A null foreground that reaches the deadline aborts with `settlement-timeout`;
sustained null is never accepted. Settlement never submits settings, runs once per
initial activation and never during an ordinary active phase. Restart is a separate
control: its post-activation waits are ownership-only and do not reuse the
settlement grace.

The journal adds `focus_settlement_begin` and `focus_settlement` records. Each
transition and the terminal outcome records the phase, window/sample, elapsed and
activation-age milliseconds, verdict, code, detail and the same
target/foreground/engine/callback facts as the `focus` record. `strict` remains
the default; `engine-output` remains opt-in and provisional.

### Checks and packaging

Build-host checks (macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`, not
the Windows SDK 10.0.404/runtime 10.0.15): `99` probe checks (`22` new settlement
cases), `102` workload, `153` telemetry, `1396` delivery, `4563` policy, `43`
combined, `37/37` launcher, `9` `test_analyze.py` and `6` present-summary Python
cases; frontend, probe, checks and Windows x64 publish succeed. The frontend was
not changed. These are managed checks, not Windows settlement evidence; the
settlement path has not executed on Windows yet.

Package built from clean worktree package-source commit `f2a2d72` (branch
`development`, `dirty: false`): complete `274` files, 79.9 MiB, ZIP
`36,955,102` bytes, SHA-256
`631f643c7b94ea5937db7f2073368df1732c59c6122a418ddd2e482adc185e89`;
incremental update against exact C3 package `0dac301`: 11 included files plus
update metadata (14 ZIP entries), `271,141` bytes, SHA-256
`5c0fe1c2cca7c453d773d25efb8995718d0f7874eff41024aefa03a8a8de6394`, with no
`results/` paths. Eleven tools are byte-for-byte from the C3 package; the probe
and probe-checks are republished from `f2a2d72`. Extracting the update over a copy
of the C3 base reproduced all 274 complete-package hashes (0 differences). Staged
in the shared builds directory as `win001-toolkit-f2a2d72.zip` and
`win001-toolkit-update-f2a2d72.zip`; staged copies were SHA-256 verified and no
existing file was overwritten. Exact hashes also appear in the
[C4 handoff](../history/PROGRESS_ARCHIVE.md#win-001-c4-post-activation-focus-settlement-2026-12-04).

### Limitations and next action

Settlement is diagnostic. A run that times out proves only that Win32 foreground
did not return within 250 ms; it does not prove capture loss or engine failure, and
a settled run does not prove Windows kept the target foreground for the schedule.
The C4 probe/package must run on Windows before any claim about the transition.
Next: apply the update/complete package, run the graphics gate and the strict WGC
baseline, then review `focus_settlement` records. Only after a passing strict
baseline may the opt-in policy be considered for a *different* foreground identity
(not for a null foreground). Settings-change trials remain gated per policy.

## WIN-001-C5 telemetry marker file sharing correction (2026-12-04)

This section records the C3 package telemetry-matrix failure and the C5 correction.
C5 changes only diagnostic file reads. It does not alter telemetry policy,
thresholds, eligibility, native focus/settlement logic, ABI, capture APIs or
production behavior.

### Observed Windows state before C5

- Two staged C3 20 ms telemetry baselines passed; with the earlier C2 baseline there
  are three passing 20 ms baseline runs in the session. Automatic-only remains
  unresolved.
- An operator-run official engine reference reported 60 native / 120 output FPS
  with 26,501 foreground samples and zero nulls, and recorded output-window
  creation and destruction. It did **not** independently measure displayed frames
  or input latency; these are operator-reported observations, not a latency budget.
- Fifteen completed telemetry-matrix jobs (flush 10/20/50/100 ms at 64 KiB, flush
  20 ms at 4 KiB; three repetitions each) exited `2`. Collection itself succeeded:
  the inspected run had `908` healthy rows and `803` valid confirmed rows, and its
  report CSV/summary were written. The remaining matrix jobs were interrupted and
  are not passing evidence.
- The analysis failure is a Windows sharing violation on the workload's
  `steps.csv`. `telemetry-latency` and `policy-observer` used `File.ReadAllLines`,
  whose read-only share mode cannot coexist with the workload's append handle
  (`FileShare.Read`). Both consumers also re-read their own CSV while their writer
  handle was open. Waiting for the workload to exit was not possible: the launchers
  stop it only after the consumer process exits, and the consumer analyzes first.

### Correction

[StepMarkerFile.cs](../../experiments/shared/StepMarkerFile.cs) is a shared reader
compiled into both consumers and the checks project. It:

- opens with `FileAccess.Read`/`FileShare.ReadWrite` so a live writer holding
  `FileShare.Read` does not force a sharing violation;
- reads a bounded snapshot and parses only complete, newline-terminated records; a
  partially written trailing record is reported and ignored, never treated as a
  marker;
- preserves fail-closed validation: required header, `1..4096` markers, three
  fields, `below`/`above`, finite positive threshold, consumer QPC bounds, and
  strictly ascending QPC;
- accepts the recording window bounds from `telemetry-latency` and the positive,
  unbounded QPC rule from `policy-observer`, so eligibility logic is unchanged.

[EvidenceLines.cs](../../experiments/shared/EvidenceLines.cs) provides the same
shared read access for each consumer's own flushed CSV. The workload writer already
flushes every marker immediately (`Evidence.Marker` calls `StreamWriter.Flush`) and
flushes the other streams at segment/dispose boundaries, so records visible to a
reader are complete; the snapshot logic still protects the boundary between two
writes.

### Checks and limitations

Build-host checks (macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`):
`37` new marker checks, `153` telemetry, `1396` delivery, `4563` policy, `43`
combined, `102` workload, `99` probe, `37/37` launcher, `9` `test_analyze.py` and
`6` present-summary Python cases; frontend, probe, consumers and Windows x64
publish succeed. The marker checks include complete/CRLF/BOM files,
missing/empty/header-only inputs, field/direction/threshold/QPC/order failures,
both consumer bounds, the 1 MiB/4096 limits, and a concurrent writer/reader with a
partial append. Windows share-mode enforcement is not observable on macOS; there
the concurrent case passes trivially, so the real regression check is the Windows
matrix rerun. No Windows runtime actuation was performed for C5. The package now
ships `step-marker-checks.exe`; `Test-Environment.ps1` verifies it and
`Invoke-ManagedChecks.ps1` runs it as a required check, which gives the operator a
direct Windows-hosted test of the simultaneous writer/reader path.

Package built from clean worktree package-source commit `c08e3cd` on
`development` (`dirty: false`). All 14 tools were republished from `c08e3cd`
(this correction did not reuse prior binaries). Complete package: `278` files,
80.1 MiB, ZIP `37,040,463` bytes, SHA-256
`4a4a847428aaf3dada6411be9b81348ae1ecfaf6667815a136a8e8c282b6c61d`.
Incremental update against the exact C4 package `f2a2d72`: `38` changed files
plus update metadata (`40` included files, 43 ZIP entries), `1,360,385` bytes,
SHA-256 `5f6740e7500308f4e7feda5f491d75775b5a1e184173e5d8560290f8e7e96f71`,
with no `results/` paths. Extracting the update over a copy of the C4 base
reproduced all `278` complete-package hashes (0 differences); all 15 packaged
executables are PE32+ x86-64; no `Lossless.dll` or PDB is present. Staged in the
shared builds directory as `win001-toolkit-c08e3cd.zip` and
`win001-toolkit-update-c08e3cd.zip`; staged copies were SHA-256 verified and no
existing package was overwritten.

Next: apply the C5 update/complete package, run the graphics gate, and rerun the
telemetry and policy matrices. A passing run must show exit `0` plus the
`.responses.json`/`.desired-responses.json` artifacts; failure to create them is a
failed trial. Automatic-only remains unresolved and is not repaired by C5.

## WIN-001-C6 native capability launcher journal correctness (2026-12-04)

This section records the C4 package native capability runs and the C6 correction.
C6 changes only the capability launcher's journal/watchdog analysis and gate
validation. It does not change the probe, the `FocusGuard`/`FocusSettlement`
classifiers, the focus policies, policy, telemetry, ABI, capture APIs or any
production code.

### Observed Windows state before C6

The C4 package `f2a2d72` was applied on the same host (Windows build 26300, Ryzen 5
5600X, Radeon RX 6700 XT, driver 32.0.21045.29003). Strict WGC baseline
`20261204-012156` recorded a null Win32 foreground at 3.4 ms, a verified
probe-owned `LosslessScaling` foreground at 19.9 ms, and failed strict closed. The
opt-in engine-output baseline `20261204-012513` passed the probe/watchdog gate with
30 s of observation, `2699` workload presents at ~60.002 FPS and a clean shutdown,
but provides no independent output/content proof. A first noop capability run
`20261204-012751` failed before activation because an operator Windows menu took
the foreground; a repeat `20261204-013048` produced a healthy journal (`exitCode`
0, watchdog exit 0, two identical `ApplySettings` returns at 0.0048 ms and
0.0128 ms, active callback then `off`, clean `UnInit`, `journal_end`
`droppedRecords` 0).

Both capability launcher runs aborted after the probe had exited. The first failure
was a strict-mode missing-property error; the second run aborted in the same
analysis path. Source review against the actual JSONL found two defects in
`Get-ProbeJournalStats`:

- the engine version was read from `data.version.FileVersion`, but the session
  record carries `data.FileVersion`, so `Set-StrictMode -Version 2.0` terminated
  with a missing-property error (reproducible on PowerShell 7.7.0);
- `Completed` compared the last record with `session_end`, but a healthy journal
  ends with the flat `journal_end` record (`{kind, droppedRecords}`, no envelope),
  so no clean run could ever be marked complete.

The remaining records were collected through a generic `List[object]` piped into
`Where-Object`/`Group-Object` and rebuilt with `@(...)`; that collection path is
the only code in the launcher that differed from the Windows-verified helpers and
is replaced by an `ArrayList` plus explicit `ToArray()` and indexed loops. The exact
Windows PowerShell 5.1 exception text was not reproduced on the build host (no 5.1
instance was run); the collection rewrite removes the path, and the reader can no
longer abort the launcher.

### Correction

- `Get-ProbeJournalStats` is total: it never throws. Missing files, unparsable
  lines, a missing/duplicated `session`, `session_end` or `journal_end`, records
  after `journal_end`, `droppedRecords > 0`, a non-zero `session_end.exitCode`, a
  false `uninitReturned`, `failure`/`cleanup_failure`/`cancelled` records, callback
  errors, call exceptions and calls without `call_end` all become `Problems` and
  `Completed` stays false. `Truncated` is reported separately.
- The session engine SHA-256, trial, focus policy, source HWND and source PID are
  cross-checked against the engine and workload the launcher resolved.
- `Get-WatchdogStats` validates the sidecar (exactly one `watchdog_start` and
  `watchdog_exit`, exit last, exit code present); the launcher requires the
  probe exit and the watchdog-recorded exit to agree.
- `Test-NativeCapabilities.ps1` records a per-trial result even when the probe call
  or analysis throws, writes a session summary even when the baseline gate or
  workload startup fails, validates the recorded gate's `ok`, `capture`,
  engine hash, focus policy and absolute 24 h freshness, and exits non-zero for a
  failed session or zero executed trials. Usage errors (no trials, `-Repeat` below
  1) exit `2`. A completed schedule still does not imply adoption.
- `Test-NativeBaseline.ps1` uses the same watchdog/journal validation, so the
  settings-change gate now also requires a well-formed terminal journal, no dropped
  or failure records, and matching exits.

### Regression fixtures and checks

`tools/win001/fixtures/journal/` contains sanitized fixtures built from the real
probe schema (synthetic engine/probe hashes, HWND, PIDs and class names; no host
paths or operator identifiers): well-formed success, pre-activation failure,
truncation without `journal_end`, truncation with a partially written trailing
record, dropped records, duplicated `session_end`, an unterminated call, a
malformed line, an empty journal, a minimal journal with empty
callback/call/phase collections, and watchdog sidecars (complete, truncated,
duplicated exit). `Test-JournalReader.ps1` (via `JournalReaderChecks.ps1`) runs `93`
checks over those fixtures, including expectation mismatches; `Test-Environment.ps1`
runs it and writes `journal-reader-checks.json`.

Build-host verification also included a temporary stub harness that exercised the
launcher control flow on macOS: a well-formed journal with probe/watchdog exit `0`
passes with exit `0`; a failure journal, truncated journal, engine mismatch, dropped
records, truncated watchdog and exit disagreement each fail with exit `1` while
retaining per-trial evidence; matching reuse also works, while a capture mismatch,
`ok: false` or a 30 h-old gate forces a live baseline and exits non-zero; zero
trials and `-Repeat 0` exit `2`. Those are control-flow checks, not native
execution.

### Checks and limitations

`99` probe, `102` workload, `37` step-marker, `153` telemetry, `1396` delivery,
`4563` policy, `43` combined, `93` journal-reader and `37/37` launcher checks pass
on the build host (PowerShell 7.7.0, `19` scripts parsed); `9` `test_analyze.py`
and `6` present-summary Python cases pass. Frontend, probe and native probe builds
and all 14 Windows x64 publishes succeed. PSScriptAnalyzer was not installed, so
the Windows PowerShell 5.1 profile analysis was not run.

The corrected analysis has not executed on Windows. Windows PowerShell 5.1
behavior, share-mode and file-locking behavior, and every native result remain
pending on the host. Fixtures prove parsing and fail-closed policy, not native
capability.

### Packages

Built from a detached, clean worktree at `d914cca` (`dirty: false`, all 14 tools
republished from that commit):

- complete package: `293` files, 80.2 MiB uncompressed, ZIP `37,067,650` bytes,
  SHA-256 `ba0d89d9b580a181886805ac88c291083d24f81080f2592ca0e70e60c7daf2bc`
- incremental update against exact C5 base `c08e3cd`: `55` included files,
  `1,402,140` bytes, SHA-256
  `561a7e41838d78b95db86394119595aa646525eed77b9c26e2a05b37bcddb658`, no
  `results/` paths
- all `293` manifest hashes verify; extracting the update over a copy of the C5
  base reproduced every complete-package hash (0 missing, 0 differences); no
  `Lossless.dll` or PDB is packaged
- staged in the shared builds directory as `win001-toolkit-d914cca.zip` and
  `win001-toolkit-update-d914cca.zip`; staged copies were SHA-256 verified and no
  existing package was overwritten

Next: apply the C6 update over the C5 installation (or use the complete package),
run `Test-Environment.ps1` (which now includes the journal-reader checks), then the
strict WGC/DXGI baselines and the capability matrix. Windows PowerShell 5.1
compatibility remains the outstanding gate.

## WIN-001-C6 follow-up/C7/C8 consolidated integration (2026-12-04)

Implementation commits `d4e50a9` (C6 follow-up), `57e678c` (C7) and `598f3b9`
(C8) on `development`, from start `bb5b4e2` with package base `d914cca`. No
production, telemetry, policy, capture, ABI or native behavior changed.

### Baseline watchdog sidecar

The C6 reader fix exposed a second launcher defect: `Test-NativeBaseline.ps1`
passed `$watchdogPath` to `Get-WatchdogStats` without assigning it, so
`Set-StrictMode -Version 2.0` failed the first baseline analysis after the probe
had already run. The launcher now initializes
`$watchdogPath = $probeOutput + '.watchdog.jsonl'` immediately before analysis.
`LauncherChecks.ps1` adds a static AST check: every `Get-WatchdogStats` call in
`Test-NativeBaseline.ps1` and `Test-NativeCapabilities.ps1` must receive a variable
with a preceding assignment in the same script. The launcher suite is now
`46/46`.

Coordinator-reported Windows PowerShell 5.1 runs with this local fix at base
`d914cca`:

- strict WGC baseline `20261204-022703-native-baseline-wgc-r1`: `ok=true`,
  probe exit 0, watchdog exit 0, complete journal;
- noop capability `20261204-022748-native-capabilities-wgc`: one executed trial,
  zero failures;
- target capability `20261204-022920-native-capabilities-wgc`: one executed
  trial, zero failures.

Passing these schedules does not verify native settings adoption, capture
continuity or visible content. Evidence is retained in the ignored
`artifacts/win001-evidence/d914cca-watchdog-local` staging area; no raw evidence
is tracked.

### Telemetry matrix reporting

C7 applies the reviewed patch exactly as mapped in
`artifacts/c7-reporting-review/patch/INTEGRATION.md`:

- new `scripts/TelemetryMatrixReporting.ps1` (pure grouping/validation),
  `scripts/TelemetryMatrixReportingChecks.ps1` (`126` portable checks),
  `scripts/Test-TelemetryMatrixReporting.ps1` (standalone entry point) and
  `fixtures/telemetry-matrix/` (C5-shaped run set, edge cases and an exit-status
  harness);
- `scripts/Test-TelemetryLatency.ps1` now aggregates flush and buffer matrices
  independently, exposes both keys on every group, keeps collection exceptions and
  missing/unparsable/invalid response artifacts in every denominator, preserves
  eligibility/measurement/unobserved counts, gates medians/percentiles on
  20/100/1000 samples, writes a reporting-error artifact and exits nonzero when
  reporting fails;
- `Test-Environment.ps1` runs the same checks and records
  `telemetry-matrix-reporting-checks.json`.

The coordinator explicitly approved the fail-closed missing/invalid response
policy (D-043). Reporting checks: `126/126`; stubbed end-to-end: `19/19`; six
mutants that reintroduce one committed defect each are detected. These are macOS
PowerShell 7.7.0 results. Windows PowerShell 5.1 execution and a real Windows
matrix remain pending.

### Overhead validation

C8 applies the reviewed `Test-Overhead.ps1` patch and adds
`scripts/OverheadSupport.ps1` plus `17` portable checks:

- workload duration covers setup, the 15 s baseline, one or two sequential
  collector runs and a 30 s margin, bounded to 1-3600 seconds;
- the controlled workload must be alive at startup settling and before/after each
  collector run;
- a collector must return an integer exit code, a readable summary, finite
  in-range values and integer byte counts covering the requested duration;
- failures write `status: failed` in `overhead-summary.json` and exit 1.

The reported physical 45 s + 45 s run exited 0: workload `15.093 s` at `15.32%`
of one core, telemetry `45.003 s` at `16.28%` / `46.5 MiB` peak working set and
observer `45.019 s` at `1.08%` / `39.8 MiB`. This is diagnostic overhead, not a
production overhead budget. Evidence is retained in the ignored
`artifacts/win001-evidence/d914cca-c8-local` staging area.

### Checks and limitations

Build host: macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`. `openls`
builds clean; `probe` has one pre-existing CS8632 nullable-annotation warning.
Managed: `99` probe, `102` workload, `37` step-marker, `1396` delivery, `4563`
policy, `43` combined. PowerShell 7.7.0: `93` journal, `46/46` launcher,
`126/126` matrix reporting, `17/17` overhead, `24` scripts parsed. Python: `9`
`test_analyze.py` and `6` present-summary cases. PSScriptAnalyzer was not
installed, so no Windows PowerShell 5.1 profile analysis was run.

Not verified: C7 on Windows PowerShell 5.1 or a real Windows matrix; C6 native
settings adoption/content; C8 production overhead; and every Windows runtime,
ETW/GPU/capture/latency claim. The C6 and C8 Windows results are coordinator
reports; the C7 checks are local macOS results.

### Packages

Built from a detached, clean worktree at `598f3b9` (`dirty: false`) reusing the
verified `d914cca` Windows x64 binaries (`publishPerformed: false`):

- complete package: `301` files, 80.3 MiB uncompressed, ZIP `37,091,409` bytes,
  SHA-256 `49c033d9943f22fb1b271a06a65f9b42038efcc1ba474043d0b4bf66660f6b82`
- incremental update against exact base `d914cca`: `19` changed files,
  `89,370` bytes, SHA-256
  `2f4af77b961cf35405c5c9834b51b7605c8170278d2d64e3893eda112ea6eba6`, no
  `results/` paths
- all `301` manifest hashes verify; extracting the update over a copy of the
  `d914cca` base reproduces every complete-package hash (0 differences); no
  `Lossless.dll` or PDB is packaged and no `results/` path is included
- staged in the shared builds directory as `win001-toolkit-598f3b9.zip` and
  `win001-toolkit-update-598f3b9.zip`; staged copies were SHA-256 verified and no
  existing archive was overwritten

Next: apply the `598f3b9` update over the `d914cca` installation, run
`Test-Environment.ps1` (journal, matrix reporting and overhead checks), the C7
checks and a real matrix on Windows PowerShell 5.1, then the strict WGC/DXGI
baseline and capability matrix.

## WIN-001-C9 diagnostic restart-stop classification (2026-12-04)

Implementation commits `12bfab0` (classifier, probe, reader, fixtures) and
`27d186d` (reader evidence window) on `development` from start `4d85108`; sole
tracked writer for this task. The accepted review is the ignored
`artifacts/native-restart-review` folder. No production `openls/*`, controller,
ABI, capture, telemetry, policy, manifest or watchdog behavior changed, and no
Windows actuation was performed.

### Evidence that motivated the correction

In the operator's WGC restart run
(`20261204-025054-native-capabilities-wgc`, package `d914cca`), the intentional
toggle-off `restart-stop-1` returned `false` 28.4 ms after the call started while
a fresh `status=0 error=0 hwnd=0` callback arrived 0.126 ms after it. The generic
probe `Call` rejects any `false`, so the restart control aborted before its 1 s
wait, unchanged apply and reactivation; the `CoreInvokeException` HRESULT was
the probe's own wrapper around its `InvalidOperationException`, not an engine
code. Legacy production code ignores the stop return and never verifies the
disabled callback. `false` alone therefore was neither acceptable as success nor
diagnostically correct to reject.

### Diagnostic classifier

`experiments/native-fg-probe/ActivateOutcome.cs` is a pure, intent-aware
classifier. An accepted disengagement requires all of: `false` return, no
thread-local native error, target still a window owned by the expected PID, an
allowed `ActiveTarget` pre-stop decision, an active pre-stop callback with
QPC/sequence evidence, a **first fresh** `status=0 error=0 hwnd=0` callback, an
ordered tail with no contradictory late callback, and the actual callback
arrival (native-call-start QPC delta) within a bounded five-second deadline.
`true`, missing/QPC-less/stale callbacks, `status=1`/`2`, nonzero error or HWND,
target loss, denied precheck, native error and timeout are rejected.

Engagement keeps the generic `false` rejection and requires a fresh
`status=2 error=0 hwnd=<target>` callback. Only the stop call may return `false`
(`rejectFalse: false` appears once).

### Ordering, overflow and logging

- The pre-stop focus guard and the observed-status sequence check execute on the
  native STA inside the same dispatch as `Native.Activate`; the sequence read is
  repeated after the `restart_stop_precheck` journal write so the only work
  between the check and the call is the timestamp and the call. A sequence change
  aborts with "retry the guard instead of bypassing it".
- Status callbacks carry a monotonic sequence and QPC into a bounded 256-entry
  history. `WaitFirstFresh` rejects an overflow **before** accepting any item,
  and `DrainHistory` fails closed on the same condition, so a dropped callback
  can never be silently skipped.
- Transition validation is ordered: pre-stop callback QPC/sequence before the
  fresh callback, fresh callback at or after the call start, and every late
  callback ordered after the accepted one. A contradictory late callback (for
  example re-engagement during the stop interval, or a pause after activation)
  rejects the transition.
- A rejected classification writes `restart_stop_rejected` /
  `restart_start_rejected` with the code, detail, call start, actual elapsed,
  deadline and before/after/late callbacks before the exception is raised.
  Accepted transitions write `restart_stop`/`restart_start`.

### Focus, apply and reactivation

`restart-apply-N` gains an explicit ownership-only pre-call guard (the generic
`ApplySettings` branch skipped restart-prefixed ids). Reactivation requires the
exact target foreground immediately before `Activate` (the ordinary
`TargetForeground` requirement), and the ordinary `ActiveTarget` policy
immediately after, before the accepted record is written. No settlement grace is
reused and no relaxed foreground kind is substituted, so an engine-output
foreground under strict policy fails the restart trial closed. The native thread
error capture and the watchdog timeout/termination behavior are unchanged.

### Journal reader

`Get-ProbeJournalStats` now collects restart records, focus purposes, per-call
records and ordered callbacks. For a `restart` trial it requires exactly two
accepted, ordered `restart_stop`/`restart_start` pairs with
`restart-stop-N`/`restart-start-N` ids, matching `call_end` return values,
`restart_stop_precheck` ordered/overflow-free evidence, an allowed
`ActiveTarget` pre-restart-stop focus with an active callback, the disabled
callback between the stop call start and its acceptance record, an allowed
ownership-only pre-restart-apply focus,
an allowed `TargetForeground` pre-restart-start focus, the active callback inside
the start call, and an allowed `ActiveTarget` post-restart-start focus before
acceptance. Missing, duplicate, unordered or rejected evidence, a paused
`2 -> 1` callback transition (the DXGI strict failure shape) and any `false`
`Activate` return outside an accepted `restart-stop-N` fail the journal.
`FailedCalls` keeps its original meaning (exception or native error only).

### Fixtures and checks

Twelve sanitized fixtures under `tools/win001/fixtures/journal/`:
`success-restart`, `restart-stop-no-evidence`, `restart-stop-error`,
`restart-stop-still-active`, `restart-stop-missing-start`,
`restart-stop-exit3` (the original false-return/failure/exit-3 shape),
`restart-dxgi-strict-paused`, `restart-duplicate-stop`, `restart-unordered`,
`restart-record-in-noop`, `activate-false-noop` and
`restart-stop-callback-after-end` (a disabled callback that arrives after
`call_end` but before acceptance, which is accepted). Only the two consistent
success fixtures complete; every inconsistent fixture has a named problem.

Build host: macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`.
`openls` builds clean (`0` warnings, `0` errors); `probe` keeps its one
pre-existing CS8632 warning; the native probe and checks build clean on a forced
rebuild. Managed: `147` probe (48 new classifier cases), `102` workload, `37`
marker, `153` telemetry, `1396` delivery, `4563` policy, `43` combined, `155`
journal reader (62 new restart checks), `46/46` launcher, `24` scripts parsed,
`9` `test_analyze.py` and `6` present-summary Python cases.

### Packages

Built from a detached, clean worktree at `27d186d` (`dirty: false`); the probe
changed, so every win-x64 binary was republished
(`publishPerformed: true`, `binarySourceCommit: 27d186d`):

- complete package: `313` files, 80.6 MiB uncompressed, ZIP `37,140,146` bytes,
  SHA-256 `55ed836f27f943db229bfdbf31f13de838bba34a46db683193a7375867a0ca1f`
- incremental update against exact base `598f3b9`: `50` files,
  `1,423,622` bytes, SHA-256
  `b071006f8bb421d957c740080bf20a0b35bffc78ac35e3f3e83473a88009779d`
- all `313` manifest hashes verify in the package; extracting the update over a
  copy of the `598f3b9` package reproduces every complete-package hash (0
  differences); `unzip -t` reports no errors; no `Lossless.dll` or PDB is
  packaged and no `results/` path is included
- staged uniquely in the shared builds directory as
  `win001-toolkit-c9-27d186d/`, `win001-toolkit-c9-27d186d.zip` and
  `win001-toolkit-update-c9-27d186d.zip`; no existing archive was overwritten.
  An intermediate `12bfab0` build (before the post-call callback evidence
  correction in `27d186d`) was discarded, so exactly one C9 package is staged
- package source commit `27d186d`; published delivery commit `b987e3c`. The only
  difference between them is repository documentation (`docs/ACTIVE_TASKS.md`,
  `docs/reference/WIN001_TOOLKIT.md`), neither of which is packaged, so the
  packaged tree is identical

### Limitations and next action

The correction has not executed on Windows: managed checks, sanitized fixtures
and a macOS publish are not native focus, capture, GPU or latency evidence. The
stop-return semantics remain unproven beyond one observed sample; `hwnd=0` for
the disabled callback is the one observed shape; the explicit-target stop form is
not proven equivalent to legacy `Activate(0)`; and a passing pair still proves no
teardown completion, adoption, capture continuity, seamless update, output FPS or
latency change. No bypass or DXGI restart trial is part of C9.

Next: apply this package on Windows, run `Test-Environment.ps1` (including the
`155`-check journal suite) and a strict WGC `restart` run, review
`restart_stop_precheck`/`focus` purposes and the two accepted pairs, then decide
separately whether an `engine-output` rerun or any DXGI restart work is
authorized. Keep failed trials in the denominator.

## Telemetry matrix and PresentMon follow-up (2026-12-04)

Separate from C10, the staged Windows telemetry matrix is based on `27d186d`:
all `21/21` runs completed with `exitCode: 0`. This is three repetitions
each of 10/20/50/100 ms flushing at 64 KiB and 4/16/32 KiB buffers at 20 ms.
Results are staged outside Git under `results/27d186d/`; raw diagnostic files are
not committed.

The separate PresentMon v2 stdout smoke has `observer.stdout.txt` at zero bytes
while the verified workload's `presents.csv` contains 913 present records.
Troubleshooting is suspended after that observation. It is not output-adoption,
capture-continuity, or latency evidence.

## WIN-001-C10 diagnostic restart focus observation (2026-12-04)

Owner: WIN-001 delivery owner, Copilot SDK agent, 2026-12-04. Starting commit
`cbfd05ac16f8bd1af2d7cb29a8c9403355a8424a` on `development`; `origin` and
`upstream` were verified and the remote branches fetched before edits. The
accepted local C10 review and only the necessary C9 journal records were checked:
the post-restart foreground was a nonzero invalid HWND, not actual NULL. No new
native capability conclusion follows from that evidence. No Windows commands,
native actuation, security changes or S1 patch are in scope.

Implementation contract and record schema:
[probe README](../../experiments/native-fg-probe/README.md#c11-restart-focus-stability-observation-diagnostic-only).
The ordinary focus rejection and failed exit remain; only that foreground denial
can collect up to the fixed return + 250 ms deadline. Allowed focus later is an
observation, never an accepted restart. Initial settlement decisions are unchanged.
Callback entry/publication and transition gaps now fail closed; target identity is
pinned across restart. Native query overruns cannot be preempted and remain under
the existing watchdog; no deadline reset, further settings or activation occurs.

### Local checks and handoff

Validation rerun on macOS ARM64 with SDK `11.0.100` and runtime `11.0.0`.
Managed probe checks use `DOTNET_ROLL_FORWARD=Major`, not the recorded .NET 10
runtime:

- `dotnet build openls -c Release --no-restore`: passed, 0 warnings/errors.
- `dotnet build probe -c Release --no-restore`: passed with one existing
  CS8632 nullable-context warning.
- `dotnet build experiments/native-fg-probe -c Release --no-restore`: passed,
  0 warnings/errors.
- `DOTNET_ROLL_FORWARD=Major dotnet run --project experiments/native-fg-probe-checks -c Release --no-restore`:
  **201** checks passed, including **54** C10 cases; no native calls executed.
- `pwsh -NoProfile -File tools/win001/scripts/Test-JournalReader.ps1`:
  **170 passed / 0 failed**; the observed-focus, deadline-failure and forged
  success fixtures all retain failed-trial status, cleanup, and unclassified
  adoption.
- `pwsh -NoProfile -File tools/win001/scripts/Test-Launcher.ps1`:
  **46 passed / 0 failed**.
- `python3 -m unittest discover -s experiments/native-fg-probe -p test_analyze.py`:
  **9 passed**.

### Packages

Built from a clean detached worktree at implementation/package-source commit
`48a19138e6608f7a30c62cb9b140adb2b43169b8` (`dirty: false`), on macOS ARM64 with
SDK `11.0.100`. The complete toolkit has **316 manifest-listed files** (318 ZIP
file entries including the two root manifests), 80.7 MiB uncompressed, and ZIP
size `37,161,842` bytes; SHA-256
`e8d40e612e2714771d8d08ec55fea7dec5f4cd87473a9a9c516f46d6d6257661`. The update
against exact base package/source `27d186d6721cf9b5b0900d94d142e8d32bb25832`
contains **15 payload files** (18 ZIP entries including update metadata), is
`329,245` bytes, and has SHA-256
`60b13e98cc9be6ea9a155e11e2755cc3371863f54a1c028818ee373b2e0b1e4c`. Applying it
over the exact base reproduced all 316 package-manifest hashes with zero
mismatches. All 14 tool projects are present; every apphost is PE32+ x86-64.
The package excludes `Lossless.dll`, PDBs and raw results (only
`results/README.txt` is included).

Staged uniquely under the shared builds area as
`win001-toolkit-c10-48a1913-r2/`,
`win001-toolkit-c10-48a1913-r2.zip` and
`win001-toolkit-update-c10-48a1913-r2.zip`. Provenance records that the two
changed applications (`native-fg-probe` and `native-fg-probe-checks`) were
republished from `48a1913`; the other 12 unchanged tools reuse the verified
`27d186d` binaries.

A first all-project republish stopped at the unchanged `telemetry-latency` project
with CS0234 (`OpenLs.Telemetry` missing) in a clean worktree. No unrelated project
was changed; the established reuse-and-republish procedure produced the complete
toolkit above. Its initial partial output,
`win001-toolkit-c10-48a1913/`, could not be replaced: `package.py --force` reported
`OSError [Errno 16] Resource busy: 'scripts'` on the shared mount. It was left
untouched; the final package uses fresh `-r2` paths.

The intentional untracked `openls.code-workspace` is not part of C10. Windows
PowerShell 5.1, Windows execution, native behavior, settings adoption, teardown
completion, capture continuity, output FPS and input latency remain unverified.
Do not attribute callbacks during `UnInit` to spontaneous failure during
sampling.

### Publication and next owner

Implementation/package-source commit `48a19138e6608f7a30c62cb9b140adb2b43169b8`
and delivery-record commit `93849e30f851f9dfede316aaeaa345f9d5ec649d` were
published to `origin/development`; the remote head was verified after push. No
promotion was made. Exclusive C10 tracked ownership is released. The next owner
is the Windows operator for the separate runtime gate; package creation on macOS
does not verify PowerShell 5.1 behavior, native focus behavior, settings adoption
or capture continuity.

## WIN-001-C11 probe stability observation and reader corrections (2026-12-04)

Owner: Copilot SDK agent, sole tracked writer, 2026-12-04. Starting commit
`6ac6a91` on `development`. The reviewed preparation
([PREP](../../artifacts/c11-stability-prep/PREP.md)) and independent review
([REVIEW](../../artifacts/c11-stability-review/REVIEW.md), F1-F12) were applied
with the README bullet re-anchored after the S2 section. The S2 harness, its
scripts and its fixtures were preserved. No Windows, `.NET` 10 runtime, Windows
PowerShell 5.1, native engine or production code was exercised.

### Classifier supersession

C10's single-sample `restart_focus_*` producer (`RestartFocusObservation`) is
superseded and removed. `RestartStabilityObservation` is a pure, stateful
classifier: three consecutive valid samples of the same verified engine-output
identity (HWND/PID/visibility/root/root-owner/class) at least 10 ms apart, all
before one immutable `restartReturnedQpc + frequency * 250 / 1000` deadline.
`null`/`invalid-nonzero` are unresolved and reset the run while retaining the
pinned candidate; any other valid foreground, identity change, engine
error/mismatch, callback gap/reversal/contradiction/overflow, dropped evidence,
cancellation or the deadline is terminal. `Program.cs` emits
`restart_stability_begin/sample/error/end`; the original post-restart denial,
`restart_start_rejected`, rethrow, exit code 3, failure record and `UnInit`
cleanup are unchanged. A confirmed observation is never restart acceptance,
output, adoption, continuity or latency evidence. Legacy C10 journals remain
readable only as rejected/failed evidence.

### Journal reader corrections

`Get-ProbeJournalStats` now collects `restart_stability_*` and corrects every
review finding:

| Finding | Correction |
|---|---|
| F1 | Re-derive a distinct visible top-level engine-output identity owned by the session `outputPid` (never the target itself), with the engine resolving the target or that output. |
| F2 | Require presence of every security-relevant sample/end/`journal_end` field and timestamp; a missing counter is a problem, not a zero. Sample/end deadlines must equal the begin value. |
| F3 | Require a non-empty callback tail; contiguous from `beforeSequence`, non-shrinking cumulative prefix across samples, `beforeSequence` constant, watermark non-regressing and equal to the latest callback and last tail entry. |
| F4 | Require every sample strictly between one begin/end, the rejecting `restart_start_rejected` before the observation, the failure record after it, and no `call_*`/`restart_*`/`focus`/`session`/`phase`/`cleanup_failure` record inside it. |
| F5 | Compute the 250 ms deadline and 10 ms separation with the probe's integer QPC truncation, not a double-rounded division. |
| F6 | Apply the minimum separation only to accepted samples while requiring all starts to be non-decreasing. |
| F7 | Require the actual post-observation `UnInit` `call_request/start/end` with an error-free `call_end`, not only the `session_end` boolean. |
| F8 | Validate the consecutive/verdict state machine for every sample and require `confirmedSamples` to equal the validated consecutive count. |
| F9 | Cross-check sample/end `deadlineQpc`, sample `restartReturnedQpc`, end `step`, end `endedQpc` against the last sample, and the confirmed sample's `terminal` flag. |
| F10 | Normalize every fixture to one JSON object per line (the probe's `Journal.Write` schema). |
| F11 | Remove `observation-error` from sample codes; extract `Test-HasProperty`, `Get-QpcMilliseconds` and `Test-WindowIdentity` helpers. |
| F12 | Record the C10 supersession here, in [PROJECT_STATE](../PROJECT_STATE.md) and in [DECISIONS](./DECISIONS.md) (D-047). |

### Fixtures and checks

`tools/win001/fixtures/journal/restart-stability-*.jsonl` now has `27` fixtures:
two positive controls (`frequency-rounding` at `1,193,182` Hz, and
`near-deadline-null` with an unresolved sample between accepted samples), a
negative fixture for each finding (`target-as-output`, `foreign-pid`,
`missing-counters`, `sample-deadline-mismatch`, `empty-tail`,
`watermark-regressed`, `sample-before-begin`, `sample-after-end`,
`rejection-inside`, `no-uninit-calls`, `three-pending`,
`forged-confirmed-count`, `verdict-mismatch`, `end-step-mismatch`,
`end-ended-early`), plus the original eight negatives and the
confirmed/unconfirmed positives. The confirmed and unconfirmed fixtures remain
accepted.

Build host: macOS ARM64, SDK `11.0.100`; managed checks executed on the .NET 11
runtime via `DOTNET_ROLL_FORWARD=Major` (not the recorded .NET 10 runtime). Results:
`dotnet build openls -c Release` clean (`0` warnings/errors); `probe` keeps its one
pre-existing CS8632 warning; `native-fg-probe` and `native-fg-probe-checks` build
clean; `218` probe checks (6 new F5/F6 controls); `290` journal-reader checks
(`0` failed); launcher `46/46`; S2 harness `36/36`; matrix reporting `126`;
overhead `17`; policy `4563`; combined `43`; delivery `1396`; controller `250`;
workload `117`; marker `37`; `27` scripts parsed; `9` `test_analyze.py` and `6`
present-summary Python cases. This is managed/source evidence only.

### Coupled clean-build correction

Packaging from a clean worktree exposed a latent S2 build defect: `openls/Program.cs`
and `ShadowPolicyHost.cs` use `OpenLs.Policy`/`PolicySettings` directly, but
`openls.csproj` referenced only the controller, and the controller's transitive
project reference is not a compile reference across the `net10.0`/`net10.0-windows`
boundary. A clean checkout (no cached `obj/project.assets.json`) failed with
CS0234. `openls.csproj` now references `OpenLs.Policy.csproj` directly. This is a
build-correctness fix only — policy was already a runtime dependency through the
controller — and no native, capture, telemetry, ABI or policy behavior changed.

### Packages

Built from a clean detached worktree at `2d87fb3` (`workingTreeDirty: false`) on
macOS ARM64 with SDK `11.0.100`. The complete package reuses the verified
`48a1913` tools and republishes `openls`, `native-fg-probe` and
`native-fg-probe-checks` (the base predates the S2 shadow integration, so its
`openls` binary has no shadow host; reusing it would have been stale).

- complete package: `370` manifest-listed files, 81.5 MiB uncompressed, ZIP
  `37,336,521` bytes, SHA-256
  `a583a0a8528c206d4e3e326973bf5ccbbd6dceccb35634a1cfd933b189e0fee9`
- incremental update against exact base package/source `48a1913`
  (`win001-toolkit-c10-48a1913-r2`): `72` included files (changed S2/C11 scripts,
  fixtures, configs, manifests and metadata), `655,595` bytes, SHA-256
  `9362b19f4b43bfbb3948e151adb4ed6d6197971d6e74e30bb37b8196f2b9246d`
- applying the update over the exact base reproduced all `370`
  complete-package manifest hashes with zero mismatches; `unzip -t` reports no
  errors; no `Lossless.dll`, PDB or raw `results/` path is packaged
- the incremental delta also carries the intervening S2 shadow-harness scripts,
  configs and fixtures (the base predates them), not C11 alone
- staged uniquely under the shared builds area as
  `win001-toolkit-c11-2d87fb3-r2/`, `win001-toolkit-c11-2d87fb3-r2.zip` and
  `win001-toolkit-update-c11-2d87fb3-r2.zip`; no other archive was overwritten.
  An earlier `-2d87fb3` (no suffix) staging was superseded within this task
  because its packaged validation metadata said 25 fixtures instead of 27; its
  directory could not be removed (the shared mount reported Resource busy) and is
  marked `SUPERSEDED-DO-NOT-USE.txt`
- package source commit `2d87fb3`; the documentation-only delivery commit does
  not change any packaged path, so the packaged tree is identical

**Successor (2026-12-04).** The producer label correction and corrected package
are recorded in
[C11F](#win-001-c11f-producer-stability-label-correction-2026-12-04). The
`2d87fb3-r2` package above is superseded for future runs.

### Limitations and next action

No Windows execution, `.NET` 10 runtime or Windows PowerShell 5.1 run occurred.
The 15 ms cadence, 250 ms deadline, timer granularity and callback timing are
unverified natively. The reader proves self-consistency, not that observations
happened; HWND/PID/class/root cannot exclude handle reuse; and a confirmed
observation says nothing about generated frames, adoption, capture continuity,
output FPS or latency. Next: the coordinator runs the journal-reader and probe
suites under Windows PowerShell 5.1 and the `.NET` 10 runtime, then a separately
authorized C11 WGC (and separately DXGI) run that records engine hash/version,
Windows build, GPU/driver, display configuration and workload.

## WIN-001-C11F producer stability-label correction (2026-12-04)

Owner: Copilot SDK agent, sole tracked writer, 2026-12-04. Starting commit
`b9c9b90` on `development`; implementation `a30eee5`. This is a dated correction
to C11, not a replacement of its evidence.

### Finding

The raw C11 restart journal at
`/Volumes/Main-Data/OpenLS/results/2d87fb3/20261204-145107-native-capabilities-wgc/probe-restart-r1.jsonl`
(SHA-256 `9c391d3e011f8dafbaba26a92a19b559b4f424370317ff477762ba81bd2eb4df`)
recorded samples 2-3 as `code:"stability-pending"` with
`foregroundKind:"valid"`. `RestartStabilityObservation.Evaluate` built the pending
step through `Wait("stability-pending", next)`, whose closure captured the raw
window kind; only the confirmed step used `guard.ForegroundKind`. The reader
requires `engine-output` for every accepted sample, so it reported samples 2-3 as
"not a valid engine-output foreground" and `StabilityResult:"invalid"`. The
restart rejection, `restart_start_rejected:foreground-not-target`, failure record,
`UnInit` cleanup and exit 3 were valid and remain unchanged.

### Correction and coverage

The pending branch now emits `guard.ForegroundKind` (`engine-output`). Unresolved
`waiting-null` and `waiting-invalid-nonzero` samples keep their raw labels, and
every target/engine/callback/timing/identity guard, the rejection and exit code 3
are unchanged. `RestartStabilityJournal` is the single serialization path shared by
`Program.cs`, `Journal.cs` and the checks; `Journal.Add` uses the same record
wrapper.

- `native-fg-probe-checks`: `224` checks (from `218`), including engine-output on
  all three accepted steps, engine-output after a rebuilt run, and raw
  null/invalid-nonzero labels on unresolved steps.
- `StabilitySerializationChecks.ps1`: `22` producer-to-reader checks. The checks
  executable classifies and serializes three samples through the real producer;
  the PowerShell check splices them into the complete restart fixture and runs
  `Get-ProbeJournalStats`. The pre-fix producer fails with `valid` on steps 1-2
  and reader result `invalid`; the corrected producer yields
  `confirmed-failed-trial`, `0` stability problems, `Completed=false`, exit 3 and
  retained cleanup.
- Read-only real-journal simulation: patching only the two pending labels in the
  untouched raw journal yielded `confirmed-failed-trial`, `0` stability problems,
  `Completed=false`, exit 3 and `UninitReturned=true`; the original restart,
  rejection and failure problems remained. No raw evidence file was edited.
- Existing C11 regressions: launcher `46/46`, journal reader `290/290`, matrix
  reporting `126/126`, overhead `17/17`; `29` scripts parsed.

Build host: macOS ARM64, SDK `11.0.100`, PowerShell `7.7.0`,
`DOTNET_ROLL_FORWARD=Major` (not the recorded `.NET` 10 runtime). `openls` builds
with 0 warnings/errors; `probe` keeps its one pre-existing CS8632 warning;
`native-fg-probe` and `native-fg-probe-checks` build clean from a clean detached
worktree. No Windows, `.NET` 10 runtime, Windows PowerShell 5.1, native engine,
display or security change occurred.

### Package identity

Built from clean detached worktree `a30eee5` (`workingTreeDirty:false`) by
reusing the verified `win001-toolkit-c11-2d87fb3-r2` tools and republishing only
`native-fg-probe` and `native-fg-probe-checks`.

- complete package: `376` manifest files, 81.6 MiB uncompressed, ZIP
  `37,373,991` bytes, SHA-256
  `e466db5125f12306677861f87aa89ba61cef598f7ac2776336df67ad94437e3f`
- incremental update over exact base `win001-toolkit-c11-2d87fb3-r2`: `23`
  update-manifest files (`22` changed/metadata plus `UPDATE.md`) and 25 ZIP
  entries including both update manifests, `386,717` bytes, SHA-256
  `22cfa0160e1da2c00b4d9e2cd2e1155d6618fe6961310531c8ef0ddbe21d11d8`
- staged uniquely as `win001-toolkit-c11f-a30eee5/`,
  `win001-toolkit-c11f-a30eee5.zip` and
  `win001-toolkit-update-c11f-a30eee5.zip`; no existing archive was overwritten
- applying the update over the exact base reproduced all `376` complete-package
  manifest hashes with zero mismatches; it also carries the intervening S2
  robustness scripts/fixtures because the `2d87fb3` base predates `f1f617c`; no
  `Lossless.dll`, PDB or raw `results/` path is packaged

### Limitations and next action

No Windows execution, `.NET` 10 runtime or Windows PowerShell 5.1 run occurred.
The `22` producer-to-reader checks and the `290` reader checks are managed/source
evidence; they do not prove the sample cadence, deadline, callback timing or
window identity on Windows. A confirmed observation still says nothing about
generated frames, settings adoption, capture continuity, output FPS or latency.
Next: the coordinator applies the update over the exact base package, runs
`Test-Environment.ps1` (including the new stability serialization check) and the
separately authorized C11 native run under Windows PowerShell 5.1 / `.NET` 10.

## Source layout

| Path | Role |
|---|---|
| [experiments/presentation-workload](../../experiments/presentation-workload/Program.cs) | Animated D3D11 flip-model workload: paced presents, configurable FPS/dips/pauses, QPC Present log, `steps.csv` markers, optional CPU/GPU pressure |
| [Timeline.cs](../../experiments/presentation-workload/Timeline.cs) | Workload config model/validation |
| [experiments/presentation-workload-checks](../../experiments/presentation-workload-checks/Program.cs) | Portable config checks (no graphics) |
| [experiments/shared/StepMarkerFile.cs](../../experiments/shared/StepMarkerFile.cs) | Shared live `steps.csv` reader: `FileShare.ReadWrite`, partial-tail handling, fail-closed marker validation |
| [experiments/shared/EvidenceLines.cs](../../experiments/shared/EvidenceLines.cs) | Shared read access to a consumer's own still-open CSV |
| [experiments/step-marker-checks](../../experiments/step-marker-checks/Program.cs) | Portable marker/reader regression checks for both consumers |
| [experiments/policy-observer](../../experiments/policy-observer/Program.cs) | Runs the reconciled policy against real ETW, **no native calls**; desired decisions only |
| [tools/win001/scripts](../../tools/win001/scripts/Common.ps1) | PowerShell 5.1 launchers and shared helpers |
| [tools/win001/configs](../../tools/win001/configs/session-baseline.json) | Session, drop/recovery, ladder, pressure-dip, long-run and native-session timelines |
| [tools/win001/fixtures](../../tools/win001/fixtures/journal/) | Sanitized probe JSONL/watchdog fixtures (real schema, synthetic identities) for the journal-reader regression |
| [tools/win001/python](../../tools/win001/python/present_summary.py) | Per-segment workload submission-pacing summary |
| [tools/win001/package.py](../../tools/win001/package.py) | Publish, assemble, provenance, SHA-256 manifest and ZIP |
| [tools/win001/package-docs](../../tools/win001/package-docs/START-HERE.md) | START-HERE / QUICK-START / RUNBOOK templates |

Operator documentation ships in the package. The source templates contain
`{{SOURCE_COMMIT}}`/`{{BUILT_AT}}` placeholders replaced at build time.

## Build and package

```sh
dotnet build openls -c Release
dotnet build experiments/presentation-workload -c Release
dotnet build experiments/policy-observer -c Release
dotnet run --project experiments/presentation-workload-checks -c Release
dotnet run --project experiments/step-marker-checks -c Release
dotnet run --project tests/telemetry-checks -c Release
dotnet run --project tests/policy-checks -c Release
dotnet run --project tests/integration-checks -c Release
python3 tools/win001/package.py --force --validation artifacts/win001-build-validation.json
```

The package publishes all operator tools, assertion runners, telemetry/policy
simulation utilities and the workload as **self-contained Windows x64** apps into a
shared `tools/` folder, plus scripts, configs, Python analysis and docs. It excludes
`Lossless.dll`, proprietary binaries, credentials and raw diagnostics, and writes
`PROVENANCE.json` plus a SHA-256 manifest.

Tradeoff: one shared self-contained runtime is ~80 MiB uncompressed (~35 MiB ZIP).
Publishing each app as its own self-contained single file would cost roughly ten
times the size. Framework-dependent output would be smallest but would require a
.NET 10 x64 runtime on the gaming PC. The shared self-contained folder is the
chosen default; document any deviation.

## Entry points

| Script | Purpose |
|---|---|
| `Test-Environment.ps1` | OS/build/arch, package manifest, x64 apphosts, D3D dependencies, engine discovery, ETW access, launcher and journal-reader regression checks, tool smoke tests, Python tests |
| `Test-Launcher.ps1` | Standalone `Invoke-ToolProcess` regression: arguments, quoting, stdout/stderr, exit codes, timeout and cleanup |
| `Test-JournalReader.ps1` | Standalone probe-journal/watchdog regression over the packaged fixtures: schema mapping, terminal records, truncation, dropped/duplicated/malformed and expectation mismatches |
| `Find-Engine.ps1` | Discovery and SHA-256/version identity; never copies or modifies the engine |
| `Start-Workload.ps1` | Launch/park the controlled workload and identify PID/HWND |
| `Test-NativeBaseline.ps1` | Unchanged-profile baseline; writes the settings-change gate |
| `Test-NativeCapabilities.ps1` | Independent baseline/no-op/target/multiplier/mode/FG off-on/multiplier-one/restart trials, WGC and DXGI separately |
| `Test-TelemetryBaseline.ps1` | Automatic-only and 20 ms baselines with expected provisional-mode checks |
| `Test-TelemetryLatency.ps1` | Flush 0/10/20/50/100 ms, optional 4/16/32/64 KB buffers, drop/recovery steps, response distributions |
| `Test-FpsDropRecovery.ps1` | Configurable drop/recovery plus short dip and complete pause, optional CPU/GPU pressure |
| `Test-PolicyObservation.ps1` | Desired policy decisions over real ETW; no settings submitted |
| `Test-Overhead.ps1` | Workload-only, collector and observer CPU/working-set/allocation measurements |
| `Invoke-ManagedChecks.ps1` | Assertion runners, workload checks and Python tests on the Windows host |
| `Collect-Results.ps1` | Path/hostname sanitization, binary exclusion, manifest and ZIP |
| `win001.ps1`, `First-Session.ps1` | Interactive menu and the four-step first session |

Every script creates `results/<timestamp>-<experiment>/`, writes `run.json` with the
package source commit, and keeps failed trials. A native baseline must pass before
settings-change trials; the toolkit enforces the gate unless explicitly skipped.

## Evidence boundaries

- The workload logs **submitted Present start QPC**. Windowed DWM composition can
  coalesce presents; this is pacing evidence, not displayed/synthetic frame proof.
- Native trials distinguish settings submission, observable adoption, presentation
  continuity and capture lifecycle. Only submission/completion is automated;
  adoption and continuity remain unclassified without content and external traces.
- `policy-observer` records **desired** decisions. It loads no engine and submits no
  settings. Actual engine behavior requires separate observation.
- Automatic-only (`--flush-ms 0`) is confirmed-only: the provisional view must be
  `AutomaticOnly`, never treated as fast telemetry.
- The 100 ms provisional tolerance and 1.25 s confirmed holdback stay independent.
- The toolkit does not measure input latency, native GPU cost, or a seamless
  bypass, and it does not enable Phase 4 actuation.

## Checks performed on the build host

macOS ARM64, .NET SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major` (not a reproduction
of SDK 10.0.404/runtime 10.0.15):

- `153` telemetry + `1396` delivery assertions pass.
- `4563` policy and `43` combined assertions pass.
- `54` probe configuration/scenario and `48` workload timeline/config assertions pass.
- Python: `9` `test_analyze.py` cases and `6` present-summary cases pass.
- Launcher regression: `30/30` checks pass on PowerShell 7.7; all 17 scripts parse.
- PSScriptAnalyzer 1.25.0 with the Windows PowerShell 5.1 syntax, command and type
  compatibility profiles reports no findings.
- All 13 published apphosts are PE32+ x86-64; package manifest verifies; ZIP
  integrity verifies; no `Lossless.dll`/PDB is included.

WIN-001-C2 reran the build-host checks after the workload/filter corrections:
`102` workload checks (54 new contract assertions), `37/37` launcher checks,
PowerShell 5.1 compatibility analysis with no findings, and a verified full package
plus 18-entry incremental update. See the C2 section above for package hashes.

WIN-001-C5 reran the suites on the same host: `37` new marker/reader checks, `153`
telemetry, `1396` delivery, `4563` policy, `43` combined, `102` workload, `99`
probe, `37/37` launcher checks, 17 scripts parsed, and `9` + `6` Python cases.
PSScriptAnalyzer was not installed on that host, so the C5 script edits
(`Test-Environment.ps1` tool list and `Invoke-ManagedChecks.ps1` required list) were
verified by parsing and the launcher regression only, not by a new analyzer run.

The C1 launchers did execute on Windows (exit 0, 30/30 checks at that revision).
That is actual Windows evidence for the launcher correction only. The C2 workload
and the updated scripts have not executed on Windows. D3D presentation, the
graphics smoke gate, ETW delivery, native ABI/trials, engine adoption, capture
continuity, GPU cost and input latency remain pending.

WIN-001-C5 adds `37` portable marker/reader checks; WIN-001-C6 adds `93` portable
journal/watchdog checks and raises the parsed-script count to `19`. WIN-001-C6
follow-up raises the launcher suite to `46/46`; WIN-001-C7 adds `126` matrix
reporting checks (`19` stubbed end-to-end assertions, six detected mutants) and
WIN-001-C8 adds `17` overhead checks, raising the parsed-script count to `24`.
WIN-001-C9 raises the probe suite to `147` (intent-aware restart classification)
and the journal suite to `155` (12 sanitized restart fixtures). Total build-host
managed checks are `153` telemetry, `1396` delivery, `4563` policy, `43`
combined, `102` workload, `147` probe, `37` marker/reader, `155`
journal/watchdog, `46/46` launcher, `126/126` matrix reporting, `17/17` overhead,
`9` `test_analyze.py` and `6` present-summary Python cases. These validate managed
read/validation semantics, not Windows share-mode enforcement, PowerShell 5.1
method binding or native runtime behavior.

## Package

Local build (ignored by Git). WIN-001-C1 rebuilds the package from implementation
commit `ca3ae2f` while reusing the 13 executables from the verified `427f0ab`
package byte-for-byte; the builder records both commits.

- script/docs source commit: `ca3ae2f` (retired `testing/win001-toolkit`, clean
  tree; content consolidated on `development`)
- binary source commit: `427f0ab`; `publishPerformed: false`
- folder: `artifacts/win001-toolkit/` (274 files, 79.8 MiB uncompressed)
- archive: `artifacts/win001-toolkit.zip` (36,912,025 bytes / 35.2 MiB,
  SHA-256 `e1c0ffa6277750fbcb8974d4d1a431fc4fc57a333ae195b1974b89221d4497fe`)
- script-only correction: `artifacts/win001-toolkit-scripts-correction.zip`
  (46,607 bytes, SHA-256
  `1e6a07b37b7316ea20371c97b0ff57a32776574046ac2a403920852e3a13fc1c`, 18 entries)
- manifest: `MANIFEST.sha256.json` (274 files, all hashes verified); provenance:
  `PROVENANCE.json` (source and binary identity separated); validation:
  `VALIDATION-BUILD-HOST.json`
- the pre-correction local package is preserved as
  `artifacts/win001-toolkit-427f0ab/` and `.zip` for comparison
- the C1 package is preserved as `artifacts/win001-toolkit-ca3ae2f/` and `.zip`
  for incremental-update comparison

WIN-001-C2 (implementation commit `907032a`) publishes a clean package:

- source commit: `907032a`; `workingTreeDirty: false`
- binaries: eleven tools reused byte-for-byte from `ca3ae2f`;
  `presentation-workload` and `presentation-workload-checks` republished from
  `907032a` (per-project map in `PROVENANCE.json` → `binarySourceCommits`)
- folder/archive: `artifacts/win001-toolkit/` (274 files, 79.9 MiB) and
  `artifacts/win001-toolkit.zip` (36,925,106 bytes, SHA-256
  `af0d73569515af6251bf9ac4d7823cc563fa5c8cdea883335404d9820b8f9034`)
- incremental update: `artifacts/win001-toolkit-update-907032a.zip`
  (18 entries, 258,559 bytes, SHA-256
  `7309a69f37a0a8ab939c29715a208d357cab3b812f261aa6f088c296a4d3f9cd`); contains
  no `results/` path and applying it preserves existing results
- `UPDATE-MANIFEST.sha256.json`/`.txt` list the update entries; the package-wide
  `MANIFEST.sha256.json` in the update validates after extraction

WIN-001-C3 (implementation `6aeb690`; package-label metadata `f27a717`; package
source `0dac301`) publishes a new complete package and an incremental update
against the exact C2 base `907032a`:

- source commit: `0dac30176fd19f51b7c07fe1d49ed06d86737450`; clean worktree;
  package branch label `win001-c3-package` (the commit is on `development`)
- binaries: eleven tools reused byte-for-byte from the C2 base;
  `native-fg-probe` and `native-fg-probe-checks` republished from `0dac301`
- folder/archive: `artifacts/win001-toolkit/` (274 files, 79.9 MiB) and
  `artifacts/win001-toolkit.zip` (36,943,228 bytes, SHA-256
  `147671f206b12607561595a7d3995216b3cf4ce6dba182df32dc67f9f4a5ac36`)
- incremental update: `artifacts/win001-toolkit-update-0dac301.zip` against base
  package `907032a` (18 entries, 285,424 bytes, SHA-256
  `9f307bdb2aacb27c119847ee69081977774730c2d509a84bb6ac1edb9f8efb43`); it
  contains the four changed scripts, two republished probe binaries, package
  docs, manifest/provenance/validation metadata and `UPDATE.md`, and no `results/`
  path
- verification: extracting the update over a copy of the C2 base reproduces every
  complete-package hash (0 differences); all 13 apphosts are PE32+ x86-64; no
  `Lossless.dll` or PDB is packaged

WIN-001-C6 (implementation/package source `d914cca`) publishes a new complete
package and an incremental update against the exact C5 base `c08e3cd`:

- source commit: `d914cca74199521ad7ce1b9bfab11489d24e3243`; built from a
  detached clean worktree (`workingTreeDirty: false`); all 14 tools republished
  from that commit
- folder/archive: `artifacts/win001-toolkit-d914cca/` (293 files, 80.2 MiB) and
  `artifacts/win001-toolkit-d914cca.zip` (37,067,650 bytes, SHA-256
  `ba0d89d9b580a181886805ac88c291083d24f81080f2592ca0e70e60c7daf2bc`)
- incremental update: `artifacts/win001-toolkit-update-d914cca.zip` against base
  package `c08e3cd` (55 included files, 1,402,140 bytes, SHA-256
  `561a7e41838d78b95db86394119595aa646525eed77b9c26e2a05b37bcddb658`); it
  contains the changed/new scripts, the 13 journal fixtures, package docs,
  manifest/provenance/validation metadata and `UPDATE.md`, and no `results/` path
- verification: all `293` manifest hashes verify; extracting the update over a
  copy of the C5 base reproduces every complete-package hash (0 missing, 0
  differences); no `Lossless.dll` or PDB is packaged; the packaged
  `Test-JournalReader.ps1` passes `93/93` from the package layout
- staged in the shared builds directory as `win001-toolkit-d914cca.zip` and
  `win001-toolkit-update-d914cca.zip` without overwriting an existing archive

WIN-001-C6 follow-up/C7/C8 (implementation/package source `598f3b9`) publishes a
new complete package and an incremental update against the exact C6 base
`d914cca`:

- source commit: `598f3b91ab319d5bfe53afb2ba139e36669b0fa0`; built from a
  detached clean worktree (`workingTreeDirty: false`); `publishPerformed: false`
  and all 14 Windows x64 tools reused byte-for-byte from `d914cca`
- folder/archive: `artifacts/win001-toolkit-598f3b9/` (`301` files, 80.3 MiB)
  and `artifacts/win001-toolkit-598f3b9.zip` (`37,091,409` bytes, SHA-256
  `49c033d9943f22fb1b271a06a65f9b42038efcc1ba474043d0b4bf66660f6b82`)
- incremental update: `artifacts/win001-toolkit-update-598f3b9.zip` against base
  package `d914cca` (`19` changed files, `89,370` bytes, SHA-256
  `2f4af77b961cf35405c5c9834b51b7605c8170278d2d64e3893eda112ea6eba6`); it
  contains the changed launchers, new helper/check/fixture scripts, package docs,
  manifest/provenance/validation metadata and `UPDATE.md`, and no `results/` path
- verification: all `301` manifest hashes verify; extracting the update over a
  copy of the `d914cca` base reproduces every complete-package hash (0 missing, 0
  differences); no `Lossless.dll` or PDB is packaged
- staged in the shared builds directory as `win001-toolkit-598f3b9.zip` and
  `win001-toolkit-update-598f3b9.zip` without overwriting an existing archive

The archive/folder names are local delivery artifacts; do not commit compiled
binaries or private results. Exact delivery commit/package metadata are recorded in
[PROGRESS_ARCHIVE](../history/PROGRESS_ARCHIVE.md).

## PHASE4-S2 physical shadow harness (2026-12-04)

Task start: `development` at `bae5563` (sole tracked writer); implementation
`5766a8e`, delivery record `76a01c5`. Acceptance correction content commit
`0982f66` from `21d9cef`. This delivery adds an independently reviewable
PowerShell 5.1 physical harness for the self-contained `4a920f7` application
package. It is a source deliverable only: Windows execution is the
coordinator/operator gate, and no native adoption, capture continuity, output-FPS
or input-latency result is claimed here.

Operator-reported Windows conditions for the self-contained package (not rerun by
this build-host task): standalone `--help` and `--probe` passed, the probe reported
`11` exports, the core initialized on a Radeon RX 6700 XT, and DWM reported
`~480 Hz`. These are operator-reported conditions, not source-verified runtime
results from this task. The 480 Hz virtual display is intentional VibeShine
transfer and must be preserved.

Deliverables:

- `tools/win001/scripts/Test-ShadowPolicy.ps1` — physical harness with ordered
  terminal acceptance, an activation-request decision anchor, an interruption
  gate and a workload-live manual stop.
- `tools/win001/scripts/ShadowHarnessCommon.ps1` — pure shadow-log parser,
  ordered evidence/stop gates, explicit-argument builder, `--fps-line` parser and
  package-identity checks.
- `tools/win001/scripts/Test-ShadowHarness.ps1` — deterministic parser, fixture,
  manifest/provenance and parser-syntax checks; no Windows or native execution.
- `tools/win001/fixtures/shadow-policy/` — exact-format synthetic stdout fixtures
  including wrong-target, wrong-decision-target, claimed-adoption,
  claimed-submission, legacy-enabled, missing-legacy-marker, missing-activation,
  truncated, startup-failure, evaluation-failure, missing-manual-stop,
  pre-activation-stop, stale-epoch-stop, post-stop-Running, incorrect-policy and
  early-generation cases.
- `tools/win001/configs/shadow-stable-45.json`, `shadow-stable-60.json` and
  `shadow-drop-recovery.json` — 60/55/84 s scenarios ending in a marked hold
  segment so the workload stays alive through the bounded manual stop.

Explicit invocation fixed by the harness:
`--dll <engine> --capture wgc --no-auto-fg --fg-shadow --fg-target 60
--fg-threshold 25 --fg-band 5 --fps-line 1000`. The three scenarios are stable 45
FPS, stable 60 FPS and 60 -> 20 -> 60 FPS drop/recovery. Every startup, activation,
terminal, manual-stop, scenario and cleanup stage has a bounded deadline. The
harness does not pass `--fg-dwell`; the 20 s dwell is the app default.

Evidence gate per run: package source `4a920f7` and all `197` manifest-covered
files match; the workload foreground HWND and owner PID match; the startup
policy-only, submission-disabled and legacy-AutoFrameGen-disabled markers are
present; the activation callback HWND belongs to the workload PID; ordered
post-activation Running decisions target the same HWND and reach the scenario
terminal (stable45 `Generating/Generating` at `requestedOutputFps=60.0` after
20 s; stable60 `Bypassed/NativeSufficient` with `none`; drop/recovery baseline
`NativeSufficient`, `BelowNativeFloor`/`ProvisionalProtection`, recovered
`NativeSufficient`); and, by default, a new `status=0` callback plus a
changed-epoch `Stopped/UserStopped` decision with no later Running decision or
activation callback. Intermediate averaging/throttle/precedence reasons are
allowed. The manual stop uses the existing hotkey path, synthetically injected
only while the controlled workload is foreground; the workload and app must stay
alive through the stop evidence. `--fps-line` supplies contextual present-rate
readings (at least five post-activation, workload PID; stable scenarios within
±10% native). The shadow observer submits no settings and applies no profile;
results record `adoption=Unknown`, `nativeSubmission=NotAttempted`,
`nativeCapability=unknown` and `outputFpsInference=NotAttempted`, and keep
`schedule`, `policyAcceptance` and `measurementEvidence` separate.

Package identity on the staged self-contained folder: `MANIFEST.sha256.json`
covers `197` files with `197` matches; manifest SHA-256
`ceffc3df23490e7ea91be5709ca8d236be7005754d56b547d6eed56355a55418`;
provenance SHA-256
`ab2e12f0d19758a23a81ecbbe1235a154b3d4b65d375651356a19b327e6e5704`.
The published app ZIP SHA-256
`12d29382818a149d4898dab134c3d6d558a3dd2afdce8b847308cb0f71bd3b76` is recorded
but is verified only when `-PackageArchive` is supplied. Harness checks:
`Passed: 36; failed: 0` on the build host using PowerShell 7. These are build-host
checks, not Windows runtime evidence.

The 480 Hz virtual display is intentional VibeShine transfer and must be preserved;
the harness never changes display mode, resolution, refresh or virtual-display
configuration. Graceful process shutdown is attempted only for a distinct owned
main window. Because the app is launched hidden so it cannot steal target focus,
the harness normally records forced termination after manual stop as cleanup
instead of claiming a clean shutdown. Keep every run directory, including
failures. Standalone stage: `artifacts/phase4-s2-selfcontained/harness/` (277
manifest files; sidecar SHA-256
`db0eee669dc5022ae35e6b24cfc9a3c753a5a32d4798c521b6552b4c1b59e995`). Archive
`phase4-s2-shadow-harness-0982f66.zip` SHA-256
`b1baf4e8edf4700f8a42d435cc0e13a26ae9a1a7e770df5cc22822c8b5aa7af5` is staged
uniquely in the shared builds area as `phase4-s2-shadow-harness-0982f66.zip`;
the 277-file manifest and sidecar and the deterministic checks were re-verified
from the staged copy. The earlier `7a1522a` and intermediate `f80e8fa` staging
are superseded. The empty `phase4-s2-shadow-harness-7a1522a` directory from that
staging could not be removed because the mount reported `Resource busy`; it
contains only `INCOMPLETE-DO-NOT-USE.txt`. Next owner:
coordinator/operator on Windows PowerShell 5.1.

### PHASE4-S2 harness robustness correction (2026-12-04)

Task start `ebdbfa6`, implementation `f1f617c` (sole tracked writer). The
independently reviewed patch SHA-256
`16bcf6a54283efcc27f54181c653186260f7d5a8ab67bf60d1d96489f3b51b9e` applies cleanly
to the pinned base and changes only `ShadowHarnessCommon.ps1`,
`Test-ShadowPolicy.ps1`, `Test-ShadowHarness.ps1`, the new
`Test-ShadowHarnessRobustness.ps1` and four negative fixtures. It does not change
`Common.ps1` behavior, the C11 toolkit, the `4a920f7` application package, capture,
display or production code.

Corrections: `$pid` → `$ownerPid` (read-only `$PID` collision); one monotonic
`Stopwatch` scenario deadline with per-phase `min(phase, remaining)` budgets and
fail-closed exhaustion; ownership retained on a holder before readiness/identity
waits; app and workload cleanup attempted independently with retained failures and
a guaranteed `incomplete`/`ok=false` result; asynchronous redirected-stream drains
with a bounded kill; terminal persistence monitored across the whole hold (latest
workload-targeted Running decision still terminal, no contradiction); and
`--fps-line` evidence gated on `Running/Valid/Valid`, present values and workload
PID plus process-name attribution (`n/a`/`Stopped`/`Stale`/`TraceFailure`/foreign
process is a failed measurement, never zero FPS).

Checks: `Test-ShadowHarness.ps1` `42/42`, `Test-ShadowHarnessRobustness.ps1`
`39/39` (build host macOS ARM64, PowerShell 7.7.0, from worktree and staged
archive). C11 regressions: launcher `46/46`, journal reader `290/290`, matrix
reporting `126/126`, overhead `17/17`. PowerShell 5.1 compatibility is reviewed
and statically asserted, not executed.

Operator-reported Windows evidence (reported, not rerun here): pre-correction
`0982f66` harness deterministic suite `36/36` on Windows PowerShell 5.1; C11
`Test-Environment.ps1` `494` checks; strict WGC baseline passed. The operator
approved `RemoteSigned`; the runbook and README use plain `-File` invocation with
no per-process `Bypass` example and do not change execution policy.

Stage: `artifacts/phase4-s2-selfcontained/harness-f1f617c/` (282 manifest files,
sidecar `79e3976634a755cffaa50d808089dd427d61a6096f160b6bc76ca664746b0440`;
`PROVENANCE.json`/`STAGE-PROVENANCE.json` `bafdaa47…`). Archive
`phase4-s2-shadow-harness-f1f617c.zip` SHA-256
`61ba3b165944659352d249ae091a73ee3134a990eb44f1be11e4614462d2c192`, staged uniquely
in the shared builds area (harness folder
`/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-f1f617c/harness/` plus
the archive and `.sha256.txt` sidecar at the builds root); its
282-file manifest/sidecar verify and both suites pass from the staged copy. The
app `tools/` binaries and configs are byte-identical to the `0982f66` stage. No
Windows execution of the corrected bytes occurred. Next owner: coordinator/operator
runs both suites under Windows PowerShell 5.1, then the physical harness.

### PHASE4-S2 PowerShell 5.1 correction (2026-12-04)

Task start `9fb4f44`, integration `d30df9e` on `development` (authorized sole tracked writer S2). The
reviewed correction was supplied as qualification release
`phase4-s2-ps51-qualification-4a920f7-24514f8f-r1`: patch SHA-256
`5dc6ec9d7824424711e7df7345f4faa0c14092bdff6a709c7e1f079cefd5fa41`, tested
correction archive `phase4-s2-ps51-correction-f1f617c-5dc6ec9d7824.zip` SHA-256
`24514f8f7a86972651c027ebb00f1901395446ae352e1001467c1af39d21d891`, and outer
qualification archive SHA-256
`36879a940fa8f751550d1962d809b924c33cfa22376bd4191074895e258f5279` (299 verified
manifest files). The patch applied cleanly at `9fb4f44` and changed only two
tracked paths; the integrated bytes match the tested bytes:

| Script | SHA-256 |
|---|---|
| `tools/win001/scripts/ShadowHarnessCommon.ps1` | `2c5255356b27265979428a0a860c7eea3875f99309c0bfe4c9e89f283a5bc096` |
| `tools/win001/scripts/Test-ShadowHarnessRobustness.ps1` | `f51d6a0ca5ed797cc91e22b44c0371561538eb7f79c87c928a1220c3c0930af0` |

`Test-ShadowPolicy.ps1` (`6287491c…`), `Common.ps1` (`bf0f353c…`),
`Test-ShadowHarness.ps1` (`e9c5479c…`), the scenarios/fixtures, the `4a920f7`
application package and the C11 packages are unchanged. The correction replaces
the three-argument `Join-Path` Windows PowerShell 5.1 cannot bind with a nested
two-argument call; separates a launched `taskkill /T /F` request (`Forced`) from
confirmed exit; retains `taskkill` exit status, nonzero exit, timeout, second
unconfirmed wait and undrained streams as errors after a successful fallback;
fixes the null-process error array; and propagates returned termination errors and
unconfirmed exits through independent cleanup into failed-result persistence. A
cosmetic duplicate `owned process exit unconfirmed` message is possible; failure
classification is unchanged.

Checks: build host (macOS ARM64, PowerShell 7.7.0) `42/42` harness, `39/39`
robustness, 16 correction checks and the parser/two-argument-`Join-Path` review;
C11 launcher `46/46`, journal reader `290/290`, matrix reporting `126/126`,
overhead `17/17`. The coordinator-verified **reported** Windows PowerShell 5.1
results for these bytes are `42/42` and `39/39` (`81/81`), exit 0, process
`20840`; this integration did not execute Windows. The physical
`Test-ShadowPolicy.ps1` scenario remains unexecuted, so app launch, engine load,
ETW, hotkey injection, shutdown, adoption, capture continuity and latency remain
unverified. Next owner: coordinator/operator runs the physical scenarios under
Windows PowerShell 5.1.

### PHASE4-S2 physical stable-45 evidence correction (2026-12-05)

Task start `0f0ef23`, implementation `af3d3bc`, authorized sole tracked writer S2.
The preserved stable-45 physical run
`/Volumes/Main-Data/OpenLS/results/4a920f7/20261205-024630-phase4-s2-shadow-stable45-r1`
ended `ok=false` with schedule, ordered shadow policy sequence, manual stop and
cleanup all passing. Two independent conditions failed: the activation callback
HWND owner PID was recorded as `0` although the callback HWND equalled the
workload HWND, and six of 24 `--fps-line` readings were `Running/Warmup/Warmup`.

Root causes: the evaluation block re-resolved `GetWindowThreadProcessId` after the
workload cleanup in `finally` had closed the window (verification after teardown),
and the measurement gate required every attributed reading to be
`Running/Valid/Valid` instead of allowing a bounded telemetry warm-up prefix.

Correction: capture the HWND→PID identity at the live callback observation, bind
it to the receipt (index/HWND/raw/timestamp) and validate only that receipt;
not-live, dead-window, zero-PID, mismatched and unbound receipts fail closed, and
no post-teardown lookup remains. Allow a bounded contiguous
`Running/Warmup/Warmup` prefix before the first valid sample (default 10 readings
and 20 s) and reject any post-readiness loss, never-valid run or overrun. The
allowance never suppresses identity or PID/process attribution.
`Test-ShadowPolicy.ps1` exposes `-InitialWarmupReadings` and
`-InitialWarmupSeconds`.

| Script (`af3d3bc`) | SHA-256 |
|---|---|
| `scripts/ShadowHarnessCommon.ps1` | `dfc129d136a142a54947d213da3277255f3711d144d8bba6dcd31573d94a39f2` |
| `scripts/Test-ShadowPolicy.ps1` | `570c23e834ef6852bc355ea8a596b4062be42ddf16480721dfc494a411f7474b` |
| `scripts/Test-ShadowHarnessRobustness.ps1` | `bb7e0e98d427eee799ef4ed5991e6e55e31ae91edaae12d37605ede377f0965f` |

Checks: build host (macOS ARM64, PowerShell 7.7.0) `42/42` harness and `51/51`
robustness (up from `39`); C11 launcher `46/46`, journal reader `290/290`, matrix
reporting `126/126`, overhead `17/17`. Analysis-only replay of the preserved raw
log through the corrected evaluator classified the six initial warm-up readings as
bounded (`6.471 s`) and the following 18 as healthy (native 45, output 100..120).
The preserved result remains `ok=false`; the replay is not a rerun and does not
establish live identity for that run.

Stage `artifacts/phase4-s2-selfcontained/harness-af3d3bc/` (285 manifest files,
sidecar `a965043a187c02fa604f208de7289a541a4621095381b564cf428041aa8c85ef`);
archive `phase4-s2-shadow-harness-af3d3bc.zip` SHA-256
`30babb6156869416b7a89830ddd5dfe8b31016e7cda18e09b4821c893b11bd1e`, staged
uniquely at
`/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-af3d3bc/harness/` plus
the archive and sidecar at the builds root; both suites pass and all 285 manifest
entries verify from the shared staged copy. The `4a920f7` application package,
`Common.ps1`, `Test-ShadowHarness.ps1`, the tools and the C11 packages are
unchanged. No Windows execution of these bytes occurred; PowerShell 5.1, engine,
ETW, hotkey, capture and shutdown behavior remain the coordinator/operator gate.

### PHASE4-S2 physical retest evidence and five-finding harness correction (2026-12-05)

Task start/synchronized base `d630bfe`; implementation
`ce39b5551d069d119208313117e5d0f78bfdf7a8` (teardown regression
`f9ad47495da326164674a8e5962aa36d99ccc0cd`). The preserved retest
`/Volumes/Main-Data/OpenLS/results/4a920f7/20261205-030849-phase4-s2-shadow-stable45-r1`
remains `ok=false`; so does the earlier `20261205-024630` run. Neither is
rewritten or reclassified.

The retest activation receipt is correct (`HWND 4259988`, `PID 17280`,
`CapturedLive=true`, `WindowAlive=true`, matching the workload), but all `35/35`
post-activation `--fps-line` samples report
`EventLoss/EventLoss/EventLoss`; there is no `Running/Valid/Valid` sample and no
Running decision. Preserved hashes: `result.json` `b60894bb…`, `shadow.stdout.txt`
`6a08973f…`. The old receipt schema did not record owner creation identity,
so live identity for that run cannot be retroactively established.

ETW cause investigation (source/logs only; no production telemetry edit):
`openls/EtwFps.cs` latches `TelemetryHealth.EventLoss` fail-closed when the 20 ms
`ControlTrace(QUERY)` reports nonzero `EventsLost`, `LogBuffersLost` or
`RealTimeBuffersLost`, or when the bounded queue/history reports loss. The
preserved artifacts do not record which counter fired or its value, so the exact
cause is **not established**. Queue overflow is less likely (8192-event queue,
10 ms drain, ~165 presents/s); source-derived but unverified candidates are
session-level loss under verbose DXGI collection on the 480 Hz virtual-display
host, the provider-enable to `ProcessTrace` startup interval, fixed 64 KiB/8..64
buffers, and host ETW/CPU contention. The same app package and host summary were
healthy in the earlier run, so neither the harness scripts nor the app bytes
explain this loss.

Five reviewed P2 harness findings fixed: `HealthyCount >= 5` sufficiency;
live nonempty process-name capture and attribution over the whole interval;
owner liveness/creation identity and complete receipt binding; bounded cadence,
initial silence and tail freshness against an explicit pre-stop endpoint; and
mandatory monotonic warm-up timing (`00:00:00.000` valid, midnight rollover
reconciled, missing/backwards evidence rejected). Added ten new fixtures and
twenty robustness checks, including a post-stop teardown exclusion case;
`-MaximumSampleGapSeconds` (default 3, valid 0.001-30) is the only new option.

| Item (`f9ad474`) | Value |
|---|---|
| `scripts/ShadowHarnessCommon.ps1` | `b12bb0b32b73c40db1733d72227303921dd7c003ec3dbbab1fd8461012e34e78` |
| `scripts/Test-ShadowPolicy.ps1` | `55ae5ebfddd6df8b9573cedcc9c1c81c595d73c5287da79f22fae67ac727569d` |
| `scripts/Test-ShadowHarness.ps1` | `75ef07e03d930bf330e8a1030bb04a6fba2bf475f7ebec116dd84496f4330163` |
| `scripts/Test-ShadowHarnessRobustness.ps1` | `fcd09b6dfbfc259c8f598696f76aa639ee8d55248b4538520a51c3efe23f42f5` |
| Stage | `harness-f9ad474/`, 319 manifest files, manifest SHA-256 `918b596d11fd139b1a9b82e20af7b3107901a1f788f0df7ea0ff91c346f3bc46` |
| Archive | `phase4-s2-shadow-harness-f9ad474.zip`, SHA-256 `b3da5cfd2e29e3568a1268a25a243b5f953a8f147b412ceb415bd0476d141c81` |

Checks (build host macOS ARM64, PowerShell 7.7.0): harness `42/42`, robustness
`71/71` (up from `51`), all 29 scripts parse; C11 launcher `46/46`, journal
`290/290`, matrix `126/126`, overhead `17/17`. The stage is also copied to
`/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-f9ad474/harness/` plus
the archive and sidecar at the builds root; all 319 manifest entries and the
archive hash verify, and both suites pass from that shared copy. The
coordinator/operator also ran these byte-identical scripts under Windows
PowerShell 5.1 and reported `42/42` and `71/71`; that verifies the deterministic
suites only. No physical scenario, engine/ETW/hotkey/capture run or native grant
occurred. The physical `Test-ShadowPolicy.ps1` scenario remains the
coordinator/operator gate.

## Remaining limitations

- The corrected C2 workload and graphics smoke have not executed on Windows. The
  last Windows workload attempt failed at `GetBuffer(1)` before collection. D3D
  presentation, ETW delivery, native ABI/trials and engine-scoped capability
  results after correction are still unavailable.
- The C1 launcher success remains the only Windows evidence for the PowerShell
  pipeline; the C2 alias/Steam/unittest changes are build-host verified only.
- WIN-001-C6 follow-up's baseline/noop/target schedules pass on Windows PowerShell
  5.1, but native settings adoption, visible content and capture continuity remain
  unverified. WIN-001-C7 has not run on Windows PowerShell 5.1 and no real Windows
  matrix has been executed.
- The C8 overhead run is diagnostic. Its CPU/working-set values are not engine
  GPU cost, presentation cost, input latency or a production overhead budget.
- The workload requires D3D11/DXGI and `d3dcompiler_47.dll`; it is windowed and
  uses `Present(0,0)`, so display refresh/VRR and DWM can affect observed cadence.
- The observer's desired response includes telemetry delivery, window coverage and
  evaluation cadence; it is not native actuation latency.
- The PHASE4-S2 physical shadow harness scenario has not executed on Windows. Its
  parser, fixtures and package identity are verified; callback timing,
  synthetic-hotkey delivery, foreground stability, live identity capture and
  shutdown behavior remain operator-gated. The pre-correction `0982f66` suite
  reported `36/36` on Windows PowerShell 5.1; the integrated PS5.1 correction
  (`2c525535…`/`f51d6a0c…`) was coordinator-verified reported as `42/42` and
  `39/39` (`81/81`), exit 0, process `20840`. The identity/warm-up correction
  (`af3d3bc`) is build-host `42/42` and `51/51` only, and the review correction
  (`f9ad474`) was reported under Windows PowerShell 5.1 as `42/42` and `71/71`
  with build-host reruns of the same counts. Both preserved stable-45
  physical runs remain `ok=false`; the later retest failed with `35/35`
  `EventLoss` readings and no Running decision, and its ETW cause is inferred
  rather than established. The physical `Test-ShadowPolicy.ps1` scenario is still
  pending, so none of these deterministic results verify runtime behavior.
- Sanitization is best-effort; the operator must review results before transfer.
