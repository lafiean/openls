# Validation and Windows acceptance

**Metadata** — Scope: managed checks, Windows runbooks, evidence/budget rules.
Status: current; Windows gates pending. Load: test/release tasks. Related:
[PHASE1](../reference/PHASE1.md),
[reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md),
[probe runbook](../../experiments/native-fg-probe/README.md),
[TELEMETRY](./TELEMETRY.md), [POLICY](./POLICY.md).

## Evidence rules

| Label | Establishes |
|---|---|
| Source-verified | Code/contract at the cited commit; not native execution |
| Reported managed result | Committed handoff records a build/check; not rerun here |
| Simulation | Deterministic clock/event model; not Windows scheduling/ETW/GPU |
| Native runtime evidence | Engine version/hash + Windows/GPU/workload conditions + observations |
| Historical report | Original README/comments or earlier handoff |
| Proposed | Needs separate authorization and acceptance evidence |

Never mark a feature or test complete without evidence. Record checks not run and
why. macOS results, Windows x64 packaging, and throughput benchmarks do not prove
Windows delivery latency, GPU performance, settings adoption, capture continuity,
or input latency. Higher output FPS is not lower input latency.

## Managed checks

Run on the branch containing each project, from the repository root. Assertion
runners use exit codes; they are not `dotnet test` projects. Check every command.

```sh
dotnet --info
dotnet build openls -c Release
dotnet build probe -c Release
dotnet build experiments/native-fg-probe -c Release
dotnet run --project experiments/native-fg-probe-checks -c Release
python -m unittest discover -s experiments/native-fg-probe -p test_analyze.py

# Phase 2 / age fix / low-latency / Phase 3 descendants:
dotnet run --project tests/telemetry-checks -c Release
dotnet run --project tests/first-fault-checks -c Release
dotnet run --project experiments/telemetry-perf -c Release
dotnet build experiments/telemetry-latency -c Release   # integration/low-latency
dotnet run --project experiments/step-marker-checks -c Release

# Integration branch (INT-002): policy, combined and simulated timing
dotnet run --project tests/policy-checks -c Release
dotnet run --project tests/integration-checks -c Release
dotnet run --project experiments/policy-simulation -c Release
```

If only a newer runtime is installed, prefix check runs with
`DOTNET_ROLL_FORWARD=Major`. That uses a different runtime than the recorded
10.0.15 and is not a reproduction.

Recorded counts (branch-specific, not additive): Phase 1 `54` config/scenario +
`9` Python; WIN-001-C3 extends the probe to `77` configuration/scenario and
focus/ownership/status checks; WIN-001-C4 adds `22` settlement transition/deadline
cases for `99` probe checks; Phase 2 `126`; age fix `150`; low-latency `150` +
`1358`; Phase 3 `4449` policy + `153` telemetry. INT-001 reproduced `150` telemetry + `1358`
delivery on the retired `integration/telemetry-controller` (content now on
`development`) and built/published the frontend,
probe, telemetry-latency and telemetry-perf projects. INT-002 merged Phase 3 onto
that branch and reconciled the contracts: `153` telemetry, `1370` delivery
(three R-6 assertions plus R-7 drain/clock-fault regressions), `4532` policy and
`34` combined checks pass. The independent review follow-up adds the automatic-only
diagnostic contract, policy/validity-horizon compatibility and recovery-anchor
regressions: `153` telemetry, `1396` delivery, `4563` policy and `43` combined; the
frontend, probe, policy/integration checks, telemetry-latency, telemetry-perf and
simulation build; Windows x64 publish succeeds. The combined project and the simulation are new INT-002 artifacts. The opt-in
first-fault diagnostics integration (`9880fe6`) adds `148` production-linked
`tests/first-fault-checks` assertions; at that commit the existing suites remain
`153` telemetry, `1396` delivery, `250` controller, `43` combined and `4563`
policy, and the Windows-target cross-build is clean. These are managed
deterministic checks, not Windows ETW/GPU/native evidence. The WIN-001
toolkit added `48` workload timeline/config assertions; WIN-001-C2 adds `54`
DXGI/D3D contract assertions for `102` total, and `6` Python present-summary
cases (`9` `test_analyze.py` cases still pass); these are packaging/managed checks,
not Windows evidence. WIN-001-C5 adds `37` portable shared-marker checks; the
same source is compiled into `telemetry-latency` and `policy-observer`, so the
checks cover both consumers' marker contracts (recording-window bounds and
positive unbounded QPC) and the concurrent writer/reader path. The
reconciliation review's trial-merge counts remain historical evidence. Reproduce with SDK 10.0.404/runtime 10.0.15 where possible; later hosts
used SDK 11.0.100 with roll-forward and are not a reproduction. Offline builds
need cached reference packs; cross-publish needs the Windows x64 apphost pack.

Packaging (not execution):

```sh
dotnet publish openls -c Release -r win-x64 --self-contained false -o openls/bin/win-x64
dotnet publish experiments/native-fg-probe -c Release -r win-x64 --self-contained false -o experiments/native-fg-probe/bin/win-x64
dotnet publish experiments/telemetry-latency -c Release -r win-x64 --self-contained false -o experiments/telemetry-latency/bin/win-x64
```

### WIN-001 toolkit (C4 settlement diagnostic; C3 probe ran on Windows; C2 graphics smoke and C1 launchers verified on Windows; C5 marker sharing corrected)

[WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md) packages a controlled DXGI
workload, native/telemetry/policy launchers and a self-contained Windows x64 tool
folder. Build and validate on the development host:

```sh
dotnet build experiments/presentation-workload -c Release
dotnet build experiments/policy-observer -c Release
dotnet run --project experiments/presentation-workload-checks -c Release
dotnet run --project experiments/step-marker-checks -c Release
python3 -m unittest discover -s tools/win001/python -p "test_*.py"
python3 tools/win001/package.py --force --validation artifacts/win001-build-validation.json
```

The C2 workload checks are `102` assertions: `48` timeline/config plus `54`
DXGI/D3D contract regressions (descriptor validation, writable-buffer rule,
HRESULT/feature-level names, struct layout and verified vtable slots). WIN-001-C3
adds `23` deterministic native-probe focus/ownership/status checks; WIN-001-C4 adds
`22` post-activation settlement transition/deadline cases, for `99` probe checks
total. The launcher regression is `37` checks: it passed on Windows with the
`Get-PythonCommand` patch and on the macOS build host, and includes the WindowsApps
Python alias filter, Steam path composition and unittest-stderr handling. The C3
`Ensure-NativeHelpers` source-compilation patch was verified on Windows by the
operator. PowerShell 5.1 compatibility analysis reports no findings. Before any
Windows experiment, run the standalone graphics gate:

```powershell
.\tools\presentation-workload.exe --graphics-smoke --seconds 3
```

Require `GRAPHICS_SMOKE=PASS`; it initializes D3D11/DXGI and renders paced frames
without ETW, the engine or evidence files. The corrected strategy binds one
buffer-0 render-target view after every Present because FLIP_DISCARD exposes only
buffer 0 for read/write.

The package excludes `Lossless.dll`, PDBs and credentials and writes
`PROVENANCE.json` plus `MANIFEST.sha256.json`. `Test-Environment.ps1` verifies the
manifest and x64 apphosts on Windows; `-RunGraphicsSmoke` adds the graphics gate.
All scripts create uniquely named results directories, refuse to overwrite
evidence, stop only owned PIDs, require a passing native baseline before
settings-change trials, and never modify the engine, system graphics settings or
security configuration. `package.py --base-package <prior> --update-zip <out>`
writes an incremental update with only changed files and no `results/` tree. The
C1 launchers passed on Windows, and the C2 graphics smoke later passed there
(D3D11 `FLIP_DISCARD`, 180 frames/3 s, 60 FPS). The C3 probe and the new
`-FocusPolicy` launcher wiring ran on Windows in the `0dac301` package; the strict
WGC baseline produced a precise null-foreground record and failed closed, and the
two local PowerShell patches were separately verified there by the operator. The
C2 native baseline reached an active callback and then failed the fail-closed
foreground guard; C3 instruments that predicate and offers an opt-in
`-FocusPolicy engine-output` path; C4 adds a bounded post-activation settlement
diagnostic for the transient null Win32 foreground. The C4 package `f2a2d72`
later ran on Windows and the settlement diagnostic failed closed on a null
foreground; a passing settlement case is not established.
Settings-change trials remain blocked until a baseline passes for the same policy.
WIN-001-C5 corrects the Windows sharing violation that made every completed
telemetry-matrix analysis exit `2` in the C3 package: the shared
`experiments/shared/StepMarkerFile.cs` opens the workload's live `steps.csv` with
`FileShare.ReadWrite`, ignores a partially written trailing record and retains
fail-closed marker validation; `EvidenceLines.cs` does the same for each consumer's
own flushed CSV. `37` portable checks cover missing/malformed/partial data, the two
consumer bounds and a concurrent writer/reader; Windows share-mode enforcement is
only observable on Windows.
WIN-001-C6 corrects the native capability launcher's journal analysis after the C4
package aborted on a valid journal: `Get-ProbeJournalStats` reads
`data.FileVersion`, requires `session -> session_end -> journal_end` with no
dropped/duplicate/malformed records, cross-checks engine hash/trial/policy/HWND/PID,
and never throws; `Get-WatchdogStats` validates the sidecar and probe/watchdog exit
agreement. `93` portable fixtures checks (`Test-JournalReader.ps1`, also run by
`Test-Environment.ps1`) cover the real schema, success, failure, truncation,
dropped/duplicated records, unterminated calls, malformed/empty journals and
expectation mismatches. These are parsing/policy checks; Windows PowerShell 5.1
method binding and native results remain unverified.
WIN-001-C6 follow-up fixes the baseline launcher's uninitialized `$watchdogPath`
and adds a static AST regression that requires a preceding assignment for each
`Get-WatchdogStats` argument in both native launchers (`46/46` launcher checks).
The coordinator's Windows PowerShell 5.1 runs with that fix passed the strict WGC
baseline and the noop/target capability schedules; they do not verify adoption or
visible content.
WIN-001-C7 integrates the reviewed telemetry matrix reporting helper, fixtures and
fail-closed response policy (D-043): `126/126` portable reporting checks,
`19/19` stubbed end-to-end assertions and six detected mutants on macOS PowerShell
7.7.0. It has not run on Windows PowerShell 5.1, and no real Windows matrix has
been executed.
WIN-001-C8 integrates the overhead liveness/duration/summary validation (D-044):
`17/17` checks on macOS and the coordinator's Windows PowerShell 5.1 run. The
reported physical 45 s + 45 s run exited 0 (workload `15.32%` of one core,
telemetry `16.28%` / `46.5 MiB`, observer `1.08%` / `39.8 MiB`); this is
diagnostic overhead, not a production budget.

WIN-001-C11F corrects the C11 producer label for accepted pending
restart-stability samples: the pending branch now serializes
`guard.ForegroundKind` (`engine-output`) instead of the raw `valid` window kind,
while unresolved samples keep raw `null`/`invalid-nonzero` labels and every
identity/callback/timing guard, the original rejection and exit 3 are unchanged.
The probe checks grow from `218` to `224`, including all-three-step label
assertions and raw unresolved labels. The new
`StabilitySerializationChecks.ps1` (`22/22`) runs the real checks executable,
serializes three classifier records through the shared producer path, splices
them into the complete restart fixture and requires `Get-ProbeJournalStats` to
report `confirmed-failed-trial` with zero stability problems. The pre-fix producer
fails that regression (steps 1-2 `valid`, reader `invalid`); the corrected
producer passes. Existing C11 regressions remain launcher `46/46`, journal
`290/290`, matrix `126/126` and overhead `17/17`; `29` scripts parse. These are
macOS/PowerShell 7.7 managed results under `DOTNET_ROLL_FORWARD=Major`. The
untouched raw `2d87fb3` restart journal, when only its two pending labels are
patched in a read-only simulation, yields `confirmed-failed-trial` with zero
stability problems while retaining the rejected restart, failure and exit 3. Raw
evidence was not modified. Windows PowerShell 5.1, `.NET` 10 runtime and native
behavior remain unverified.

PHASE4-S2-HARNESS adds a physical shadow-mode launcher and `36/36` deterministic
parser/fixture/manifest/provenance checks on the build host (content correction
`0982f66`). It fixes the explicit `--dll`, `--capture wgc`, `--no-auto-fg`,
`--fg-shadow`, `--fg-target 60`, `--fg-threshold 25`, `--fg-band 5` and
`--fps-line 1000` invocation, and gates the self-contained `4a920f7` package at
`197/197` manifest files plus workload foreground/PID, startup markers and
activation-callback identity. Acceptance requires ordered post-activation
decisions and scenario terminals (stable45 `Generating/Generating` at 60.0 after
the 20 s default dwell; stable60 `Bypassed/NativeSufficient`; drop/recovery
baseline/protective/recovered order), a workload-live manual stop with a new
callback and changed-epoch `Stopped/UserStopped` decision, and no later Running
evidence. `--fps-line` readings are contextual, not output-FPS acceptance. At that
delivery it had not run on Windows; the later preserved physical stable-45 runs
below executed and failed. Foreground stability, callback timing,
synthetic-hotkey delivery, manual stop and shutdown remain operator-gated. A
passing schedule and observed hypothetical decisions are not adoption, output-FPS
or input-latency evidence.

PHASE4-S2-HARNESS-ROBUSTNESS (`f1f617c` from `ebdbfa6`) corrects the harness
findings without touching `Common.ps1`, C11 or the `4a920f7` application: a
monotonic scenario deadline with per-phase budgets, ownership retained before
readiness/identity waits, independently protected cleanup with guaranteed
`incomplete`/`ok=false` persistence, asynchronous bounded stream drains, monitored
terminal persistence and telemetry-health/attribution-gated `--fps-line` evidence.
`Test-ShadowHarness.ps1` `42/42` and the new `Test-ShadowHarnessRobustness.ps1`
`39/39` pass on the build host (macOS ARM64, PowerShell 7.7.0), and C11 launcher
`46/46`, journal `290/290`, matrix `126/126` and overhead `17/17` still pass.
The PS5.1 correction integration (PHASE4-S2-PS51, start `9fb4f44`, integration
`d30df9e`) applies the tested patch unchanged (`ShadowHarnessCommon.ps1` `2c525535…`,
`Test-ShadowHarnessRobustness.ps1` `f51d6a0c…`; patch `5dc6ec9d…`; qualification
archive `36879a94…`). The coordinator reported both deterministic suites passing
under Windows PowerShell 5.1 (`42/42` and `39/39`, `81/81`, exit 0, process
`20840`); that is reported, not rerun here. Build-host reruns after integration
pass `42/42`, `39/39`, the 16 correction checks and the parser review, and the
C11 regressions above still pass. The physical `Test-ShadowPolicy.ps1` scenario
remains the coordinator/operator gate and has not executed, so Windows runtime,
ETW/hotkey, adoption, capture continuity and latency remain unverified. The
corrected identities and the coordinator/operator gate are recorded in
[PROJECT_STATE](../PROJECT_STATE.md#recent-verified-results-2026-12-05-and-2026-12-06).
PHASE4-S2-PHYSICAL (`af3d3bc` from `0f0ef23`) and PHASE4-S2-HARNESS-REVIEW
(`ce39b55` from `d630bfe`, teardown regression `f9ad474`) preserve both failed
physical stable-45 runs unchanged.
The `20261205-030849` retest had a correct live activation receipt but `35/35`
post-activation `--fps-line` samples reporting
`EventLoss/EventLoss/EventLoss`, no `Running/Valid/Valid` sample and no Running
decision. Source inspection shows the app latches `EventLoss` fail-closed on
nonzero ETW session counters (`EventsLost`/`LogBuffersLost`/`RealTimeBuffersLost`)
or internal queue/history loss; the preserved artifacts do not record which
counter fired or its value, so the cause remains inferred. No production
telemetry was modified. The five reviewed P2 harness findings are fixed:
five-healthy-sample sufficiency (warm-up never counts), live nonempty
process-name capture and full-interval attribution, owner liveness/creation
identity plus complete post-boundary receipt binding, bounded cadence/initial
silence/tail freshness against a pre-stop acceptance endpoint, and monotonic
warm-up timing that rejects missing, zero-ambiguous or backwards evidence.
Deterministic results: harness `42/42`, robustness `71/71` (up from `51`), all 29
scripts parse, C11 launcher `46/46`, journal `290/290`, matrix `126/126`, overhead
`17/17`. Stage `harness-f9ad474` (319 manifest files, manifest
`918b596d…`) and archive `phase4-s2-shadow-harness-f9ad474.zip` (`b3da5cfd…`)
verify; the physical scenario remains the coordinator/operator gate and neither
historical failure is reclassified. See
[PROJECT_STATE](../PROJECT_STATE.md#recent-verified-results-2026-12-05-and-2026-12-06).
The coordinator/operator also ran the byte-identical `f9ad474` staged scripts
under Windows PowerShell 5.1 and reported harness `42/42` and robustness `71/71`;
that verifies the deterministic suites for those bytes, not the physical scenario,
engine/ETW behavior or adoption
([record](../history/STATE_DETAIL_2026-12-05.md#s2-harness-windows-powershell-51-result-2026-12-05)).
The R3 first-fault diagnostic release overlays the reviewed `9880fe6` application
on those byte-preserved `f9ad474` harness scripts. Its payload manifest is
`571/571`; deterministic suites are `42/42` + `71/71` + `124/124`, and the same
three suites are reported passing under Windows PowerShell 5.1 at `053049`.
The physical stable-45 Disabled/Enabled pair is `0/2` acceptance with pair
comparability `1/1`; the Enabled trial recorded `EventsLost=8` and a first-fault
reservation ~`522 ms` before a later callback, which does not establish the root
cause. See
[PROJECT_STATE](../PROJECT_STATE.md#first-fault-diagnostic-s2-qualification-9880fe6-app-f9ad474-harness).
Reference-playback Stage A/B is recorded separately: `239/239` package manifest
and `5/5` raw/PGM/RGBA CPU parity, plus an operator-confirmed source-only visual
smoke with a complete journal and no acquired pixels
([record](../history/STATE_DETAIL_2026-12-05.md#reference-playback-stage-a-and-b-2026-12-05)).
ETW delivery has reported Windows
observations (see [TELEMETRY](./TELEMETRY.md#windows-delivery-evidence-reported-2026-12-04)),
but native settings adoption, capture continuity and input latency remain
unverified. C3 packages were built from `0dac301` (implementation `6aeb690`):
complete ZIP SHA-256
`147671f206b12607561595a7d3995216b3cf4ce6dba182df32dc67f9f4a5ac36` and update ZIP
SHA-256 `9f307bdb2aacb27c119847ee69081977774730c2d509a84bb6ac1edb9f8efb43`
against base `907032a`. C4 package `f2a2d72`: complete ZIP SHA-256
`631f643c7b94ea5937db7f2073368df1732c59c6122a418ddd2e482adc185e89` and update
ZIP SHA-256 `5c0fe1c2cca7c453d773d25efb8995718d0f7874eff41024aefa03a8a8de6394`
against exact base `0dac301` (274-file manifest reproduced, 0 differences). C5
package `c08e3cd`: complete ZIP SHA-256
`4a4a847428aaf3dada6411be9b81348ae1ecfaf6667815a136a8e8c282b6c61d` and update
ZIP SHA-256 `5f6740e7500308f4e7feda5f491d75775b5a1e184173e5d8560290f8e7e96f71`
against exact base `f2a2d72` (278-file manifest reproduced, 0 differences; 14
tools including `step-marker-checks`). See
[WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md#win-001-c5-telemetry-marker-file-sharing-correction-2026-12-04)
and the [C5 handoff](../history/PROGRESS_ARCHIVE.md#win-001-c5-telemetry-marker-file-sharing-correction-2026-12-04);
package layout:
[WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md#package).

## Windows handoff and evidence checklist

Use native Windows x64 with a suitable GPU/driver/display, a licensed installed
engine, a controlled workload, and measurement privileges. The
[WIN-001 toolkit](../reference/WIN001_TOOLKIT.md) supplies the workload, launchers
and self-contained tools; it does not remove the need for operator review.
A VM or compatibility layer needs separate graphics/ABI validation.

Record: exact commit/SDK/runtime, Windows build, CPU/GPU/driver, display/refresh
and VRR state, workload/render PID/HWND/swap chains, engine version/SHA-256, full
settings, observer version, trace settings/loss, and elevation/group membership.
Keep unrelated/private titles out of reports.

Required gates:

1. **Phase 1 capability matrix.** Verify exports and ABI against the installed
   engine; test target, fixed multiplier, mode, and FG type independently; test
   FG off/on and multiplier one separately; determine resource recreation and
   asynchronous behavior; record what can be observed/acknowledged. Run WGC and
   DXGI separately. A call return, active status, or continuous presents do not
   prove capture-resource preservation. Run the strict baseline diagnostic first;
   only use `-FocusPolicy engine-output` after reviewing the structured `focus`
   record and confirming the engine-host window identity. Keep the baseline gate
   keyed by capture API, engine hash, policy and freshness window.
2. **Telemetry attribution/clock.** Verify provider GUID, event ID/version,
   keyword, raw-QPC units/frequency/epoch, one count per present start, and
   observer agreement. Exclude stop events and unrelated same-ID providers.
3. **Telemetry health/lifecycle.** Test warmup, valid zero, stale, trace failure,
   permission failure, event loss, clock faults, target exit/PID reuse, rapid
   replacement, session ownership, and teardown. Trace failure must never become
   zero game FPS.
4. **Delivery/drop response (Q-024).** Measure event→callback, provisional
   allowance, publication→read, confirmed endpoint age, window replacement, and
   decision delay under idle/CPU/GPU/competing-ETW load. Include p50/p95/p99/max.
   Treat the 100 ms provisional tolerance and 1.25 s confirmed holdback as
   independent contracts; validate each separately and do not widen the
   provisional tolerance to match the holdback. Validate or reject the 2 s
   freshness, 25/100 ms publication, and policy age budget. Confirm that the
   documented `--flush-ms 0` automatic-only condition is treated as confirmed-only
   (provisional unavailable), not as a failed configuration. `Test-TelemetryBaseline.ps1`
   and `Test-TelemetryLatency.ps1` encode the matrix; `Test-PolicyObservation.ps1`
   evaluates desired decisions without native actuation.
5. **Continuity and cost.** Test transitions, focus changes, target closure,
   permissions, shutdown, memory/CPU/GPU cost, and long runs. Preserve failed and
   unavailable trials.
6. **Input latency.** Use a dedicated measurement; output FPS and present-rate
   ratios are not latency evidence.

Agree numeric response/pacing/overhead/latency budgets from measured baselines
before accepting defaults. `<100 ms` delivery and ~250 ms protective observation
are investigation targets, not obtained results. Do not claim seamless bypass or
strict instantaneous caps without native evidence.

## Simulation limits

`experiments/policy-simulation` and the combined checks share a deterministic
delivery model. They use a simulated monotonic clock, fixed 5 ms ticks, a modeled
event-delivery delay and no thread scheduling, ETW buffering, GPU presentation or
native call. They validate decision ordering and the protective/recovery contracts,
not Windows response times. Re-run on the published commit; identical input yields
identical rows. Record any changed parameters rather than treating one row as a
budget.

## Documentation validation

For docs-only work: verify every relative link and heading anchor resolves, check
whitespace and content for credentials/private paths, and inspect the complete
staged diff for scope. Update the [INDEX](../INDEX.md) routing/ownership tables
when a document moves or changes authority. Update the context budget measurements
when Tier 0 pages change materially.
