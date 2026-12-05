# Project state

**Metadata** — Scope: cross-branch current state. Status: current snapshot,
2026-12-05 (WIN-001-C2 graphics smoke passed on Windows; WIN-001-C3 native probe
correction ran on Windows and captured a precise null-foreground transition;
WIN-001-C4 adds a bounded post-activation settlement diagnostic; WIN-001-C5
corrects the telemetry marker-file sharing failure seen in the C3 matrix; WIN-001-C6
corrects the native capability launcher's journal analysis after the C4 package
aborted on a valid journal; WIN-001-C6F/C7/C8 integrates the baseline watchdog
sidecar fix, telemetry matrix reporting and overhead validation, with Windows
PowerShell 5.1 baseline/capability schedules passing; WIN-001-C9 adds a fail-closed
diagnostic restart-stop classification and strict reader fixtures, not executed on
Windows; WIN-001-C10 adds a bounded diagnostic-only post-rejection observation
and publishes complete/incremental packages from `48a1913` on `development`
(delivery record `93849e3`; not executed on Windows; Windows telemetry delivery
observations reported); WIN-001-C11 supersedes C10's single-sample classifier with
a bounded three-sample stability observation and corrects the journal reader for
the reviewed identity/presence/tail/ordering/QPC/spacing/cleanup/state-machine
findings, not executed on Windows; PHASE4-S2 adds a shadow-only policy observer in `4a920f7`,
published with delivery record `f84e809` on `origin/development`, and a clean
cross-published win-x64 application package, with no Windows/native execution;
PHASE4-S2-HARNESS adds an auditable PowerShell 5.1 physical harness, deterministic
shadow-log fixtures, explicit `--no-auto-fg --fg-shadow` scenarios and the
self-contained package identity gate, not executed on Windows; its acceptance was
corrected at `0982f66` to require ordered post-activation terminals, the default
20s dwell, a workload-live manual stop and changed-epoch stop evidence);
PHASE4-S2-HARNESS-ROBUSTNESS applies the reviewed deadline/ownership/cleanup/
telemetry/persistence correction at `f1f617c` without touching `Common.ps1`,
C11 or the `4a920f7` application, and records operator-reported Windows
PowerShell 5.1 results for the pre-correction harness (`36/36`) and C11
environment/WGC baseline; PHASE4-S2-PS51 integrates the coordinator-tested
PowerShell 5.1 correction on `development` from `9fb4f44` with the tested script
bytes unchanged and records the coordinator-verified reported Windows PowerShell
5.1 deterministic results (`42/42` and `39/39`, `81/81`, exit 0, process `20840`)
for qualification archive `36879a94…`, with the physical scenario still pending;
PHASE4-S2-PHYSICAL investigates the preserved failed stable-45 physical run,
captures the activation HWND→PID identity live instead of re-resolving it after
teardown, and allows a bounded initial telemetry warm-up before the first valid
sample, without rewriting the preserved failure or executing Windows;
PHASE4-S2-HARNESS-REVIEW preserves the failed physical retest (35/35
`EventLoss` readings, no Running decision, correct activation receipt), fixes the
five reviewed P2 evidence-gate findings in the S2 harness and stages `f9ad474`
without modifying production telemetry;
README-001 restates the fork's latency-first identity, adds the permanent 100%
vibe-coded development philosophy to the front page and `AGENTS`, and makes both
branch READMEs accurate (README-only delivery to `main`);
ETW-FIRST-FAULT independently reviews and integrates the isolated opt-in bounded
first-fault ETW diagnostic patch unchanged at `9880fe6`, reruns the deterministic
suites, cross-builds the Windows target and stages a self-contained `win-x64`
diagnostic package with exact provenance, without Windows/native execution or
preactivation integration. README-PROGRESS adds the front-page active-development
warning and six-workstream progress checklist on both permanent branches, records
the operator-confirmed reference-playback Stage B and the `f9ad474` Windows
PowerShell 5.1 suite results, and labels the isolated acquisition/capability-v2/
preactivation prototypes and design-only configuration; delivered `9c294ed` on
`development` and README-only `eadbc7c` on `main`.
Load: always (Tier 0).
Related: [AGENTS](../AGENTS.md), [INDEX](./INDEX.md),
[ACTIVE_TASKS](./ACTIVE_TASKS.md), [branch audit](./reference/BRANCH_AUDIT.md).

Dated snapshot, not a claim that all described code is on main. Re-fetch before
work. Detailed ancestry/evidence: [BRANCH_AUDIT](./reference/BRANCH_AUDIT.md),
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md).

## ETW first-fault diagnostics (2026-12-05; source `9880fe6`)

The isolated GPT-written first-fault artifact was independently reviewed and its
exact patch (SHA-256
`6afb4009d57d6565cf85dd7c4ba15729ae5ac6900a496a48ab24f79a9f638be2`, base
`d630bfe`) integrated unchanged at `9880fe6` from synchronized `38d74f6`. It adds
opt-in `--etw-first-fault`: a session scope plus the last eight measurement
epochs, nine immutable records per scope (one atomic first reservation plus
eight later), reason counts for omitted attempts, and an independent bounded
stderr worker. Disabled mode creates no journal; nothing clears a loss latch,
adds recovery or changes health, validity, policy or native behavior. A fresh
patch replay reproduced all `45` pinned source hashes.

Checks on the build host (macOS ARM64, SDK 11.0.100, runtime 11 via
roll-forward): `148` first-fault, `153` telemetry, `1396` delivery, `250`
controller, `43` combined and `4563` policy assertions pass; the Windows-target
Release cross-build is 0 warnings/0 errors. A self-contained `win-x64` package
was built from exact commit `9880fe6` (194 app files, `Microsoft.NETCore.App`
10.0.15, no PDB/Lossless): manifest SHA-256
`890f420d4a56327a70994c386da3663b4c4027f08bd40b6337cffac111ec76a9`, archive
SHA-256 `e0e518d7c5cbc89649a1cd51bb0b570014e1491461da421f3cbcc7a4a4fb0e73`.
No Windows execution, ETW session, engine load or GPU/display observation
occurred, so this is not a physical trigger, adoption, latency or cost-budget
result. The package is a distinct application identity from the `4a920f7` S2
package; the existing S2 gate was not bypassed, and a separate authorized
diagnostic harness stage is planned. The isolated preactivation correction
patches remain unapplied and must be rebased because they touch three of the
same paths. See
[TELEMETRY](./subsystems/TELEMETRY.md#first-fault-diagnostics-opt-in) and
[ACTIVE_TASKS](./ACTIVE_TASKS.md).

## Progress checklist evidence (2026-12-05)

The [`development` README](../README.md#project-progress) carries the user-facing,
six-workstream milestone checklist. This section records the evidence behind its
2026-12-05 boxes; detailed records remain in the linked subsystem pages and
runbooks. A checked box describes only its labelled scope — design, managed,
physical, isolated or integrated — and never promotes unfinished behavior.

### S2 harness Windows PowerShell 5.1 result (2026-12-05)

The coordinator/operator ran the byte-identical staged `f9ad474` S2 harness
(implementation `ce39b55`; 319 manifest files, manifest
`918b596d11fd139b1a9b82e20af7b3107901a1f788f0df7ea0ff91c346f3bc46`) under Windows
PowerShell 5.1 and reported `42/42` for `Test-ShadowHarness.ps1` and `71/71` for
`Test-ShadowHarnessRobustness.ps1`. This verifies the deterministic harness and
robustness suites for those bytes under 5.1; it is not a rerun on the build host,
a physical-scenario pass, or adoption evidence. Both preserved stable-45 physical
runs remain `ok=false` with `35/35` `EventLoss` and no Running decision, so the
physical shadow-policy milestone stays unchecked.

### Reference playback Stage A and B (2026-12-05)

The ignored package
`artifacts/reference-playback-selfcontained-win-x64-d630bfe-r1/` was built from the
unmodified GPT1 sources against declared base `d630bfe`. Its `VERIFICATION.json`
records `manifest_entries=239` (manifest
`8df5c89b81f62573ab11aed81fadf43a9e4724658126917d2a14b02b0e60a1e2`), source
hashes matching the original artifact, `5/5` raw/PGM/RGBA CPU export parity and
`result=PASS`; the archive and sidecar are
`artifacts/reference-playback-selfcontained-win-x64-d630bfe-r1.zip{,.sha256}`.
Package construction itself recorded no Windows execution.

The operator ran Stage A (CPU-only export) and the archived output contains
`references.json` plus `source-100..104.pgm`; the five PGM hashes equal the
package reference hashes. The operator-confirmed Stage B visual smoke
`qual-r1-visual-20261205T041245` exited 0 and left 13 ordered JSONL records
(`session`, `graphics`, five `source_frame`, five `source_interval`, `terminal`)
with `terminal.status=complete`, `attempted_frames=5`,
`dropped_log_records=0`, `acquisition=absent` and `hresult=0` on every frame.
The seven archived files under
`/Volumes/Main-Data/OpenLS/results/reference-playback-d630bfe-r1/qual-r1-visual-20261205T041245`
were hashed `7/7`: the five PGMs and `references.json` match the Stage
A/package references, and `source.jsonl` is `b4ea984d…`. This is CPU raster and
present-call chronology evidence only. It establishes no acquired or visible
pixels, GPU completion, scanout, output FPS, pacing, input latency or adoption;
the source intervals are Present-call brackets, not exposure or visible-image
lifetimes.

### Isolated prototypes and preactivation status (2026-12-05)

These artifacts are ignored (`artifacts/`), were produced under separate isolated
authorizations and are **not integrated**; none was executed on Windows.

- **Image acquisition (GPT/Codex).** Base `38d74f6`. A source-only
  `IDXGIOutput1::DuplicateOutput` observer with pinned adapter/output identity,
  source HWND/PID/creation binding, exact apphost/DLL hashes, geometry gates,
  BGRA8 raw hashes and a deterministic evidence auditor. It has deterministic
  checks and a self-contained Windows x64 package, but no Windows/graphics/capture
  run. Access to pre-transfer engine output remains **unknown**, and no WGC
  alternative is claimed. Status: in progress, independent review pending.
- **Capability manifest v2 (GPT).** Base `38d74f6`. A design set (schema,
  encoding, fixtures, source map) plus an isolated Python prototype covering
  parse/shape/record/authorization/evidence/review boundaries and a fixed-order
  encoding check. `RESULTS.json` reports `838` cases with no failures and its
  listed mutants killed. It is not integrated, grants no native capability, and
  its `net11.0` encoding check is not a production .NET 10 reproduction. Status:
  in progress, independent review pending.
- **Preactivation telemetry.** The isolated prototype's independent review
  confirmed five defects and two boundary observations. The original
  `295`-assertion suite and a `49`-assertion correction regression pass, and the
  corrected full suite reports `348` assertions. The correction review re-verified
  the pinned sources, found the original patches did not apply to current
  `development`, and produced reviewed rebased patches plus an observer-only
  Windows x64 package at `9880fe6`/`7bfb42a` without applying a production-path
  edit. The observer was not executed, and no ETW/QPC/DXGI runtime behavior was
  observed. Status: isolated under review, not integrated.
- **Configuration design.** The Phase 5 design artifact (base `cbfd05a`) is
  design-only with no tracked edit or implementation; its proposed contract is
  summarized in [CONFIGURATION](./subsystems/CONFIGURATION.md#proposed-phase-5-contract).

## Telemetry matrix follow-up (2026-12-04; source `27d186d`)

Separately from C10, the staged Windows telemetry matrix has `21/21` runs
completed with `exitCode: 0`: three repetitions each for flush intervals 10/20/50/100
ms at 64 KiB, and buffer sizes 4/16/32 KiB at 20 ms. Results remain outside Git
under the shared `results/27d186d/` staging area. In the separate PresentMon v2
stdout smoke, observer stdout was empty while the verified workload emitted 913
present records. Troubleshooting is suspended; this does not establish output
adoption. See the distinct evidence note in
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#telemetry-matrix-and-presentmon-follow-up-2026-12-04).

## WIN-001-C10 source and package delivery

WIN-001-C10 work on `development` from `cbfd05a` adds a bounded, diagnostic-only
observation after post-restart foreground rejection. Implementation/package source
`48a1913` and delivery record `93849e3` are published to `origin/development`; no
promotion. It preserves the failed trial and initial settlement behavior; no
accepted restart path or native capability is added. Current checks and package
record:
[C10 toolkit record](./reference/WIN001_TOOLKIT.md#win-001-c10-diagnostic-restart-focus-observation-2026-12-04).
The C10 delivery owner has released tracked ownership. Windows behavior remains
unverified; C9's local run informed the diagnostic only.

**C11 supersession (2026-12-04).** C10's single-sample `restart_focus_*` producer
is superseded and removed. C11 retains the same diagnostic contract (failed trial,
original rejection, exit code 3, `UnInit` cleanup, no native call and no restart
acceptance) but requires three consecutive observations of one verified
engine-output identity inside one immutable 250 ms deadline. Historical C10
journals and fixtures remain readable only as rejected/failed evidence. See
[the C11 toolkit record](./reference/WIN001_TOOLKIT.md#win-001-c11-probe-stability-observation-and-reader-corrections-2026-12-04).
The apply also fixed a latent S2 clean-build defect: `openls` used `OpenLs.Policy`
but referenced only the controller, so a clean checkout failed with CS0234; commit
`2d87fb3` adds the direct policy project reference (build-correctness only, no
behavior change). Managed checks, a clean cross-target build and macOS packages
only; no Windows, `.NET` 10 runtime or Windows PowerShell 5.1 execution has
occurred, so native behavior, settings adoption, capture continuity, output FPS
and input latency remain unverified.

## WIN-001-C11F producer stability-label correction (2026-12-04)

Source base `b9c9b90`; implementation `a30eee5`, documentation delivery
`50b06b0`, hash-verification follow-up `a844b49` and delivery/count corrections
`ce2c45a`/`ecaa216`, all published to `origin/development`. The raw restart
journal from
`/Volumes/Main-Data/OpenLS/results/2d87fb3/20261204-145107-native-capabilities-wgc/probe-restart-r1.jsonl`
(SHA-256 `9c391d3e011f8dafbaba26a92a19b559b4f424370317ff477762ba81bd2eb4df`)
recorded samples 2-3 as `code:"stability-pending"` with
`foregroundKind:"valid"`, while `RestartStabilityObservation.Evaluate` used the
raw window kind in its pending branch. `Get-ProbeJournalStats` independently
requires `engine-output`, so it correctly reported those samples as "not a valid
engine-output foreground" and `StabilityResult:"invalid"`. The restart rejection,
failure record and exit 3 were valid and unchanged.

The pending branch now serializes `guard.ForegroundKind`; unresolved
`waiting-null`/`waiting-invalid-nonzero` samples retain their raw labels, and every
target/engine/callback/timing/identity guard, the original rejection and exit code
3 are unchanged. `RestartStabilityJournal` is the single serialization path used by
`Program.cs`, `Journal.cs` and the deterministic checks.

Coverage grew from `218` to `224` probe checks: all three accepted steps must
report `engine-output`, a rebuilt run reports it, and unresolved null/invalid
steps must keep their raw labels. `StabilitySerializationChecks.ps1` adds `22`
producer-to-reader checks: the checks executable classifies and serializes three
samples through the real producer, the records are spliced into the complete
restart fixture, and `Get-ProbeJournalStats` must report
`confirmed-failed-trial` with zero stability problems. The pre-fix producer fails
that regression (steps 1-2 `valid`, reader `invalid`); the corrected producer
passes. A read-only simulation that patched only the two pending labels in the
untouched raw journal produced `confirmed-failed-trial`, zero stability problems,
`Completed=false`, exit 3 and `UninitReturned=true`, preserving the original
restart/failure problems. Raw evidence was not modified.

Checks on macOS ARM64 (SDK `11.0.100`, PowerShell `7.7.0`,
`DOTNET_ROLL_FORWARD=Major`): `openls` build 0 warnings/errors; `probe` build has
its one pre-existing CS8632 warning; `native-fg-probe` and
`native-fg-probe-checks` build clean from a clean detached worktree; launcher
`46/46`; journal reader `290/290`; matrix reporting `126/126`; overhead `17/17`;
`29` scripts parsed. No Windows, `.NET` 10 runtime or Windows PowerShell 5.1
execution occurred.

The corrected complete package was built from clean worktree `a30eee5`
(`workingTreeDirty:false`) by reusing the verified
`win001-toolkit-c11-2d87fb3-r2` tools and republishing `native-fg-probe` and
`native-fg-probe-checks`: `376` manifest files, 81.6 MiB uncompressed, ZIP
`37,373,991` bytes, SHA-256
`e466db5125f12306677861f87aa89ba61cef598f7ac2776336df67ad94437e3f`. The
incremental update over exact base `win001-toolkit-c11-2d87fb3-r2` has `23`
update-manifest files (`22` changed/metadata plus `UPDATE.md`) and 25 ZIP entries
including both update manifests, `386,717` bytes, SHA-256
`22cfa0160e1da2c00b4d9e2cd2e1155d6618fe6961310531c8ef0ddbe21d11d8`; it also
carries the intervening S2 robustness scripts/fixtures because the base predates
`f1f617c`. Both are staged uniquely as `win001-toolkit-c11f-a30eee5` and
`win001-toolkit-update-c11f-a30eee5.zip`; applying the update over the exact base
reproduced all `376` complete-package manifest hashes with zero mismatches, and no
`Lossless.dll`, PDB or raw `results/` path is packaged. No Windows runtime, settings adoption, capture
continuity, output FPS or input-latency claim is made.

Disclosed process defect: the C11 positive fixtures already carried the correct
pending labels, so the `290` reader checks could not catch the producer mismatch;
the new serialization regression closes that gap. No other producer/reader
mismatch was found in the observed raw pattern after the label correction.

## PHASE4-S2 shadow-only source and package

The S1/S2 preparation patch (SHA-256
`8c97e2f705b798b151007ac1cea2463efa2d6d6fb95065f12cbc762a528ca23b`) was
reviewed and applied to `development` at `3bb2431`; the source commit is
`4a920f7827f9d87473e2b7fa9f62c764d1107624`; delivery record
`f84e809c7b6024fb4d76cd595f19bba0a810229d` is pushed to
`origin/development`, with no promotion. It adds a policy-only `--fg-shadow`
observer, while legacy `AutoFrameGen` remains enabled by default. Use
`--no-auto-fg --fg-shadow` to exclude that separate automatic selector from
controlled shadow observations; manual hotkey/native behavior remains unchanged.
The shadow observer does not exercise the S1 `FrameGenController` or native
actuator. Callback identity remains receipt-tagged and non-authoritative.

Checks on macOS ARM64 with .NET SDK 11.0.100: 250 controller, 4563 policy, 43
combined, 153 telemetry and 1396 delivery checks pass; clean Windows-target
application build and `win-x64` publish pass with zero warnings/errors. The
framework-dependent package is staged under the shared `OpenLS/builds/` path as
`phase4-s2-shadow-4a920f7/` and `phase4-s2-shadow-4a920f7.zip`. ZIP SHA-256:
`fa90801413a48c676f3b7d851e6f7fae9c3c0a37634367fe6c3af30b5079344b`;
package manifest SHA-256:
`569d5abb28390173d386b9be29704b592e14eeed2d64b5fee5840b280fb595a9`.
The package contains no `Lossless.dll` or PDBs. These are managed build and
packaging results only: it was not run on Windows and no native actuation occurred.
The C10 all-project republish issue in `telemetry-latency` was not changed; this
delivery built/published the application project only.

## PHASE4-S2 physical shadow harness (2026-12-04)

The S2 harness task started on `development` at `bae5563` as the sole tracked
writer and delivered implementation `5766a8e` (delivery record `76a01c5`). It adds
`tools/win001/scripts/Test-ShadowPolicy.ps1` (physical harness),
`ShadowHarnessCommon.ps1` (pure parser/evidence/identity support),
`Test-ShadowHarness.ps1` (deterministic checks), `fixtures/shadow-policy/`
(synthetic stdout fixtures) and three workload configs with marked hold segments.
Windows execution remains the coordinator/operator gate.

**Acceptance correction (2026-12-04, content commit `0982f66` from `21d9cef`).**
An independent source-based review found that the original 25/25/30 s timelines,
10 s observation and any-`fg-shadow`-line gate could not establish a terminal
`requestedOutputFps=60.0` decision after the default 20 s dwell, and that the
drop/recovery scenario waited for workload exit before the manual stop. The
correction:

- extends the timelines with a marked hold (stable45 60 s total, stable60 55 s,
  drop/recovery 84 s) and never waits for workload exit; the workload stays alive
  through the bounded manual stop and is stopped only during cleanup;
- anchors all evidence by log index: the activation callback must be new, decisions
  must follow the activation-request line (not merely the callback line, so a
  concurrent evaluation between the native target change and the `[cb]` log is not
  discarded), no workload-targeted Paused/Stopped decision may interrupt the
  active interval before the stop request, the stop callback must follow the stop
  request, and the `Stopped/UserStopped` decision must have a changed epoch with no
  later Running decision or activation callback;
- requires ordered scenario terminals: stable45 `Generating/Generating` at
  `requestedOutputFps=60.0` at least 20 s after activation; stable60
  `Bypassed/NativeSufficient` with `none`; drop/recovery baseline
  `NativeSufficient`, `BelowNativeFloor` or `ProvisionalProtection`, then recovered
  `NativeSufficient`; intermediate averaging/throttle/precedence reasons are
  allowed;
- requires the exact startup markers (policy-only, submission-disabled,
  legacy-AutoFrameGen-disabled) and records `schedule`, `policyAcceptance` and
  `measurementEvidence` separately;
- fixes `--fps-line 1000` as contextual present-rate evidence (at least five
  post-activation readings for the workload PID; stable scenarios require the
  native estimate within ±10% of the planned rate) without treating output FPS as
  acceptance;
- rewrites fixtures to the real `intent=Running policy=Generating/Generating`
  format and adds pre-activation-stop, stale-epoch, post-stop-Running,
  wrong-decision-target, incorrect-policy, early-generation, legacy-enabled and
  missing-legacy-marker negatives.

Deterministic checks are `Passed: 36; failed: 0` on the build host (PowerShell
7.7.0 parser/fixture/manifest/provenance). The standalone stage is
`artifacts/phase4-s2-selfcontained/harness/`: 277 manifest files, manifest sidecar
SHA-256 `db0eee669dc5022ae35e6b24cfc9a3c753a5a32d4798c521b6552b4c1b59e995`.
Archive `phase4-s2-shadow-harness-0982f66.zip` has SHA-256
`b1baf4e8edf4700f8a42d435cc0e13a26ae9a1a7e770df5cc22822c8b5aa7af5`; it is staged
uniquely in the shared builds area as
`phase4-s2-shadow-harness-0982f66.zip` with the archive and its 277-file
manifest/sidecar verified by `shasum -a 256 -c` and the deterministic checks
rerun from the staged copy. The earlier `7a1522a` and intermediate `f80e8fa`
staging are superseded. The empty `phase4-s2-shadow-harness-7a1522a` directory
from that staging could not be removed because the mount reported
`Resource busy`; it contains only an `INCOMPLETE-DO-NOT-USE.txt` marker.

Published on `origin/development`: content commit `0982f66`, with the
documentation delivery `1d11c70` and the final identity corrections in the
following docs commit. These are build-host checks; no Windows execution, native
adoption, capture continuity, output-rate or input-latency result is claimed. Graceful shutdown is
attempted only for a distinct owned main window; the hidden console app otherwise
records forced termination after manual stop as cleanup, not a clean shutdown.
Next owner: the coordinator/operator runs the harness on Windows PowerShell 5.1
and keeps every failure directory. Details:
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md).

**Supersession (2026-12-04).** The harness bytes, deterministic-check counts and
staged archive above are superseded for future runs by the robustness integration
below (`f1f617c`); the `0982f66` stage and archive remain valid historical
evidence of the pre-correction content.

## PHASE4-S2 harness robustness integration (2026-12-04)

Task start `ebdbfa6` on `development` (sole tracked writer); implementation
`f1f617c`. The reviewed patch (SHA-256
`16bcf6a54283efcc27f54181c653186260f7d5a8ab67bf60d1d96489f3b51b9e`, review
material in ignored `artifacts/phase4-s2-harness-robustness/`) applies cleanly to
the pinned base (`6ac6a91`/`ebdbfa6` harness blobs are identical) and corrects the
independently reviewed findings:

- the foreground helper's `$pid` local, which collides with the read-only,
  case-insensitive `$PID`, is renamed to `$ownerPid`;
- one monotonic `Stopwatch` scenario deadline now caps every startup, activation,
  decision, hold and stop wait through `Get-ShadowPhaseBudget`, so sequential waits
  cannot exceed `-ScenarioTimeoutSeconds`; exhaustion fails closed;
- workload/app ownership is recorded on a holder before any readiness or identity
  wait (`Invoke-ShadowOwnedStart`), app and workload cleanup are independently
  protected steps (`Invoke-ShadowCleanupSteps`), every failure is retained, and a
  minimal `incomplete`/`ok=false` result is persisted when the full result cannot
  be composed (`New-ShadowFailureResult` + `Write-ShadowJsonFileSafe`);
- process-tree termination drains redirected streams with `ReadToEndAsync` and a
  bounded `Task.Wait`, then kills, instead of a synchronous read before the timed
  wait;
- terminal persistence is monitored across the whole hold and requires the latest
  workload-targeted Running decision to remain terminal with no contradiction;
- `--fps-line` evidence requires telemetry `Running/Valid/Valid`, a present
  native/output value and workload PID **and** process-name attribution; `n/a`,
  `Stopped`, `Stale`, `TraceFailure` or a foreign process is a failed measurement,
  never zero FPS.

Checks: `Test-ShadowHarness.ps1` `42/42` (six new checks: five fixture checks plus
the new suite's parser check) and the new
`Test-ShadowHarnessRobustness.ps1` `39/39`, run on the build host (macOS ARM64,
PowerShell 7.7.0) from both the worktree and the staged archive copy. C11
regressions still pass on the same host: launcher `46/46`, journal reader
`290/290`, matrix reporting `126/126`, overhead `17/17`. PowerShell 5.1
compatibility is reviewed and statically asserted, not executed. No production,
application, capture, display, manifest or `Common.ps1` behavior changed; the
`4a920f7` application package identity (`197/197`, `MANIFEST.sha256.json`
`ceffc3df…`) is unchanged.

Operator-reported Windows evidence (reported, not rerun or verified by this
build-host task): the pre-correction `0982f66` harness deterministic suite passed
`36/36` on Windows PowerShell 5.1; the C11 `Test-Environment.ps1` set reported
`494` passing checks; and the strict WGC baseline passed. The operator approved
`RemoteSigned` for this workflow. The tracked and staged runbooks use a plain
`powershell.exe -NoProfile -File …` invocation, contain no per-process `Bypass`
example, and do not change execution policy or display settings.

Corrected standalone stage: `artifacts/phase4-s2-selfcontained/harness-f1f617c/`
(282 manifest files; sidecar SHA-256
`79e3976634a755cffaa50d808089dd427d61a6096f160b6bc76ca664746b0440`;
`PROVENANCE.json`/`STAGE-PROVENANCE.json` SHA-256 `bafdaa47…`). Archive
`phase4-s2-shadow-harness-f1f617c.zip` SHA-256
`61ba3b165944659352d249ae091a73ee3134a990eb44f1be11e4614462d2c192` is staged
uniquely in the shared builds area: the harness folder at
`/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-f1f617c/harness/`, with
`phase4-s2-shadow-harness-f1f617c.zip` and its `.sha256.txt` sidecar alongside it
at the builds root. The 282-file manifest/sidecar verify with
`shasum -a 256 -c` and both suites were rerun from the staged copy (`42/42`,
`39/39`). The app `tools/` binaries and the three workload configs are byte-identical
to the `0982f66` stage; `Common.ps1` is the C11 revision (`bf0f353c…`), whose S2
helpers are unchanged.

Limitations: the corrected stage has not executed on Windows, so Windows delivery
latency, Win32/hotkey/ETW behavior, foreground stability, shutdown behavior,
settings adoption and capture continuity remain unverified for these bytes; the
reported Windows results apply to the earlier harness/C11 state. The Win32-only
harness functions are parsed/asserted, not executed. The default phase budgets sum
above 120 s on the pathological path, which now fails closed rather than
overrunning. Next owner: the coordinator/operator runs both deterministic suites
under Windows PowerShell 5.1, then the physical harness, keeping every failure
directory. Details: [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md).

## PHASE4-S2 PowerShell 5.1 correction integration (2026-12-04)

Task start `9fb4f44` on `development`, integrated as `d30df9e` (authorized sole
tracked writer S2; C11F
released tracked ownership). The qualification release
`phase4-s2-ps51-qualification-4a920f7-24514f8f-r1` supplied the reviewed patch
`ps51-correction.patch` (SHA-256
`5dc6ec9d7824424711e7df7345f4faa0c14092bdff6a709c7e1f079cefd5fa41`) and its
archive (SHA-256
`36879a940fa8f751550d1962d809b924c33cfa22376bd4191074895e258f5279`, 299 verified
manifest files). The patch applied cleanly at `9fb4f44` and changed only
`tools/win001/scripts/ShadowHarnessCommon.ps1` and
`tools/win001/scripts/Test-ShadowHarnessRobustness.ps1`; the integrated bytes are
exactly the tested bytes:

- `ShadowHarnessCommon.ps1` — SHA-256
  `2c5255356b27265979428a0a860c7eea3875f99309c0bfe4c9e89f283a5bc096`
- `Test-ShadowHarnessRobustness.ps1` — SHA-256
  `f51d6a0ca5ed797cc91e22b44c0371561538eb7f79c87c928a1220c3c0930af0`

Corrections: replace the three-argument `Join-Path` that Windows PowerShell 5.1
cannot bind with a nested two-argument call; record `Forced` as a launched
`taskkill /T /F` request separate from confirmed exit; retain the `taskkill` exit
status, nonzero exit, timeout, second unconfirmed wait and undrained redirected
streams as errors even when a later fallback confirms the root exit; assign the
null-process error array instead of calling `.Add` on a fixed-size array; and
propagate returned `Termination.Errors` and an unconfirmed `ExitConfirmed`
through the independently attempted cleanup steps into `cleanupFailures` and
failed-result persistence. A cosmetic duplicate `owned process exit unconfirmed`
message is possible; the failure classification is unchanged.
`Test-ShadowPolicy.ps1` remains byte-identical
(`6287491cf3adba9d7a12b0c644156520925895fe7cc7aadcf2f77be991689025`), as do
`Common.ps1`, `Test-ShadowHarness.ps1`, the `4a920f7` application package and
every display, capture, security and production path.

Evidence labels: the coordinator-verified reported Windows PowerShell 5.1 results
are `42/42` (harness) and `39/39` (robustness), exit 0, process `20840` — `81/81`
deterministic checks total. They are reported evidence, not rerun here, and they
do not execute the physical harness. Build-host reruns after integration (macOS
ARM64, PowerShell 7.7.0) are `42/42`, `39/39`, the 16 correction checks and the
parser/two-argument-`Join-Path` review; C11 regressions remain launcher `46/46`,
journal reader `290/290`, matrix reporting `126/126` and overhead `17/17`. No
package was rebuilt or restaged because the tested qualification archive already
carries these bytes; the application and C11 packages are untouched.

Limitations: no physical Windows scenario, app launch, engine load, ETW session,
hotkey injection or capture path has run for these bytes. `ExitConfirmed` confirms
only the owned root process, never every descendant; `TimeoutMilliseconds` is per
wait, not one aggregate cleanup cap; nonzero `taskkill` exit codes are retained
without localized-output parsing or undocumented meanings. Next owner: the
coordinator/operator runs the physical `Test-ShadowPolicy.ps1` scenarios under
Windows PowerShell 5.1. Details:
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#phase4-s2-powershell-51-correction-2026-12-04).

## PHASE4-S2 physical stable-45 evidence investigation and correction (2026-12-05)

Task start `0f0ef23`; implementation `af3d3bc`; docs/handoff `c8bf545`; the raw
evidence directory
`/Volumes/Main-Data/OpenLS/results/4a920f7/20261205-024630-phase4-s2-shadow-stable45-r1`
is preserved unchanged.

The run ended `ok=false` after 29.114 s although the schedule, ordered shadow
policy sequence, manual stop and cleanup all passed. Two independent problems were
recorded: `activation callback HWND owner PID does not match the workload PID` and
`fps-line evidence: 6 of 24 attributed readings were unavailable or unhealthy`.

Root causes (source-verified at `0f0ef23`):

- **Identity:** the evaluation block called `GetWindowThreadProcessId` for the
  activation callback HWND after the workload cleanup in `finally` had already
  accepted WM_CLOSE (exit 4). The destroyed window returned owner PID `0`; the
  recorded `activationCallbackHwnd=2688784` already equalled the workload HWND.
  This was verification after teardown, not a workload identity mismatch.
- **Measurement:** the first six post-activation readings were
  `Running/Warmup/Warmup` (`02:46:34`–`02:46:39`) before the first
  `Running/Valid/Valid` at `02:46:40`; the gate required every attributed reading
  to be healthy.

Correction (`af3d3bc`): capture the HWND→PID identity at the same live observation
that selects the activation callback, bind it to the receipt
(index/HWND/raw/timestamp) and validate only that receipt. A receipt that was not
captured live, a dead window, a zero PID, a mismatched PID or an unbound receipt
fails closed; no post-teardown lookup remains. Allow a bounded contiguous
`Running/Warmup/Warmup` prefix before the first valid sample (default 10 readings
and 20 s), and reject any unhealthy reading after readiness, a never-valid run or
an allowance overrun. The allowance never suppresses identity or PID/process
attribution. `Test-ShadowPolicy.ps1` exposes `-InitialWarmupReadings` and
`-InitialWarmupSeconds`; `0` disables each bound.

Checks (build host macOS ARM64, PowerShell 7.7.0): `Test-ShadowHarness.ps1`
`42/42`; `Test-ShadowHarnessRobustness.ps1` `51/51` (up from `39`, adding bounded
warm-up, post-readiness-loss, never-valid, overrun, live-receipt positive and
fail-closed negative cases plus a static no-post-cleanup-lookup assertion); C11
regressions launcher `46/46`, journal reader `290/290`, matrix reporting
`126/126`, overhead `17/17`. Analysis-only replay of the preserved raw log
through the corrected evaluator classified the six initial warm-up readings as
bounded (`6.471 s`) and the following 18 as healthy (native 45, output 100..120).
The preserved result remains `ok=false`; the replay is not a rerun and does not
establish live identity for the historical run.

Stage/archive: `artifacts/phase4-s2-selfcontained/harness-af3d3bc/` (285 manifest
files, sidecar `a965043a…`); archive `phase4-s2-shadow-harness-af3d3bc.zip`
SHA-256 `30babb6156869416b7a89830ddd5dfe8b31016e7cda18e09b4821c893b11bd1e`,
staged uniquely at
`/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-af3d3bc/harness/`
plus the archive and sidecar at the builds root. Both suites pass from the shared
staged copy and all 285 manifest entries verify. App `4a920f7`, `Common.ps1`,
`Test-ShadowHarness.ps1`, the tools and the C11 packages are unchanged.

Limitations: no Windows execution of these bytes, no engine/ETW/hotkey/capture
run, and PowerShell 5.1 compatibility is reviewed and statically asserted, not
executed. Identity still cannot distinguish delayed same-HWND callbacks; the
warm-up allowance is a measurement gate, not native adoption. Next owner: the
coordinator/operator runs `Test-ShadowPolicy.ps1` under Windows PowerShell 5.1
and preserves every run directory, including failures. Details:
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#phase4-s2-physical-stable-45-evidence-correction-2026-12-05).

## PHASE4-S2 physical retest evidence and five-finding harness correction (2026-12-05)

Task start/synchronized base `d630bfe`; implementation
`ce39b5551d069d119208313117e5d0f78bfdf7a8`; teardown regression
`f9ad47495da326164674a8e5962aa36d99ccc0cd`. The physical retest
`/Volumes/Main-Data/OpenLS/results/4a920f7/20261205-030849-phase4-s2-shadow-stable45-r1`
is preserved unchanged and remains `ok=false`; the earlier `20261205-024630` run
also remains `ok=false`. Neither is rewritten or reclassified.

Observed retest evidence: elapsed `37.752 s`; the activation receipt is correct
(`activationCallbackHwnd=4259988`, `Pid=17280`, `CapturedLive=true`,
`WindowAlive=true`, matching the workload) but all `35/35` post-activation
`--fps-line` samples report `EventLoss/EventLoss/EventLoss`, with no
`Running/Valid/Valid` sample and no Running decision. The preserved
`result.json` SHA-256 is `b60894bb…` and `shadow.stdout.txt` is `6a08973f…`. The
old receipt schema did not record owner creation identity, so live identity for that historical run
cannot be retroactively established.

ETW investigation (no production telemetry change): `openls/EtwFps.cs` latches
`TelemetryHealth.EventLoss` fail-closed when its 20 ms `ControlTrace(QUERY)` sees
nonzero `EventsLost`, `LogBuffersLost` or `RealTimeBuffersLost`, or when the
bounded queue/history reports loss. The preserved artifacts do not record which
counter fired or its value, so the exact cause is **not established**. Internal
queue overflow is less likely (8192-event queue, 10 ms drain, ~165 presents/s);
source-derived, unverified candidates are session-level loss under verbose DXGI
collection on the 480 Hz virtual-display host, the provider-enable to
`ProcessTrace` startup interval, fixed 64 KiB/8..64 buffers, and host ETW/CPU
contention. The same app package and host summary produced healthy measurement
evidence in the earlier run, so neither the harness scripts nor the app bytes
explain this loss. An analysis-only replay of the retest log through the corrected
evaluator still fails (35 readings, 0 healthy, cadence `1.001 s`, timing valid);
the earlier run's 6 warm-up and 18 healthy readings replay as measurement-passing
(its historical identity failure is unchanged).

Five reviewed P2 findings fixed in the S2 harness (`tools/win001/scripts` only):
the sufficiency gate uses `HealthyCount >= 5` instead of the warm-up-inclusive
`Count`; the workload process name is captured before cleanup (empty fails
closed) and attribution is compared against every reading in the acceptance
interval; identity capture verifies owner-process liveness and creation identity
and binds the complete receipt (index/HWND/raw/timestamp/status) to the
post-boundary callback; an explicit pre-stop acceptance endpoint bounds sample
cadence, initial silence and tail freshness while post-stop teardown stays outside
the interval; and warm-up elapsed time requires a parseable activation timestamp
and monotonic endpoint, so `00:00:00.000` is valid, midnight rollover is
reconciled, and missing/backwards timing fails closed. `-MaximumSampleGapSeconds`
(default 3, valid 0.001-30) is the only new option. Ten new fixtures and
twenty targeted robustness checks were added, including a post-stop teardown
exclusion case.

Checks (build host macOS ARM64, PowerShell 7.7.0): harness `42/42`, robustness
`71/71` (up from `51`), all 29 `tools/win001/scripts` parse; C11 launcher `46/46`,
journal reader `290/290`, matrix reporting `126/126`, overhead `17/17`. Stage
`artifacts/phase4-s2-selfcontained/harness-f9ad474/` (319 manifest files, manifest
SHA-256 `918b596d11fd139b1a9b82e20af7b3107901a1f788f0df7ea0ff91c346f3bc46`) and
archive `phase4-s2-shadow-harness-f9ad474.zip` SHA-256
`b3da5cfd2e29e3568a1268a25a243b5f953a8f147b412ceb415bd0476d141c81`, staged
uniquely at
`/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-f9ad474/harness/` plus
the archive and sidecar at the builds root. All 319 manifest entries and the
archive hash verify, and both suites pass from the shared staged copy.

Limitations: the deterministic suites have a reported Windows PowerShell 5.1
result for these bytes (see
[above](#s2-harness-windows-powershell-51-result-2026-12-05)), but there is no
physical scenario, engine/ETW/hotkey/capture run or native grant. The ETW loss
cause is inferred, not established, and the preserved run has
no counter-level diagnostic. Identity still cannot distinguish delayed same-HWND
callbacks; the warm-up allowance remains a measurement gate, not adoption. Next
owner: the coordinator/operator runs the `f9ad474` stage's
`Test-ShadowPolicy.ps1` under Windows PowerShell 5.1, preserves every run
directory including failures, and keeps the ETW investigation separate from gate
changes. Details:
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#phase4-s2-physical-retest-evidence-and-five-finding-harness-correction-2026-12-05).

## Project identity and front-page delivery (2026-12-04)

README-001 (documentation only) delivered `8c09271` on `origin/development` and
`0ab1538` on `origin/main` from start `a6d1c78`. Both permanent branches now carry
the same front-page framing: OpenLS as latency-first adaptive frame generation,
credited to the upstream `Jossec101/openls` project under MIT, requiring a
separately purchased Lossless Scaling install, with a status table distinguishing
`main`'s inherited frontend from `development`'s telemetry health and
observe-only `--fg-shadow`. A permanent "Development philosophy: 100% vibe-coded"
section states that the maintainer directs vision, requirements, priorities,
testing and engineering decisions while AI agents implement, architect, debug,
document and review; the label covers this fork only, makes no reliability claim,
and does not imply a return to manual development.
[AGENTS](../AGENTS.md#development-philosophy--permanent) records the same rule for
future agents, and the project's two complementary objectives (latency-first
frame generation and the AI-development experiment) are stated on both front
pages. An authorized follow-up `8be7bed` mirrors the same rule into `main`'s
`AGENTS.md`, so both permanent branches record it. `main` received documentation
commits only (`README.md`, then `AGENTS.md`): no code, controller, telemetry,
policy, capture, manifest or native behavior changed, nothing was promoted and no
branches were merged. Claims remain scoped: objectives are not shipped control;
telemetry validation is deterministic/simulated; no Windows acceptance run,
measured input-latency budget, generated-output validation or published
self-contained deployment exists. See
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md#readme-001-front-page-differentiation-and-vibe-coded-identity-2026-12-04).

## Branch model as of 2026-12-03

Two permanent branches: `main` (`be23501` at consolidation; README-001 later moved
it to `0ab1538` with a README-only change) is the stable release line and was not
changed by consolidation; `development` (`d61db95` at creation, then consolidation
documentation and the WIN-001-C2 implementation `907032a`) is the consolidated
active implementation. All
previously separate development, integration, investigation, documentation,
testing and fix branches were verified ancestors of `d61db95` and retired from
origin after publication. Their commit IDs remain valid and reachable from
`development`; link them as pinned commits, not branches. Temporary `feature/*` or
`fix/*` branches are allowed for isolation or concurrent agents and are deleted
after reviewed integration. Promotion to main requires explicit authorization.
Rules: [AGENTS](../AGENTS.md#permanent-branch-model); inventory and ancestry
results: [BRANCH_AUDIT](./reference/BRANCH_AUDIT.md#consolidation-2026-12-03).

## Verified baseline and branches

Shared baseline at this record: `origin/main` = `be23501` (reconciliation
corrections delivery, after `c53ea31`). Phase 1 diagnostic `e9d0ebd` is an
ancestor of main. `origin/development` reaches `77f65de` (created at `d61db95`,
followed by the consolidation documentation commit) contains the integrated Phase 1,
Phase 2, measurement-age, low-latency, Phase 3, INT-001, INT-002 and WIN-001
work. WIN-001-C2 adds implementation `907032a` (DXGI workload runtime correction,
D3D contract checks, script discovery fixes, graphics smoke and incremental
packaging) on `development`; it is not merged to main. WIN-001 C3–C6 and the
C6F/C7/C8 integration continue on `development`
(`d4e50a9`, `57e678c`, `598f3b9`), and WIN-001-C9 adds the diagnostic restart-stop
classification on `development`; none is merged to main. The exact published
documentation head is recorded in
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md#win-001-c2-workload-runtime-correction-2026-12-03).

INT-001 delivered `integration/telemetry-controller` (now retired) from main
`be23501`, with
merge commits `74ac748` (age fix `789e254`, containing Phase 2 `2e2ef97`) and
`82399a1` (low-latency `bd7c4f4`), documentation `3423ea4`, and delivery record
`dfd912d`. INT-002 continues on that branch: claim `7fe1593`, Phase 3 merge
`1d5f220`, reconciled contract `302a82c`, followed by documentation `2e4c564`, the independent-review
corrections `cb4b338`, review documentation `8eb3997` and this record commit.
The branch was published on origin and never merged to main; its commits are now
reachable from `development`. WIN-001
toolkit preparation continued from `d70a5aa` with diagnostics, launchers and a
transferable package; it is consolidated on `development` and also not on main.
Upstream: `main` `a382695`, `openls-hdr` `ecb34f5` (not integrated). Local backup
refs are provenance, not deliveries.

## Objective and boundaries

Latency-aware adaptive frame generation, with responsiveness, native pacing,
stable capture, and user control ahead of output FPS. The feature includes a
configurable effective-multiplier limit, native-FPS floor, automatic bypass,
recovery hysteresis, rolling measurements, and capture-preserving changes.
Objectives do not establish native support. Production changes require an
authorizing task. Full constraints, ABI/STA rules, and evidence labels:
[AGENTS](../AGENTS.md).

## Current status by phase

Phase 1 diagnostic is merged; Windows capability trials are pending. Phase 2, the
measurement-age fix and the low-latency collector are integrated on
`development` (delivered via the retired `integration/telemetry-controller`). Phase 3 is merged there and its policy
contract is reconciled (INT-002): explicit confirmed/provisional freshness
budgets, protective-only provisional input, post-protection confirmed recovery.
The collector/policy are **not on main** and are not wired to production
native actuation. Phase 4's shadow observer and physical harness are integrated on
`development`; serialized native actuation, Phase 5 implementation and Phase 6
acceptance are not started. The WIN-001 toolkit (controlled
workload, launchers, self-contained Windows package) is prepared on
`development`. The first physical Windows session verified the host and
executables but failed in the pre-correction launcher; WIN-001-C1 corrected it and
the corrected launchers then ran on Windows with exit 0 and 30/30 checks. The next
Windows run then failed in the controlled workload at
`IDXGISwapChain.GetBuffer(1)` (`DXGI_ERROR_INVALID_CALL`) before any telemetry was
collected. WIN-001-C2 corrects the D3D11 FLIP_DISCARD buffer strategy, the context
vtable indices, diagnostics and discovery scripts, and adds a standalone graphics
smoke test. The corrected workload and graphics smoke then passed on Windows; the
first native baseline reached an active callback and stopped at the probe's
fail-closed foreground guard, which WIN-001-C3 now instruments. Counts are
branch-specific, not combined results; see
[VALIDATION](./subsystems/VALIDATION.md). The current progress checklist and its
2026-12-05 evidence are above.

### WIN-001 Windows evidence and C2 correction: 2026-12-03

Actual operator execution on the physical Windows PC (build 26300, Radeon RX 6700
XT, driver 32.0.21045.29003) verified ETW permissions, all 13 x64 executables and
all 272 original package-manifest entries. `Test-Environment.ps1` at toolkit commit
`427f0ab` failed in `Invoke-ToolProcess` (empty `-ArgumentList` and blank exit
codes); direct execution of the four smoke commands returned 0. WIN-001-C1 replaced
the launcher and added a 30-check regression. The corrected C1 package then ran on
Windows with exit code 0 and zero warnings: all 274 manifest entries, all 13
executables, 30/30 launcher checks and 15 Python tests passed.

The next experiment failed before telemetry collection. The controlled workload
exited with code 3:

```
IDXGISwapChain.GetBuffer(1) failed (0x887A0001)
```

`0x887A0001` is `DXGI_ERROR_INVALID_CALL`. WIN-001-C2 identifies the cause: a
`DXGI_SWAP_EFFECT_FLIP_DISCARD` chain exposes only buffer 0 for render-target
access, but the workload pre-created views for every buffer. The D3D11
immediate-context vtable indices were also four slots early and the back-buffer
index used the wrong slot. C2 now uses one buffer-0 view re-bound after each
Present, centralizes verified vtable/contract definitions, adds adapter/feature
level/`GetDesc1`/HRESULT diagnostics, and adds `--graphics-smoke`. It also fixes
Python-alias, unittest-stderr and Steam-registry discovery and adds full and
incremental packages. *Dated correction (2026-12-04):* the corrected workload then
passed the Windows graphics gate (`GRAPHICS_SMOKE=PASS`: D3D11 `FLIP_DISCARD`,
180 frames/3 s, 60 FPS), and the first native WGC baseline reached an active
callback before failing the probe's fail-closed foreground guard. Details:
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md).

### Development phases and reported checks

Reported assertion counts and their reproduction status:
[VALIDATION](./subsystems/VALIDATION.md). Acceptance criteria:
[ROADMAP](./reference/ROADMAP.md).

## Integration priorities and ownership

Keep protective inputs and confirmed recovery evidence distinct. Authorized
order: Phase 2, the age fix and the low-latency collector are integrated (INT-001);
the policy contract is reconciled (INT-002); Windows acceptance runs next and in
parallel; Phase 4 begins only with native evidence, serialized state/manual-stop
design, and agreed response budgets. See
[INTEGRATION](./subsystems/INTEGRATION.md).

Current owners: [ACTIVE_TASKS](./ACTIVE_TASKS.md). An old handoff is not a lock.
Avoid concurrent edits to telemetry contracts, controller/native application, or
shared docs without agreement.

## Environment, commands and Windows handoff

Recorded toolchain: SDK 10.0.404, runtime 10.0.15, Python 3.9.6. Later macOS
audits, including INT-001/INT-002, used SDK 11.0.100 with
`DOTNET_ROLL_FORWARD=Major` because only runtime 11.0.0 is installed; that is not
a reproduction of SDK 10. No SDK pin/package lock exists. Targets: frontend/probe
`net10.0-windows` x64; portable projects `net10.0`; no application packages.
Windows needs x64 .NET 10, Windows 10 build 19041+, compatible GPU/driver, licensed
external engine, and ETW permissions (`asInvoker`). Commands, packaging, and the
Windows checklist: [VALIDATION](./subsystems/VALIDATION.md) and
[PHASE1](./reference/PHASE1.md). Assertion runners use exit codes, not
`dotnet test`. The Win32 probe and synthetic-hotkey smoke test validate neither FG
policy nor capture continuity. Record source/tool/engine versions, OS/GPU/driver/
display, workload PID/HWND/chain attribution, and QPC domain; validate WGC and DXGI
independently.

## INT-002 result: 2026-12-03

Phase 3 (`728bd8b`) was merged and the reconciliation contract implemented under
[D-036](./reference/DECISIONS.md#reconciliation-corrections-2026-12-02) and
[D-037](./reference/DECISIONS.md#int-002-reconciliation-implementation-2026-12-03):

- R-1 and R-3..R-7 are resolved: direct policy-check telemetry reference; the
  holdback is a structural confirmed-latency budget; the confirmed age budget must
  cover holdback + cadence; the provisional budget is explicit; explicit flushing
  is primary with a validated automatic fallback; health/loss publications drain
  before latching/publishing.
- Fresh provisional evidence may protect even over valid confirmed generation, but
  never generates, recovers or raises a target. Recovery requires a new confirmed
  endpoint and a native present after the protective event.
- The independent provisional delivery tolerance (100 ms default) and confirmed
  holdback (1.25 s adapter default) remain separate.

Checks: `153` telemetry, `1370` delivery, `4532` policy, `34` combined; frontend,
probe, policy/integration checks, telemetry-latency, telemetry-perf and the
deterministic `experiments/policy-simulation` build; Windows x64 publish succeeds.
These are managed simulations and packaging checks on macOS, not Windows runtime
evidence. Simulated protective response was 50–175 ms with a valid provisional
view and ~1.5 s confirmed-only under a 1.25 s holdback; recovery was ~1.8 s. Do not
treat those numbers as budgets.

INT-002 changed no production wiring, capture lifecycle or `Lossless.dll`; the
legacy selector remains current application behavior.

### Independent review follow-up: 2026-12-03

An independent review accepted the reconciliation and required three corrections,
implemented in `cb4b338` under
[D-038](./reference/DECISIONS.md#int-002-review-corrections-2026-12-03):

1. Automatic-only ETW delivery (`--flush-ms 0`) is accepted again as a
   confirmed-only diagnostic condition; the provisional view reports
   `AutomaticOnly` with no rate, and the 100 ms tolerance is neither met nor
   widened. The documented flush/buffer/confirmed-delay comparison matrix
   validates.
2. `PolicySettings` now requires the validity horizon to cover
   `MeasurementDelaySeconds + SnapshotSeconds` and the decision budget to fit
   inside `Telemetry.StaleSeconds`; always-stale and unusable-budget configurations
   are rejected while bypass-only and long-window diagnostics stay valid.
3. The protection anchor is the provisional publication's evidence time; repeated
   reads or evaluations cannot advance it, while a new protective publication does.
   Recovery regressions cover overlapping windows, long averaging, zero
   persistence, brief drops, repeated snapshots and settings/target epochs.

Follow-up checks: `153` telemetry, `1396` delivery, `4563` policy, `43` combined;
builds and Windows x64 publish. The simulation adds automatic-only rows (confirmed
protection ~200 ms with no holdback, ~1500 ms with a 1.25 s holdback; a 0 ms
holdback with 100 ms delivery fails closed). Managed simulations only. The content
remains unwired and not on main; WIN-001 Windows execution is the next authorized
work. The toolkit is prepared and corrected on `development` (`d61db95`, C1
launchers verified on Windows, C2 workload correction `907032a`).

## WIN-001 toolkit preparation: 2026-12-03

WIN-001 now has a transferable Windows testing package, prepared on the retired
`testing/win001-toolkit` (content on `development`) from INT-002 head `d70a5aa`. Additions are diagnostic and
packaging only: no native call, no production policy wiring, no capture lifecycle
change and no main merge.

- A controlled D3D11/DXGI workload renders visible animated content, paces
  `Present` against QPC, logs submitted Present start ticks, writes the documented
  `steps.csv` marker contract, and supports configurable FPS steps, short dips,
  complete presentation pauses and approximate CPU/GPU pressure.
- A policy observer runs the reconciled library against real ETW with no engine
  loaded and no settings submitted; its decisions are labelled **desired**, never
  engine behavior.
- PowerShell 5.1 launchers cover environment/manifest verification, engine
  discovery, workload launch, native baseline and capability trials, the telemetry
  flush/buffer/drop/recovery matrix, overhead, managed checks, and sanitized result
  packaging. A passing native baseline gates settings-change trials.
- All 13 tools publish self-contained for Windows x64 into a shared runtime folder
  (79.8 MiB uncompressed, 35.2 MiB ZIP). `PROVENANCE.json` and a SHA-256 manifest
  are generated. Delivery commit `427f0ab`; archive SHA-256 `24609708…95124`.
  Compiled artifacts and results stay ignored.
- Build-host checks (macOS ARM64, SDK 11.0.100 with roll-forward): `153` telemetry,
  `1396` delivery, `4563` policy, `43` combined, `54` probe checks, `48` workload
  timeline/config checks, `9` + `6` Python cases; scripts parse; apphosts are
  x86-64; manifest and ZIP verify. macOS checks are not Windows evidence, and the
  scripts were not executed on Windows.
- Details and entry points: [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md);
  delivery/package metadata: [PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md).

## WIN-001-C2 workload correction: 2026-12-03

Actual Windows execution after WIN-001-C1 passed environment verification (exit 0,
274 manifest entries, 30/30 launcher checks, 15 Python tests) and then failed in the
controlled workload: `IDXGISwapChain.GetBuffer(1)` returned
`DXGI_ERROR_INVALID_CALL` before telemetry collection. No telemetry or native
evidence was produced; both failed baselines are retained.

Root cause: the D3D11 `FLIP_DISCARD` contract exposes only buffer 0 for read/write,
but the workload created render-target views for buffers 0..2. The
immediate-context vtable indices were also four slots early, and the back-buffer
index query used slot 25 instead of 36.

Correction (`907032a` on `development`): a two-buffer `FLIP_DISCARD` chain with one
buffer-0 view re-bound after each Present; verified vtable/descriptor contract in
`D3DContract.cs`; adapter/feature-level/`GetDesc1`/HRESULT diagnostics; a standalone
`--graphics-smoke` mode; Python-alias, unittest-stderr and Steam-registry fixes;
and `--republish` plus an incremental update package that never contains `results/`.

Build-host checks: `102` workload checks, `153` telemetry, `1396` delivery, `4563`
policy, `43` combined; `37/37` launcher checks; PowerShell 5.1 compatibility
analysis with no findings. Full package (274 files) SHA-256
`af0d73569515af6251bf9ac4d7823cc563fa5c8cdea883335404d9820b8f9034`; incremental
update (18 entries, 258,559 bytes) SHA-256
`7309a69f37a0a8ab939c29715a208d357cab3b812f261aa6f088c296a4d3f9cd` against base
`ca3ae2f`. Production wiring, policy, telemetry algorithm and native ABI were not
changed. *Dated correction (2026-12-04):* the graphics smoke and first WGC native
baseline executed on Windows; see the C3 section below. Native settings/adoption
and capture-continuity gates remain.

## WIN-001-C3 native probe foreground correction: 2026-12-04

Operator-reported Windows runtime evidence now exists beyond packaging. The C2
graphics smoke passed (RX 6700 XT, D3D11 `FLIP_DISCARD`, 180 frames/3 s, 60 FPS,
engine DLL `3.2.2.0`). The first corrected WGC baseline
(`20261204-001424-native-baseline-wgc-r1`) saw all 11 exports, `Init` true
(20.19 ms), `ApplySettings` void (0.58 ms), `Activate` true (28.60 ms), and a
callback with `status=2 error=0` for target HWND `394726`/source PID `8752`. It
then aborted in the active focus guard because Win32 foreground was no longer the
target; `UnInit` was clean, the probe/watchdog exited 3, and the workload ran at
60.004 FPS over 661 presents. The suspected engine-output-window foreground is
**not confirmed**.

WIN-001-C3 keeps the guard fail-closed and instruments it. A pure `FocusGuard`
classifier (23 new deterministic cases; `77` probe checks total) records the
requirement, policy, verdict/code and target/foreground/engine/callback facts in
the journal. `--focus-policy strict` remains the default. The opt-in, provisional
`--focus-policy engine-output` accepts only a visible, top-level, engine-host
(probe PID) window that is not the console and is confirmed by
`GetForegroundWindowEx` on the native STA as either the foreground HWND or the
source target. Target closure/ownership changes, callback errors/non-active
states, unrelated applications, cancellation and watchdog termination remain
fatal. Launchers expose `-FocusPolicy` and key the baseline gate by policy.

The two verified local PowerShell patches are incorporated: `LauncherChecks.ps1`
uses `Get-PythonCommand` (37/37 on Windows), and `Ensure-NativeHelpers` compiles a
complete `Win001` namespace with `Add-Type -TypeDefinition`. `Get-PythonCommand`
also resolves `python3`/`python` on non-Windows build hosts to preserve the
cross-platform launcher regression.

Windows delivery observations were also reported: with 20 ms flushing, 64 KiB
buffers and a 1250 ms holdback over 50 s, confirmed median was 60 FPS (`1874`
healthy, `1816` confirmed, `1865` provisional available) and `2997`
event-to-callback samples had median 32 ms/p95 42/p99 45/max 46.7958 ms with zero
ETW/queue loss or late deliveries. Automatic-only rejected one late event at
1250 ms (max 1991.7483 ms) and one at 2500 ms (max 2835.0625 ms), with zero
ETW/queue losses; 2500 ms exceeds the default 2 s freshness horizon and is
diagnostic only. Production tolerances are unchanged and Q-024 remains open.
Details: [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md),
[TELEMETRY](./subsystems/TELEMETRY.md#windows-delivery-evidence-reported-2026-12-04).

Implementation is `6aeb690`; the package source commit is `0dac301` (packaging
label/option normalization) on `development`. C3 complete package: 274 files,
ZIP SHA-256
`147671f206b12607561595a7d3995216b3cf4ce6dba182df32dc67f9f4a5ac36`; incremental
update against exact base `907032a`: 18 entries, SHA-256
`9f307bdb2aacb27c119847ee69081977774730c2d509a84bb6ac1edb9f8efb43`.

*Dated correction (2026-12-04):* the C3 probe and `-FocusPolicy` launcher wiring
did execute on Windows in the `0dac301` package. Environment verification passed
(274 manifest entries, 37/37 launcher checks, 15 Python tests, 77 probe checks,
102 workload checks, `GRAPHICS_SMOKE=PASS`). Strict WGC baseline
`20261204-010200-native-baseline-wgc-r1` then produced the precise transition:
about 4.5 ms after `Activate` returned true, target HWND `1705782`/PID `11856` was
valid and visible, the callback was `status=2 error=0` for it, engine
`GetForegroundWindowEx` resolved that exact target, but Win32 foreground was HWND
`0` with no window. `UnInit` was clean and the probe/watchdog exited 3. This rules
out using the engine-output policy to repair a null foreground; it is not evidence
of an engine-owned output window. WIN-001-C4 addresses the transient-null case.

## WIN-001-C4 post-activation focus settlement: 2026-12-04

WIN-001-C4 adds a bounded, fail-closed settlement diagnostic to
[experiments/native-fg-probe](../experiments/native-fg-probe/README.md#bounded-post-activation-focus-settlement)
on `development` from start `1aa260e`. A pure
[FocusSettlement.cs](../experiments/native-fg-probe/FocusSettlement.cs) classifier
turns each sample into continue/settled/abort; [Program.cs](../experiments/native-fg-probe/Program.cs)
owns the clock and journal.

- After the initial `Activate` returns true and the matching active callback is
  observed, sample every 15 ms for at most 250 ms. Continue only while Win32
  foreground is null, the target is still owned by the expected PID, the callback
  is active/error-free for it, and the engine resolves the exact target.
- Any actual foreground ends settlement and is evaluated by the unchanged
  `FocusGuard`, preserving strict and opt-in engine-output identity checks.
  Unrelated apps, target-PID siblings, the console, engine disagreement/query
  failure, target closure/ownership changes, callback errors/non-active states,
  cancellation and watchdog termination abort immediately. A null foreground at
  the deadline aborts with `settlement-timeout`; sustained null is never accepted.
- Settlement never submits settings and runs once per initial activation, never
  during an ordinary active phase. Restart is a separate control: its
  post-activation waits are ownership-only and do not reuse the grace.
- `focus_settlement_begin`/`focus_settlement` records log every transition and the
  terminal outcome with elapsed/activation-age milliseconds and the same
  identity facts as `focus`.

Checks: `99` probe (22 new; the OS run of the C3 package reported 77), 102
workload, 153 telemetry, 1396 delivery, 4563 policy, 43 combined, 37/37 launcher,
9 `test_analyze.py` and 6 present-summary Python cases; frontend, probe and x64
publish succeed on the macOS build host. These are managed checks, not Windows
settlement evidence; C4 has not run on Windows. No production wiring, ABI,
telemetry or tolerance change and no main promotion. Package `f2a2d72`: complete
ZIP SHA-256
`631f643c7b94ea5937db7f2073368df1732c59c6122a418ddd2e482adc185e89`; update ZIP
SHA-256 `5c0fe1c2cca7c453d773d25efb8995718d0f7874eff41024aefa03a8a8de6394`
against exact base `0dac301`. Details:
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c4-post-activation-focus-settlement-2026-12-04),
[D-041](./reference/DECISIONS.md#post-activation-focus-settlement-2026-12-04),
[handoff](./history/PROGRESS_ARCHIVE.md#win-001-c4-post-activation-focus-settlement-2026-12-04).

## WIN-001-C5 telemetry marker file sharing correction: 2026-12-04

The C3 package `0dac301` ran the telemetry flush/buffer matrix on the physical
Windows host. Two staged C3 20 ms baselines passed (plus one prior C2 baseline).
An operator-run official engine reference confirmed 60 native / 120 output FPS,
26,501 foreground samples with zero nulls, and output-window creation/destruction;
it did not independently measure output frames or latency. Every completed matrix
job (15 runs: flush 10/20/50/100 ms at 64 KiB and 20 ms at 4 KiB, three repetitions
each) exited `2` even though collection succeeded in the example inspected (`908`
healthy rows, `803` valid confirmed rows). The remaining jobs were interrupted and
are not passing evidence.

The failure is a Windows file-sharing conflict in analysis, not telemetry loss.
`telemetry-latency` and `policy-observer` read the workload's live `steps.csv` with
`File.ReadAllLines` (read-only share mode) while the workload keeps it open for
append with `FileShare.Read`; the read is rejected as "used by another process".
Each consumer also re-read its own CSV while its writer handle was open, which has
the same conflict after the marker read is fixed. The manual documented procedure
of waiting for the workload to exit never applied: the launchers stop the workload
only after the consumer exits, and the consumer analyzes before exiting.

WIN-001-C5 adds [StepMarkerFile.cs](../experiments/shared/StepMarkerFile.cs), a
shared reader that opens `FileShare.ReadWrite`, parses only newline-terminated
records, reports and ignores one partially written trailing record, and preserves
fail-closed validation (header, 1..4096 markers, field count, direction, finite
positive threshold, consumer QPC bounds, strictly ascending). It also adds
[EvidenceLines.cs](../experiments/shared/EvidenceLines.cs) for each consumer's own
flushed CSV. Both consumers call the shared parser; the recording-window check and
the positive-QPC/no-upper-bound check are passed as parameters, so eligibility
rules are unchanged. There is no telemetry policy/threshold change, no production
wiring, no ABI change and no change to the C4 focus settlement logic.

Checks: `37` new portable marker checks plus `153` telemetry, `1396` delivery,
`4563` policy, `43` combined, `102` workload, `99` probe, `9` `test_analyze.py` and
`6` present-summary Python cases. The concurrent writer/reader regression fails on
Windows with the previous read-only share mode; on macOS the share mode is not
enforced, so the same case there validates snapshot and partial-record handling
only. Windows matrix reruns remain the coordinator's next gate. Implementation/package
source commit `c08e3cd`: complete package `278` files, ZIP SHA-256
`4a4a847428aaf3dada6411be9b81348ae1ecfaf6667815a136a8e8c282b6c61d`; incremental
update against exact C4 base `f2a2d72` SHA-256
`5f6740e7500308f4e7feda5f491d75775b5a1e184173e5d8560290f8e7e96f71`. Package
details:
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c5-telemetry-marker-file-sharing-correction-2026-12-04);
handoff:
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md#win-001-c5-telemetry-marker-file-sharing-correction-2026-12-04).

## WIN-001-C6 native capability launcher journal correction: 2026-12-04

The C4 package `f2a2d72` ran the native capability launcher on the physical Windows
host. Strict WGC baseline `20261204-012156` recorded a null Win32 foreground at
3.4 ms, a verified probe-owned `LosslessScaling` foreground at 19.9 ms and failed
strict closed; the opt-in engine-output baseline `20261204-012513` passed the
probe/watchdog gate (30 s, `2699` presents, ~60.002 FPS, clean shutdown) without
independent output/content proof. Capability run `20261204-012751` failed
pre-activation when an operator Windows menu took the foreground; the repeat
`20261204-013048` produced a healthy journal (exit 0, watchdog 0, two identical
`ApplySettings` returns at 0.0048 ms and 0.0128 ms, active callback then `off`,
clean `UnInit`, `journal_end` `droppedRecords` 0).

Both capability launcher runs aborted after the probe exited. The first error was a
strict-mode missing property; the second aborted in the same analysis path.
Source review against the actual JSONL found that `Get-ProbeJournalStats` read the
engine version from `data.version.FileVersion` (the session record carries
`data.FileVersion`, so strict mode terminated) and that `Completed` compared the
last record with `session_end` although a healthy journal ends with the flat
`journal_end` record. The remaining collection path (generic `List[object]` piped
through `Where-Object`/`Group-Object`/`@(...)`) is replaced with `ArrayList`,
explicit `ToArray()` and indexed loops.

WIN-001-C6 makes the reader total and fail-closed (missing/unparsable/duplicated/
truncated records, records after `journal_end`, dropped records, non-zero session
exit, false `uninitReturned`, failure/cleanup/cancelled records, callback errors,
call exceptions, calls without `call_end`), cross-checks the session engine hash,
trial, focus policy, HWND and PID against the launcher's own engine/workload, adds
`Get-WatchdogStats` structure validation plus probe/watchdog exit agreement, keeps
per-trial evidence for failed trials, writes a session summary even when the gate or
workload startup fails, validates the recorded gate's `ok`/capture/engine
hash/policy/24 h freshness, and exits non-zero for a failed session or zero executed
trials. No probe, `FocusGuard`/`FocusSettlement`, policy, telemetry, ABI, capture or
production code changed.

Checks: `93` new journal/watchdog fixture checks plus `99` probe, `102` workload,
`37` marker/reader, `153` telemetry, `1396` delivery, `4563` policy, `43` combined,
`37/37` launcher, `19` scripts parsed, `9` `test_analyze.py` and `6` present-summary
Python cases. A temporary macOS stub harness exercised the launcher control flow
(pass, failure, truncation, engine mismatch, dropped records, watchdog truncation,
exit disagreement, gate reuse/rejection, zero trials). These are not Windows
PowerShell 5.1 or native results. Implementation/package source commit `d914cca`:
complete package `293` files, ZIP SHA-256
`ba0d89d9b580a181886805ac88c291083d24f81080f2592ca0e70e60c7daf2bc`; incremental
update against exact C5 base `c08e3cd` SHA-256
`561a7e41838d78b95db86394119595aa646525eed77b9c26e2a05b37bcddb658`. Package
details:
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c6-native-capability-launcher-journal-correctness-2026-12-04);
handoff:
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md#win-001-c6-native-capability-launcher-journal-correction-2026-12-04).

## WIN-001-C6 follow-up/C7/C8 consolidated integration: 2026-12-04

Base/start: `bb5b4e2`; package base/verified binaries: `d914cca`. Implementation
commits on `development`: `d4e50a9` (C6 follow-up), `57e678c` (C7 matrix
reporting), `598f3b9` (C8 overhead validation). No `main` change, no production
integration and no telemetry/policy/native/capture/ABI change.

**C6 follow-up.** `Test-NativeBaseline.ps1` read `$watchdogPath` without assigning
it, so `Set-StrictMode -Version 2.0` turned the first baseline analysis into a
missing-variable exception after the probe had already run. The sidecar path is now
initialized from `$probeOutput` before `Get-WatchdogStats`. `LauncherChecks.ps1`
adds a static AST regression that requires a preceding assignment for any
`Get-WatchdogStats` argument in both native launchers (46 launcher checks total).
The coordinator's Windows PowerShell 5.1 local runs with the fix at `d914cca`:
strict WGC baseline `20261204-022703-native-baseline-wgc-r1` (`ok=true`, probe 0,
watchdog 0, complete journal), noop capability `20261204-022748-native-capabilities-wgc`
and target capability `20261204-022920-native-capabilities-wgc` (one executed
trial, zero failures each). Evidence is in the ignored
`artifacts/win001-evidence/d914cca-watchdog-local` staging area (originally
`/Volumes/Main-Data/OpenLS/results/d914cca-watchdog-local`). Passing schedules do
**not** verify native settings adoption or visible content.

**C7 telemetry matrix reporting.** The reviewed patch is applied per
`artifacts/c7-reporting-review/patch/INTEGRATION.md`: new
`TelemetryMatrixReporting.ps1`, portable checks, exit harness, C5-shaped and
edge-case fixtures; `Test-TelemetryLatency.ps1` now groups flush and buffer runs
independently, keeps collection exceptions and missing/invalid response artifacts
in every denominator, preserves eligibility/measurement/unobserved counts, applies
the 20/100/1000 sample rule, and exits nonzero on reporting failure. The
coordinator explicitly approved fail-closed missing/invalid responses (D-043).
Checks: `126/126` reporting checks, `19/19` stubbed end-to-end assertions and six
detected mutants on macOS PowerShell 7.7.0. C7 has **not** run on Windows
PowerShell 5.1 and no real Windows matrix has been executed.

**C8 overhead validation.** The reviewed `Test-Overhead.ps1` patch plus
`OverheadSupport.ps1` and `17` portable checks are integrated. The launcher
computes/bounds the workload duration, requires the target to stay alive at
settling and around each collector, and requires an integer exit code, readable
summary, finite/in-range values and integer byte counts covering the requested
duration. A failure writes `status: failed` and exits 1. The reported physical
45 s + 45 s run exited 0: workload `15.093 s` / `15.32%` of one core; telemetry
`45.003 s` / `16.28%` / `46.5 MiB` peak; observer `45.019 s` / `1.08%` /
`39.8 MiB`. This is diagnostic overhead, not a production budget. Evidence is in
the ignored `artifacts/win001-evidence/d914cca-c8-local` staging area (originally
`/Volumes/Main-Data/OpenLS/results/d914cca-c8-local`). C8 checks pass on macOS and
on the coordinator's Windows PowerShell 5.1 run.

**Build-host checks (macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`,
not the recorded Windows SDK/runtime).** `openls` builds with 0 warnings/0 errors;
`probe` builds with one pre-existing CS8632 nullable-annotation warning. Managed
suites: `99` probe, `102` workload, `37` marker/reader, `1396` delivery, `4563`
policy and `43` combined. PowerShell 7.7.0: `93` journal, `46/46` launcher,
`126/126` matrix reporting, `17/17` overhead, `24` scripts parsed. Python: `9`
`test_analyze.py` and `6` present-summary cases. These are macOS/managed results;
they do not establish Windows runtime behavior, PowerShell 5.1 parity, ETW, GPU,
capture continuity or input latency.

**Packages.** Built from a detached clean worktree at `598f3b9`
(`workingTreeDirty: false`) reusing the verified `d914cca` Windows x64 binaries
(`publishPerformed: false`). Complete package: `301` files, 80.3 MiB, ZIP
`37,091,409` bytes, SHA-256
`49c033d9943f22fb1b271a06a65f9b42038efcc1ba474043d0b4bf66660f6b82`. Incremental
update against exact base `d914cca`: `19` changed files, `89,370` bytes, SHA-256
`2f4af77b961cf35405c5c9834b51b7605c8170278d2d64e3893eda112ea6eba6`; no
`results/` paths. All `301` manifest hashes verify; extracting the update over a
copy of the base reproduces every complete-package hash (0 differences); no
`Lossless.dll` or PDB is packaged. Staged without overwrite in the shared builds
directory as `win001-toolkit-598f3b9.zip` and
`win001-toolkit-update-598f3b9.zip`.

**Next.** Run the C7 checks and a real matrix on Windows PowerShell 5.1, then the
C6/C7 environment entry point and the strict WGC/DXGI baseline/capability matrix.
C6 native settings adoption/content and C7 real Windows behavior remain
unverified. Details:
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c6-follow-upc7c8-consolidated-integration-2026-12-04);
handoff:
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md#win-001-c6-follow-upc7c8-consolidated-integration-2026-12-04).

## Evidence vocabulary

Definitions: [AGENTS](../AGENTS.md#evidence-standards). Never promote a report or
simulation to runtime-verified without the stated Windows/engine conditions.
