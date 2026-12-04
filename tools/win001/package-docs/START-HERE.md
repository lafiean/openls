# START HERE — WIN-001 Windows testing toolkit

This package validates the **unmerged** INT-002 integration branch on a real Windows
machine: native frame-generation capabilities, trace-based FPS telemetry, delivery
timing, and the reconciled managed policy in observational (no-actuation) mode.

It is **not** a production build and does **not** prove that Windows validation has
already succeeded. Every result still needs review.

Source commit: `{{SOURCE_COMMIT}}`  
Package built: `{{BUILT_AT}}`

---

## What you need

- Native Windows 10 build 19041 or newer, **x64** (not a VM unless graphics/ABI
  behavior is separately validated).
- A working D3D11 graphics desktop and current GPU driver.
- The legitimately installed Lossless Scaling engine (`Lossless.dll`). Keep it
  externally installed; the toolkit never copies or modifies it.
- An elevated PowerShell **or** membership in *Performance Log Users* for ETW
  collection. Native probe trials do not need ETW.
- Optional: Python 3.9+ for offline present/trace summaries. The packaged tools
  are self-contained; no .NET runtime installation is required.

Close other instances of Lossless Scaling and `openls` before native probes.
Keep one display configuration and record its refresh rate.

## Safety rules

- No script changes the installed engine, engine files, system graphics settings,
  or security configuration. Do not do that manually either.
- Scripts launch and stop only the processes they own. Do not run two probes or two
  collectors against the same target at the same time.
- During a native probe keep the workload window foreground. Do not click the
  console or another window. The default strict focus policy accepts only the exact
  target; a bounded post-activation settlement (250 ms) tolerates only a transient
  null Win32 foreground while the target, callback and engine identity stay valid,
  and a sustained null still fails. If the engine focuses its own output window the
  probe aborts and writes structured `focus`/`focus_settlement` records. Review
  those records before retrying with `-FocusPolicy engine-output`.
- Do not run a settings-change trial until a native baseline passes for the same
  capture API, engine hash and focus policy.
- Results may contain machine paths and are private until you run the sanitizer.

## Folder map

```
START-HERE.md            this file
QUICK-START.md           minimal copy/paste session
RUNBOOK.md               full procedures, evidence rules and limitations
tools\                   self-contained Windows x64 executables + shared runtime
scripts\                 PowerShell launchers (use these)
fixtures\journal\        probe-journal fixtures for the journal-reader checks
configs\                 controlled workload timelines
python\                  offline analysis utilities and their tests
results\                 private evidence; one directory per run
MANIFEST.sha256.json     SHA-256 for every packaged file
PROVENANCE.json          source commit, build host and tool inventory
```

## Unblock scripts (per invocation, no machine-wide change)

Run PowerShell from the extracted package root and use a per-process bypass:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-Environment.ps1
```

If your organisation forbids that, run `Unblock-File .\scripts\*.ps1` in this folder
after reviewing the scripts. Do not change machine-wide security policy for this.

## First session — four steps only

Do **not** run every experiment at once. The first session is:

### 1. Environment and dependency verification

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-Environment.ps1
```

This checks the Windows build, x64 executables, package manifest, D3D dependencies,
engine discovery, ETW access, the workload configuration, and the PowerShell
launcher contract. Fix every `FAIL` before continuing. Warnings are recorded but do
not block.

The launcher section runs 37 focused checks (no arguments, multiple/space/quote
arguments, stdout/stderr capture, zero/nonzero exit codes, timeout and cleanup, the
Microsoft Store Python-alias filter, Steam path composition, and Python unittest
progress on stderr). To run it alone:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-Launcher.ps1
```

A journal-reader section follows the launcher section. It parses the packaged probe
fixtures and must show `Passed: 93  Failed: 0`. It proves the capability launcher's
journal/schema handling for success, failure, truncation, dropped/duplicated/malformed
records and identity mismatches; it does not exercise the engine. To run it alone:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-JournalReader.ps1
```

### 1b. Graphics initialization and rendering smoke test

Run this before any telemetry or native baseline. It needs no ETW, no
`Lossless.dll` and no controller:

```powershell
.\tools\presentation-workload.exe --graphics-smoke --seconds 3
```

Require `GRAPHICS_SMOKE=PASS`. On failure it prints `GRAPHICS_SMOKE=FAIL` followed
by the failing operation, HRESULT name/code, selected adapter, feature level,
requested and actual swap-chain descriptors and window details. Keep that output.
`Test-Environment.ps1 -RunGraphicsSmoke` also runs this check.

### 2. Engine identity

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Find-Engine.ps1
```

If discovery fails, pass the path explicitly:

```powershell
... -File .\scripts\Find-Engine.ps1 -EnginePath 'D:\SteamLibrary\steamapps\common\Lossless Scaling\Lossless.dll'
```

The report records SHA-256, file/product version and size. The probe verifies
exports at runtime; listing a capability objective does not establish support.

### 3. One controlled workload and one telemetry baseline

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-TelemetryBaseline.ps1 -Repeat 1
```

This launches the animated DXGI workload, records **automatic-only** (`--flush-ms 0`,
confirmed-only) and **20 ms explicit-flush** conditions, and verifies:
collection health, a stable confirmed rate near 60 FPS, and that automatic-only
reports provisional data as unavailable (`AutomaticOnly`) rather than fast.

### 4. One native capability baseline (WGC and DXGI separately)

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-NativeBaseline.ps1 -Capture wgc
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-NativeBaseline.ps1 -Capture dxgi
```

Each run launches the workload, focuses it, runs the unchanged-profile baseline with
the probe watchdog, and checks that the workload actually submitted the planned pace.
If the baseline fails, stop: settings-change trials are not valid. If it aborts in
the focus guard, inspect the `focus` record in `probe.jsonl`. Only after confirming
that the foreground window is the engine-host output window retry the same baseline:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-NativeBaseline.ps1 -Capture wgc -FocusPolicy engine-output
```

Or run all four automatically:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\First-Session.ps1
```

## Replacing an earlier toolkit without losing results

**Incremental update (preferred).** Extract the update ZIP over the existing
package root. It contains only changed files plus updated manifest/provenance
metadata, and it never includes or deletes `results\`.

1. Close every running script, probe, collector and workload.
2. Back up the package folder (or at least `scripts\` and `tools\`).
3. Extract the update ZIP into the package root.
4. Keep every run directory under `results\`, including failed and interrupted
   trials. The update does not touch them.
5. Run `.\scripts\Test-Launcher.ps1`, then
   `.\scripts\Test-Environment.ps1 -RunGraphicsSmoke`, then
   `.\tools\presentation-workload.exe --graphics-smoke --seconds 3` and require
   `GRAPHICS_SMOKE=PASS` before further work.

**Clean installation.** Extract the complete new ZIP into a new folder, copy the
old `results\` folder into it, then run the same three checks. Keep the old folder
until the new environment check passes.

A scripts-only correction ZIP, when supplied, replaces `scripts\` only and never
touches results. It does not give the older package a clean package-wide manifest;
use the full or incremental update package when package-wide integrity matters.

## What to send back

1. Run the sanitizer:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Collect-Results.ps1
```

2. Review `results\win001-sanitized-*.zip` before transferring. It replaces engine
   and profile paths with placeholders and excludes binaries; engine hashes remain.
3. Report the archive path, Windows build, GPU/driver, display refresh/VRR state,
   engine SHA-256/version, capture API, workload configuration, and anything that
   failed or looked ambiguous.

Keep failed, interrupted, unavailable and ambiguous trials. They are evidence.

## If something fails

- Read the run's `*.stderr.txt`, `probe.jsonl.watchdog.jsonl`, and
  `environment-summary.json`.
- Ensure the workload window is visible and focused, the engine is installed, and
  no other Lossless Scaling/openls instance is running.
- ETW permission errors: reopen PowerShell elevated or join *Performance Log Users*.
- Do not "fix" a failed trial by lowering a documented tolerance or deleting it.

## Recommended sequence after the first session

1. `Test-NativeCapabilities.ps1` (one repetition, WGC + DXGI).
2. `Test-TelemetryLatency.ps1` (flush matrix, then buffer matrix).
3. `Test-FpsDropRecovery.ps1` under idle, CPU pressure and GPU pressure.
4. `Test-Overhead.ps1` and `Test-PolicyObservation.ps1`.
5. `Invoke-ManagedChecks.ps1` on the Windows host.
6. Sanitize and return results.

Read [RUNBOOK.md](./RUNBOOK.md) before the matrix runs. Short version:
[QUICK-START.md](./QUICK-START.md).

## What this package cannot establish by itself

- Native settings adoption or capture-resource preservation.
- A guarantee of `<100 ms` event delivery, the 1.25 s holdback, or 2 s freshness.
- Input latency. Output/native FPS are present-rate estimates, not latency.
- Production policy wiring: no controller actuation is enabled or tested.
- Windows validation success before the operator runs it and the evidence is reviewed.
