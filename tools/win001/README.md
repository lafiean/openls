# WIN-001 toolkit source

Maintainer and review entry point for the Windows testing package. Operator
instructions ship inside the package (`package-docs/START-HERE.md`), not here.

## Contents

| Path | Purpose |
|---|---|
| `scripts/` | PowerShell 5.1-compatible launchers (environment, workload, native, telemetry, policy, overhead, results) |
| `scripts/Test-ShadowPolicy.ps1` | Bounded physical harness for the self-contained `4a920f7` shadow-only app |
| `scripts/ShadowHarnessCommon.ps1` | Pure shadow-log parser, evidence gate, argument builder and package-identity checks |
| `scripts/Test-ShadowHarness.ps1` | Deterministic parser/fixture/package checks; no Windows or native execution |
| `fixtures/journal/` | Sanitized probe JSONL/watchdog fixtures (real schema, synthetic identities) for the journal-reader regression |
| `fixtures/telemetry-matrix/` | C5-shaped and edge-case response artifacts plus the reporting exit-status harness for the telemetry matrix reporting regression |
| `fixtures/shadow-policy/` | Synthetic shadow stdout fixtures for the PHASE4-S2 parser/evidence regression |
| `configs/` | Controlled workload timelines |
| `python/` | Workload present-summary utility and tests |
| `package-docs/` | START-HERE / QUICK-START / RUNBOOK templates rendered into the package |
| `package.py` | Cross-platform package builder (publish + copy + provenance + manifest + ZIP) |
| `../../experiments/presentation-workload/` | Controlled DXGI workload source (`D3DContract.cs` holds verified contract/vtable constants) |
| `../../experiments/policy-observer/` | Observational policy dry-run source |
| `../../experiments/presentation-workload-checks/` | Portable timeline/config and D3D contract checks |
| `../../experiments/shared/` and `../../experiments/step-marker-checks/` | Shared live-marker/CSV readers and their portable regression checks |

## Build the package

The build host does not need Windows; the publish target is Windows x64. Output
(`artifacts/`) and `tools/win001/results/` are ignored by Git.

```sh
python3 tools/win001/package.py --force
# optional provenance of the validation actually performed on this host:
python3 tools/win001/package.py --force --validation artifacts/win001-build-validation.json
```

For a binary + script update that preserves an existing installation's results:

```sh
python3 tools/win001/package.py --force \
  --base-package artifacts/win001-toolkit-ca3ae2f \
  --update-zip artifacts/win001-toolkit-update.zip \
  --validation artifacts/win001-build-validation.json
```

`--update-zip` compares the new package manifest with `--base-package` and writes
only new/changed files plus `MANIFEST.*`, `PROVENANCE.json`,
`VALIDATION-BUILD-HOST.json`, `UPDATE.md` and `UPDATE-MANIFEST.*`. It refuses to
include `results/`. A scripts-only correction that reuses verified binaries remains
available:

```sh
python3 tools/win001/package.py --reuse-tools artifacts/win001-toolkit \
  --output artifacts/win001-toolkit-win001c1 --force \
  --correction-zip artifacts/win001-toolkit-scripts-correction.zip
```

`--reuse-tools` copies the existing `tools/` folder and records its
`binarySourceCommit`; it refuses a package without `PROVENANCE.json`. The
correction ZIP contains all PowerShell scripts, its own manifest and a
`CORRECTION.md` apply procedure; it never contains or deletes `results/`.

The package is self-contained: all 14 tools plus the .NET runtime share one
`tools/` folder (~80 MiB uncompressed, ~35 MiB ZIP). Single-file packaging was
rejected because one self-contained runtime per executable would multiply the
download by roughly ten. There is no .NET runtime requirement on the gaming PC.

## Script design rules

- Windows PowerShell 5.1 compatible (no PS7-only syntax).
- Captured tools run through `Invoke-ToolProcess`: an owned `System.Diagnostics.Process`,
  separate stdout/stderr files, an explicit exit code, and a bounded timeout.
- Never pass an empty `-ArgumentList`; omit the parameter instead.
- Quote arguments with Windows `CommandLineToArgvW` rules (spaces, quotes, trailing
  backslashes, empty arguments).
- Launch only owned processes and stop only those PIDs (and their owned children).
- Refuse to overwrite evidence; one uniquely named directory per run.
- Require a successful native baseline before settings-change trials.
- Never modify the installed engine, engine files, system graphics settings or
  security configuration.
- Keep "desired policy decision" separate from "actual engine behavior".
- Preserve failed/interrupted/unavailable trials.
- Treat a probe journal as valid only when it ends with `session_end` followed by
  `journal_end`, reports `droppedRecords: 0`, has no failure/cleanup/cancelled
  record, and its session engine hash/trial/policy/HWND/PID match the run.
  `Get-ProbeJournalStats` is total (problems are data, not exceptions); see
  `Test-JournalReader.ps1` and `fixtures/journal/`.
- A `restart_stability_*` sequence is diagnostic evidence only. It must retain
  the original `restart_start_rejected`, failure record, exit 3 and `UnInit`,
  contain three ordered same-identity samples at or above the minimum separation
  inside the immutable 250 ms deadline, and report no drop or overlap. The
  journal reader reports a confirmed sequence as `confirmed-failed-trial`, never
  as a completed trial.

## PHASE4-S2 shadow-only harness

`Test-ShadowPolicy.ps1` validates the self-contained `4a920f7` application package
in shadow-only mode. It always passes an explicit engine path, `--capture wgc`,
`--no-auto-fg`, `--fg-shadow`, `--fg-target 60`, `--fg-threshold 25`,
`--fg-band 5` and `--fps-line 1000`. The three bounded scenarios are stable 45
FPS, stable 60 FPS and a 60 -> 20 -> 60 FPS drop/recovery. Each config ends in a
marked hold segment so the workload stays alive through the bounded manual stop;
the hold is not a decision window and the harness never waits for workload exit
before stopping.

Each scenario verifies the workload foreground HWND and owner PID, the startup
policy-only/submission-disabled/legacy-disabled markers, the activation callback
HWND/PID, ordered post-activation Running decisions targeting that HWND with no
workload-targeted Paused/Stopped interruption before the stop request, the
scenario-specific terminal evidence, and (unless `-SkipManualStop`) a new
`status=0` callback plus a changed-epoch `Stopped/UserStopped` decision with no
later Running decision. Evidence indices must follow the activation or stop
request, so a pre-activation callback or an old-epoch line cannot satisfy a gate.
The manual stop is the existing hotkey path, sent synthetically only while the
controlled workload is foreground. The harness never changes display mode,
resolution or refresh.

Terminal expectations use the application's default 20s dwell (the harness does
not pass `--fg-dwell`): stable45 requires a `Generating/Generating` request of
`requestedOutputFps=60.0` after at least 20s, stable60 requires
`Bypassed/NativeSufficient` with `none`, and drop/recovery requires baseline
`NativeSufficient`, a `BelowNativeFloor` or `ProvisionalProtection` drop, then
recovered `NativeSufficient`. Intermediate reasons are allowed; a transient
hypothetical 60.0 request is not a 1.33x multiplier claim, adoption, output FPS or
input-latency proof.

The package gate hashes the complete `MANIFEST.sha256.json` (197 covered files for
the staged package), requires source commit `4a920f7`, and records the published
ZIP SHA-256 only when `-PackageArchive` is supplied. Output FPS and native adoption
are never inferred: results record `adoption=Unknown`,
`nativeSubmission=NotAttempted` and `outputFpsInference=NotAttempted`, and keep
`schedule` separate from `policyAcceptance`.

Graceful process shutdown is attempted only when the owned app has a distinct
main window. The console app is launched hidden so it cannot steal the target
foreground; without such a window the harness records forced termination after
manual stop instead of claiming a clean shutdown.

Run the deterministic checks first (they need no Windows host):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-ShadowHarness.ps1
```

Require `Passed: 36; failed: 0`. Then, on the Windows host:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-ShadowPolicy.ps1 `
  -AppDirectory 'D:\OpenLS\phase4-s2-selfcontained\package\app' `
  -EnginePath 'D:\SteamLibrary\steamapps\common\Lossless Scaling\Lossless.dll' `
  -Capture wgc -Scenario all
```

If the ZIP is available, add `-PackageArchive 'D:\OpenLS\phase4-s2-selfcontained.zip'`.
Keep every run directory, including failures. A passing schedule and observed
hypothetical decision sequence are not native settings adoption, capture
continuity, output FPS or input-latency evidence.

## Windows-pending validation

The package is built and its managed/Python checks run on macOS. The corrected
WIN-001-C1 launchers executed successfully on the physical Windows host (exit 0,
30/30 checks at that time). WIN-001-C2 then found the controlled workload failing
before collection: `IDXGISwapChain.GetBuffer(1)` returned
`DXGI_ERROR_INVALID_CALL`. The D3D11 FLIP_DISCARD contract permits render-target
access only to buffer 0, and the context vtable indices were also wrong. C2 switches
to a single buffer-0 view re-bound after every Present, corrects the verified vtable
slots, adds adapter/feature-level/swap-chain diagnostics, and adds the standalone
`--graphics-smoke` mode. The portable workload checks now include 54 contract
assertions; the launcher regression is 37 checks. Windows execution of the corrected
build and graphics smoke, ETW delivery, native ABI/trials, adoption, capture
continuity and GPU cost remain pending. The PHASE4-S2 shadow harness is also
build-host verified only; its Windows foreground/callback/manual-stop schedule
remains operator-gated. See `docs/reference/WIN001_TOOLKIT.md` for the recorded
evidence boundaries.
