# WIN-001 quick start

Run from the extracted package root in Windows PowerShell 5.1 or PowerShell 7.

```powershell
$PS = 'powershell.exe'
$Bypass = @('-NoProfile','-ExecutionPolicy','Bypass','-File')

# 1. Verify the environment, package and PowerShell launcher
& $PS @Bypass .\scripts\Test-Environment.ps1
# optional focused launcher regression and graphics smoke:
# & $PS @Bypass .\scripts\Test-Launcher.ps1
# & $PS @Bypass .\scripts\Test-Environment.ps1 -RunGraphicsSmoke

# 1b. Standalone graphics initialization and rendering smoke test
#     (no ETW, no Lossless.dll, no controller). Require GRAPHICS_SMOKE=PASS.
.\tools\presentation-workload.exe --graphics-smoke --seconds 3

# 2. Record the installed engine identity
& $PS @Bypass .\scripts\Find-Engine.ps1
#    If discovery fails:
# & $PS @Bypass .\scripts\Find-Engine.ps1 -EnginePath 'D:\...\Lossless Scaling\Lossless.dll'

# 3. Telemetry baseline: automatic-only + 20 ms explicit flush, one repetition
& $PS @Bypass .\scripts\Test-TelemetryBaseline.ps1 -Repeat 1

# 4. Native unchanged-profile baseline, WGC then DXGI (separate conditions)
& $PS @Bypass .\scripts\Test-NativeBaseline.ps1 -Capture wgc
& $PS @Bypass .\scripts\Test-NativeBaseline.ps1 -Capture dxgi
```

Rules:

- Keep the workload window visible and foreground during native probes. Do not
  click the console. The default strict focus policy accepts only the exact target;
  a bounded 250 ms post-activation settlement tolerates only a transient null Win32
  foreground while the target/callback/engine identity stays valid, and a sustained
  null still fails. Review `focus`/`focus_settlement` records before retrying with
  `-FocusPolicy engine-output`.
- A failed baseline blocks settings-change trials for the same capture API, engine
  hash and focus policy.
- No script modifies the engine, system graphics settings or security settings.
- Results go to `results\<timestamp>-<experiment>\`. Keep failures.

Next, after reviewing the baseline evidence:

```powershell
& $PS @Bypass .\scripts\Test-NativeCapabilities.ps1 -Capture both -Repeat 1 -FocusPolicy strict
# After reviewing the focus evidence, the opt-in policy may be used:
# & $PS @Bypass .\scripts\Test-NativeCapabilities.ps1 -Capture both -Repeat 1 -FocusPolicy engine-output
& $PS @Bypass .\scripts\Test-TelemetryLatency.ps1 -Repetitions 5
& $PS @Bypass .\scripts\Test-FpsDropRecovery.ps1 -Repetitions 3
& $PS @Bypass .\scripts\Test-Overhead.ps1
& $PS @Bypass .\scripts\Test-PolicyObservation.ps1 -Repetitions 3
& $PS @Bypass .\scripts\Invoke-ManagedChecks.ps1
& $PS @Bypass .\scripts\Collect-Results.ps1
```

Menu form:

```powershell
& $PS @Bypass .\scripts\win001.ps1
```

Replacing an earlier package:

- **Incremental update ZIP (preferred):** extract it over an existing package root.
  It contains only changed files plus updated manifest/provenance metadata and never
  includes or deletes `results\`. Run `Test-Launcher.ps1`, then
  `Test-Environment.ps1 -RunGraphicsSmoke`, then the graphics smoke command above.
- **Clean installation:** extract the complete new ZIP to a new folder, copy the old
  `results\` folder into it, then run the same checks.

A scripts-only correction ZIP, when supplied, replaces `scripts\` only and never
touches results. See [START-HERE.md](./START-HERE.md).
