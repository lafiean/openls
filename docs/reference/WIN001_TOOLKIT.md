# WIN-001 Windows testing toolkit

**Metadata** — Scope: transferable Windows test workload, launchers, native and
telemetry runbook packaging. Status: toolkit prepared; Windows execution pending.
Load: WIN-001 / Windows acceptance / packaging tasks. Verified: starting commit
`d70a5aa` (INT-002 head), branch `testing/win001-toolkit`. Related:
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
| `Test-Environment.ps1` | OS/build/arch, package manifest, x64 apphosts, D3D dependencies, engine discovery, ETW access, tool smoke tests, Python tests |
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
- All 15 PowerShell scripts parse (PowerShell 7.7 parser; 5.1 compatibility is
  by construction, not executed here).
- All 13 published apphosts are PE32+ x86-64; package manifest verifies; ZIP
  integrity verifies; no `Lossless.dll`/PDB is included.

None of this is Windows runtime evidence. D3D presentation, ETW delivery, native
ABI/trials, engine adoption, capture continuity, GPU cost, input latency and the
scripts' actual Windows execution remain pending.

## Package

Local build (ignored by Git):

- delivery commit: `d78c20d` (branch `testing/win001-toolkit`, clean tree)
- folder: `artifacts/win001-toolkit/` (272 files, 79.8 MiB uncompressed)
- archive: `artifacts/win001-toolkit.zip` (36,903,202 bytes / 35.2 MiB,
  SHA-256 `ad021e227c62b3192795757c3e898565251c783241cea6f845fd38da835f90a7`)
- manifest: `MANIFEST.sha256.json`; provenance: `PROVENANCE.json`

The archive/folder name is a local delivery artifact; do not commit compiled
binaries or private results. Exact delivery commit/package metadata are recorded in
[PROGRESS_ARCHIVE](../history/PROGRESS_ARCHIVE.md).

## Remaining limitations

- Windows execution and engine-scoped capability results are not yet available.
- The workload requires D3D11/DXGI and `d3dcompiler_47.dll`; it is windowed and
  uses `Present(0,0)`, so display refresh/VRR and DWM can affect observed cadence.
- The observer's desired response includes telemetry delivery, window coverage and
  evaluation cadence; it is not native actuation latency.
- Sanitization is best-effort; the operator must review results before transfer.
