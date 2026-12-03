# WIN-001 Windows testing toolkit

**Metadata** — Scope: transferable Windows test workload, launchers, native and
telemetry runbook packaging. Status: toolkit prepared; initial Windows environment
attempt recorded; WIN-001-C1 launcher correction delivered; corrected scripts have
not yet run on Windows. Load: WIN-001 / Windows acceptance / packaging tasks.
Verified: starting commit `d2fbf54` (WIN-001 toolkit head on the now-retired
`testing/win001-toolkit`), consolidated on `development` at `d61db95`. Related:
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
simulation. It covers environment verification only. The corrected scripts had not
executed on Windows when this record and package were produced.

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
`--correction-zip` for binary-preserving refreshes.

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

## Source layout

| Path | Role |
|---|---|
| [experiments/presentation-workload](../../experiments/presentation-workload/Program.cs) | Animated D3D11 flip-model workload: paced presents, configurable FPS/dips/pauses, QPC Present log, `steps.csv` markers, optional CPU/GPU pressure |
| [Timeline.cs](../../experiments/presentation-workload/Timeline.cs) | Workload config model/validation |
| [experiments/presentation-workload-checks](../../experiments/presentation-workload-checks/Program.cs) | Portable config checks (no graphics) |
| [experiments/policy-observer](../../experiments/policy-observer/Program.cs) | Runs the reconciled policy against real ETW, **no native calls**; desired decisions only |
| [tools/win001/scripts](../../tools/win001/scripts/Common.ps1) | PowerShell 5.1 launchers and shared helpers |
| [tools/win001/configs](../../tools/win001/configs/session-baseline.json) | Session, drop/recovery, ladder, pressure-dip, long-run and native-session timelines |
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
| `Test-Environment.ps1` | OS/build/arch, package manifest, x64 apphosts, D3D dependencies, engine discovery, ETW access, launcher regression checks, tool smoke tests, Python tests |
| `Test-Launcher.ps1` | Standalone `Invoke-ToolProcess` regression: arguments, quoting, stdout/stderr, exit codes, timeout and cleanup |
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

None of this is Windows runtime evidence for the corrected scripts. The separate
initial Windows environment attempt above is actual Windows evidence, but it ran
the pre-correction launchers. D3D presentation, ETW delivery, native ABI/trials,
engine adoption, capture continuity, GPU cost, input latency and the corrected
scripts' Windows execution remain pending.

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

The archive/folder name is a local delivery artifact; do not commit compiled
binaries or private results. Exact delivery commit/package metadata are recorded in
[PROGRESS_ARCHIVE](../history/PROGRESS_ARCHIVE.md).

## Remaining limitations

- The pre-correction toolkit's initial Windows environment attempt is recorded;
  the corrected launchers have not yet run on Windows. D3D presentation, ETW
  delivery, native ABI/trials and engine-scoped capability results are still
  unavailable.
- The workload requires D3D11/DXGI and `d3dcompiler_47.dll`; it is windowed and
  uses `Present(0,0)`, so display refresh/VRR and DWM can affect observed cadence.
- The observer's desired response includes telemetry delivery, window coverage and
  evaluation cadence; it is not native actuation latency.
- Sanitization is best-effort; the operator must review results before transfer.
