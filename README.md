# OpenLS

> [!WARNING]
> **Active development — incomplete software.** The inherited Lossless Scaling
> frontend is buildable and usable, but the fork's new latency-first adaptive
> controller is **not ready**. Native capability, healthy Windows telemetry,
> physical shadow-policy validation, output acquisition and configuration remain
> unfinished or unverified, and no public release exists. Higher output FPS is not
> evidence of lower input latency.

**Latency-first adaptive frame generation for Windows**, built on the native
engine that ships with
[Lossless Scaling](https://store.steampowered.com/app/993090/Lossless_Scaling/).

OpenLS is a zero-dependency command-line frontend for Lossless Scaling. It talks
straight to the native engine (`Lossless.dll`) that ships with the app, so you get
frame generation and scaling from a global hotkey without the WPF window. It is an
independent, MIT-licensed fork of
[Jossec101/openls](https://github.com/Jossec101/openls); the original code, design
and documentation stay credited and the license is unchanged.

The project has two complementary objectives: latency-first adaptive frame
generation, and an ongoing experiment in fully AI-driven software engineering
under human direction.

> **You need a legitimately purchased, installed copy of Lossless Scaling.**
> OpenLS does not include, redistribute or modify `Lossless.dll`; it loads the
> one from your install. It is an independent project and is not affiliated
> with or endorsed by the developer of Lossless Scaling.

## Development philosophy: 100% vibe-coded

This fork is deliberately and permanently **100% vibe-coded**. The human
maintainer sets the vision, feature requirements, priorities, testing strategy and
engineering decisions; AI agents implement, architect, debug, document and review.
I make no claim that the AI-generated code is my own handwritten work, and this
project is not intended to move toward conventional manual development. This is
not concealed, downplayed or apologized for: it is an intentional part of the
project and an ongoing experiment in what human-directed, multi-agent AI software
engineering can accomplish.

The designation covers how **this fork** is developed, not the original upstream
project. [Jossec101/openls](https://github.com/Jossec101/openls), its code and its
contributors keep full attribution and credit; the MIT license and upstream
history are preserved.

Being fully AI-driven is not a claim of reliability. AI-generated implementations
are still subject to regression testing, independent review and real-world
validation, and this repository separates source-verified behavior, simulated
checks, reported results and Windows runtime evidence instead of treating
generation as proof. Untested behavior is unverified regardless of who or what
wrote it.

## Status

`main` is the stable **inherited frontend baseline**, not a new fork release.
`development` (this branch) is the active implementation branch and the base for
new work. The inherited frontend — automatic LSFG3 adaptive/fixed selector, ETW
present-rate readout, WGC/DXGI capture choice and startup registration — builds
and runs. The latency-first controller that would apply this fork's policy is not
ready and is not wired to native actuation.

Controlled Windows execution has happened on `development`: WIN-001 toolkit
stages, a `21/21` telemetry matrix, a reference-playback source-only visual smoke,
and a first-fault diagnostic Disabled/Enabled stable-45 pair. The diagnostic
package's deterministic suites pass on the build host (`42 + 71 + 124`) and are
reported passing under Windows PowerShell 5.1 at `053049`; the physical pair is
`0/2` acceptance. Internal self-contained Windows x64 diagnostic/test packages
have been built from pinned commits, but they are **not public releases**, and this
README links no download. There is still no native capability matrix, healthy
physical shadow-policy run or acquired output pixel. Details:
[PROJECT_STATE](docs/PROJECT_STATE.md#recent-verified-results-2026-12-05-and-2026-12-06) and
[BRANCH_AUDIT](docs/reference/BRANCH_AUDIT.md).

## Project progress

Granular milestones, not a completion percentage. **design** = architecture or
specification only; **managed** = portable build-host checks; **physical** =
Windows/engine/GPU runtime; **isolated** = outside `development`; **integrated** =
on `development`. A checked box is supported by the linked evidence; an unchecked
box is open or blocked.

### Native research

- [x] Recover the 11-export Cdecl ABI, 9-argument status callback and
  STA/OLE/message-pump requirement (source-verified; [ABI](#the-cores-abi)).
- [x] Isolated Phase 1 frame-generation probe: serialized STA calls, paired
  trials, process watchdog and JSONL instrumentation (managed, isolated;
  [PHASE1](docs/reference/PHASE1.md)).
- [x] WIN-001 controlled Windows toolkit: DXGI workload, foreground/settlement
  diagnostics, journal reader, telemetry matrix and overhead checks (managed
  harness plus reported Windows PowerShell 5.1 stages;
  [WIN-001](docs/reference/WIN001_TOOLKIT.md)).
- [ ] Per-operation native capability matrix — target, fixed multiplier, mode and
  FG type; FG off versus multiplier one; accepted ranges, acknowledgment and
  capture rebuild — **blocked**: Windows trials reached active status but produced
  no accepted per-operation capability evidence
  ([ROADMAP](docs/reference/ROADMAP.md#phase-1-establish-native-capabilities)).
- [ ] C11F restart-stability diagnostic verified on Windows for the current
  bytes — **not executed**; corrected package staged, no native grant. C10's
  single-sample classifier is superseded.

### Telemetry

- [x] Portable telemetry core: monotonic windows, immutable snapshots,
  health/freshness/warmup/attribution, provisional versus confirmed views
  (managed, integrated; [TELEMETRY](docs/subsystems/TELEMETRY.md)).
- [x] Low-latency ETW collector: timed flush requests, dedicated drain, bounded
  ownership and shutdown (source-verified, integrated; Windows delivery observed,
  acceptance blocked; [PHASE2](docs/reference/PHASE2_TESTING.md)).
- [x] Windows telemetry matrix: `21/21` runs exit 0 across flush/buffer variants
  (reported Windows runtime, results outside Git;
  [record](docs/history/STATE_DETAIL_2026-12-05.md#telemetry-matrix-follow-up-2026-12-04-source-27d186d)).
- [x] `--etw-first-fault` opt-in bounded first-fault diagnostics integrated at
  `9880fe6`; `148` managed checks and Windows x64 cross-build 0 warnings/0 errors
  (managed/integrated; [record](docs/PROJECT_STATE.md#first-fault-diagnostic-s2-qualification-9880fe6-app-f9ad474-harness)).
- [x] First-fault diagnostic S2 qualification package `...-9880fe6-r3`:
  `571/571` payload manifest and deterministic `42/42` + `71/71` + `124/124`
  suites; reported Windows PowerShell 5.1 pass at `053049` (isolated package;
  deterministic suites only, [record](docs/PROJECT_STATE.md#first-fault-diagnostic-s2-qualification-9880fe6-app-f9ad474-harness)).
- [ ] First-fault physical stable-45 Disabled/Enabled pair accepted — **not
  passed**: `0/2` acceptance with pair comparability `1/1`; the Enabled trial
  recorded `EventsLost=8` and the firing cause is not established.
- [ ] Windows telemetry acceptance — duplicate counting, drop/loss diagnosis,
  provisional timing and cost budget — **blocked**: the `20261205-030849` retest
  failed with `35/35` `EventLoss` and no Running decision; the earlier
  `20261205-024630` run failed identity and measurement gates. The Enabled
  diagnostic trial recorded `EventsLost=8`, and the first-fault reservation is
  ~`522 ms` before a later callback without proving the root cause.
- [ ] Preactivation telemetry correction integrated — **isolated under review**:
  rebased patches and an observer-only package are staged at `9880fe6`; the
  engine-free observer lost `32` events in its first query (`30.6742 ms`, exit 4)
  and the correction has no Windows acceptance run
  ([status](docs/history/STATE_DETAIL_2026-12-05.md#isolated-prototypes-and-preactivation-status-2026-12-05)).

### Responsiveness policy

- [x] Pure policy: maximum multiplier cap, native-FPS floor and bypass,
  asymmetric hysteresis/persistence/dwell, rolling averaging and
  protective-only provisional input (managed, integrated; `4563` policy
  assertions; [POLICY](docs/subsystems/POLICY.md)).
- [x] Shadow-only `--fg-shadow` evaluator and deterministic ordering checks
  (managed, integrated; never actuates; [shadow output](#shadow-only-policy-output)).
- [x] S2 physical shadow harness corrections at `f9ad474`; Windows PowerShell 5.1
  `42/42` + `71/71` (reported; harness only, no adoption inference;
  [result](docs/history/STATE_DETAIL_2026-12-05.md#s2-harness-windows-powershell-51-result-2026-12-05)).
  The R3 first-fault diagnostic runner preserves those harness bytes and adds a
  `124/124` diagnostic suite; its Windows PowerShell 5.1 run is reported at
  `053049` ([record](docs/PROJECT_STATE.md#first-fault-diagnostic-s2-qualification-9880fe6-app-f9ad474-harness)).
- [ ] Shadow policy observed on a healthy Windows workload (stable-45/60,
  drop/recovery, manual stop) — **not passed**: the earlier stable-45 run failed
  identity and measurement gates; the retest failed with `EventLoss` and no
  Running decision; the latest Disabled/Enabled diagnostic pair is `0/2`
  acceptance (`EventsLost=8` in the Enabled trial).
- [ ] Phase 4 serialized controller/actuator — **not started**; depends on the
  native capability matrix and healthy physical policy evidence
  ([ROADMAP](docs/reference/ROADMAP.md#phase-4-serialize-state-and-apply-supported-changes)).

### Native integration

- [x] Preserve the STA/OLE/message-pump core owner, Cdecl ABI and
  manual-stop/shutdown precedence (source-verified, integrated;
  [CoreThread.cs](openls/CoreThread.cs)).
- [x] Legacy `AutoFrameGen` adaptive/fixed selector remains the default behavior
  (inherited; it is not the new responsiveness policy;
  [automatic mode](#automatic-lsfg3-mode)).
- [x] S2 shadow observer integrated at `4a920f7`; harness corrected at `f9ad474`
  (managed plus the Windows result above;
  [record](docs/history/STATE_DETAIL_2026-12-05.md#phase4-s2-physical-retest-evidence-and-five-finding-harness-correction-2026-12-05)).
  The R3 first-fault diagnostic stage is an isolated overlay on those bytes, not
  a production integration.
- [ ] Native settings adoption verified — an accepted call or active status is
  not adoption — **blocked** on the capability matrix.
- [ ] Seamless FG bypass and live target/multiplier updates without restarting
  capture — **blocked**: engine capability unverified; the current switch is a
  toggle-cycle.
- [ ] Capture-preserving runtime switching — **blocked** by the same native
  capability gap.

### Independent output verification

- [x] Reference-playback package: `239/239` manifest entries and `5/5`
  raw/PGM/RGBA CPU export parity (verified package;
  [record](docs/history/STATE_DETAIL_2026-12-05.md#reference-playback-stage-a-and-b-2026-12-05)).
- [x] Source-only playback visual smoke `20261205T041245`: exit 0, complete
  13-record journal and `7/7` archived hashes (operator-confirmed; **no acquired
  pixels or adoption**;
  [record](docs/history/STATE_DETAIL_2026-12-05.md#reference-playback-stage-a-and-b-2026-12-05)).
- [ ] Isolated image-acquisition prototype reviewed and integrated — **in
  progress**: a source-only calibration runtime resolves the used source-level
  DXGI/D3D11 ABI from official headers, passes `80` deterministic checks and a
  `196`-file publish; capture is absent, no Windows native run occurred and
  pre-transfer engine-output access remains unknown
  ([status](docs/PROJECT_STATE.md#acquisition-calibration-runtime-and-handoff)).
- [ ] Capability manifest v2 (schema, encoding, authorization and evidence)
  reviewed and integrated — **in progress**: the review accepts design validation
  with four corrections and twelve host/integration gates; `838` cases and `25/25`
  mutants pass, production authority remains closed and nothing is integrated.
- [ ] Physical pixel acquisition with calibrated timing/photometry,
  output-FPS/pacing and input-latency measurement — **blocked**: no acquisition;
  output FPS is a present-rate estimate, not latency proof.

### Configuration and release

- [x] Phase 5 configuration design: model, validation, atomic snapshots, CLI/UI
  surface and migration plan (**design only**, isolated;
  [CONFIGURATION](docs/subsystems/CONFIGURATION.md#proposed-phase-5-contract)).
- [ ] Configuration implementation: finite/bounds/units/integer/cross-setting
  validation, initial target propagation, immutable published snapshots — **not
  started**.
- [ ] Runtime policy reconfiguration without capture restart — **not started**
  ([ROADMAP](docs/reference/ROADMAP.md#phase-5-add-startup-and-runtime-configuration)).
- [x] Development/testing Windows x64 builds succeed with 0 warnings/0 errors;
  internal self-contained diagnostic/test packages exist for `9880fe6`,
  `4a920f7`, `f9ad474`, the R3 first-fault diagnostic stage and playback
  `d630bfe` — **internal only**.
- [ ] Public release: signed or documented downloadable build — **not started**;
  `main` is the inherited baseline, not a new release.
- [ ] Phase 6 acceptance: WGC/DXGI separately, focus/closure/hotkey/ETW
  termination/shutdown and measured budgets — **not started**
  ([ROADMAP](docs/reference/ROADMAP.md#phase-6-validate-and-release)).

## Why responsiveness, not maximum output FPS

Generated frames raise the output present rate, but interpolation cannot create
input information and it adds output latency on top of the game's own frames. A
higher FPS counter is not evidence of lower input latency. OpenLS therefore
optimizes for responsive native pacing: keep the game's own frame rate high,
engage generation only when it helps, and stop generating rather than sacrifice
input responsiveness.

The fork's product objectives follow from that. All are **objectives, not shipped
automatic control**:

- a configurable **maximum effective multiplier** — a cap, not a promise that the
  engine accepts the value;
- a configurable **minimum native-FPS floor** with automatic frame-generation
  **bypass** (bypass is separate from turning capture off);
- configurable **hysteresis**, recovery persistence and minimum dwell;
- **rolling native-FPS averaging** with explicit validity and freshness;
- **capture-preserving runtime switching** once native capability is verified.

The policy library models these decisions with deterministic checks, but the
application does not apply them. Native acceptance, live updates, seamless
bypass, fractional or odd effective multipliers, and a smoother output-pacing
curve are unverified or future work and depend on engine capability that has not
been established. No measured input-latency budget and no generated-output
validation exist, so neither is claimed.

## What this branch adds

The inherited frontend, shared with `main`, still provides:

* **Automatic LSFG3 mode.** Estimates the game's process present rate and switches
  between adaptive and fixed frame generation: below 60 fps the core runs
  fixed x2 (or x3 when x3 still fits under the target refresh), at or above it
  adaptive to your target. On by default, fully tunable.
* **Live FPS readout.** Native/output process present-rate estimates and their
  measured ratio, from Windows DXGI present events, plus explicit measurement
  health.
* **Capture API from the command line.** WGC by default, DXGI or GDI on request.
* **Run at sign-in.** One flag registers it under the per-user Run key, another
  removes it.

`development` adds:

* **Measurement health.** Confirmed snapshots carry validity, freshness, warmup
  and attribution state; unknown telemetry is never treated as zero. The portable
  aggregation and freshness logic are validated by deterministic simulated-stream
  checks on macOS — that validates math and state, not Windows ETW delivery.
* **`--fg-shadow`.** A separate observe-only policy evaluator logs the decision it
  would make from telemetry snapshots. It never applies a profile, changes an
  active mode or touches capture, and reports native capability `unknown`,
  submission `NotAttempted`, adoption `Unknown`.
* **`--etw-first-fault`.** Opts an ordinary run into a bounded, best-effort
  first-fault diagnostic journal on stderr. It adds no recovery, does not clear a
  loss latch and does not change measurement validity or control behavior. It is
  a diagnostic aid, not a Windows-qualified feature; see
  [TELEMETRY](docs/subsystems/TELEMETRY.md#first-fault-diagnostics-opt-in).

The inherited automatic selector (`AutoFrameGen`) is a different mechanism and
remains enabled by default; its profile actions are not represented by shadow
logs. Use `--no-auto-fg --fg-shadow` to observe the policy without that separate
selector. The manual hotkey still makes native calls, so this is not a
no-actuation process.

Application reporting is on stdout; argument errors and the opt-in
`--etw-first-fault` diagnostics use stderr. No GUI, no data upload, no network,
no NuGet packages, no configuration files. FPS measurement is local ETW only;
nothing is uploaded.

New contributors and agents start with the [documentation index](docs/INDEX.md),
[project state](docs/PROJECT_STATE.md), [active tasks](docs/ACTIVE_TASKS.md), and
[agent workflow](AGENTS.md). Load subsystem/reference docs only as routed.

## Requirements

* Windows 10 build 19041 or newer (the same floor the app enforces), x64.
* Lossless Scaling installed (Steam). `Lossless.dll` is auto-discovered by
  walking up the directory tree from the executable, or via `--dll` / the
  `LS_INSTALL` environment variable.
* [.NET 10 SDK](https://dotnet.microsoft.com/download) to build. The build is
  offline; there are no package references.
* Close the original Lossless Scaling app first. The core is single-instance.

## Build and run (development/testing)

```powershell
git clone https://github.com/lafiean/openls
dotnet build openls\openls -c Release

# run from anywhere; put the exe under the Lossless Scaling folder or pass --dll
openls\openls\bin\Release\net10.0-windows\openls.exe --dll "C:\Program Files (x86)\Steam\steamapps\common\Lossless Scaling\Lossless.dll"
```

Press **Ctrl+Alt+S** (or your `--hotkey`) with a game focused to engage; press
it again to stop; **Ctrl+C** exits. Illustrative session output follows; Phase 2
telemetry has Windows matrix runs but still lacks acceptance validation:

```
Loaded ...\Lossless.dll - all 11 exports verified.
Core initialized (status listener live).
Windows build >=19041: True | DWM refresh ~144 Hz
GPU adapters (gpuId):
  [0] NVIDIA GeForce RTX 3090
Displays (displayId):
  [0] 3840x2160 (NVIDIA GeForce RTX 3090)
FPS: ETW collection started (window 5s; 20ms flush requests, 100ms confirmed snapshots, experimental 1.25s confirmation delay). native/output = process present-start estimates.
auto-fg: LSFG3 adaptive@144 while source >= 60 fps, else fixed x2 (x3 when x3 fits under the target) | band +/-5 fps, dwell 20s
hotkey engine: RegisterHotKey - active: Ctrl+Alt+S
default profile: scale x1.5 | type off (raw scale) | LSFG3 adaptive (target 144, multiplier x2) | sync default | gsync true | capture WGC | fps counter true | gpu 0 display 0
applying DEFAULT profile, activating on focused window (Game)
[cb] status=2 hwnd=20492 3840x2076->3840x2076 resized=False scale=1.000 err=0
SCALING "Game": 3840x2076 -> 3840x2076 x1.00
native 48.2 fps (Game 1234) | output 96.2 fps | LSFG3 fixed x2 | eff x2.00 | telemetry Running/Valid/Valid
```

### Run at sign-in

```powershell
# publish a single folder, then register it. Every other flag on the line is kept.
dotnet publish openls\openls -c Release -o C:\Tools\openls
C:\Tools\openls\openls.exe --install-startup --hotkey F8 --fg-target 165

# later
C:\Tools\openls\openls.exe --uninstall-startup
```

The entry lands in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (no
elevation), so it also appears under **Task Manager > Startup apps**.
`--minimized` is added automatically so the console sits in the taskbar.

## Options

| Flag | Meaning |
|---|---|
| *(none)* | Register the hotkey, toggle scaling on press, Ctrl+C exits |
| `--dll <path>` | Explicit `Lossless.dll` |
| `--hotkey <combo>` | e.g. `Ctrl+Alt+S` (default), `Alt+P`, `F8` |
| `--capture <dxgi\|wgc\|gdi>` | Capture API handed to the core (default `wgc`). GDI exists in the core's enum but the app never offers it |
| `--install-startup` | Register this exe with every other flag on the line, plus `--minimized`, to run at sign-in; exit |
| `--uninstall-startup` | Remove that registration; exit |
| `--minimized` | Start with the console window minimised |
| `--probe` | Init the core, print adapters/displays/refresh, uninit, exit |
| `--toggle-once` | Init, fire one toggle, wait for a status event, exit |
| `--self-test [ms]` | Normal run; after `ms` (default 2000) inject the hotkey via `SendInput`, then exit: an end-to-end test without a keyboard |
| `--diagnose` | Full triage: who owns the core, elevation, OS build, monitors/adapters, class registration, then an Init probe that reports the core's own HRESULT |
| `--fps-line [ms]` | Log native/output present-rate estimates and health every `ms` (default 1000) while scaling |
| `--fps-dump [s]` | Collect ETW present events for `s` seconds (default 10) and print which providers/event ids arrived and the per-process present rates |
| `--etw-first-fault` | Opt in to bounded first-fault diagnostics on stderr (one first reservation plus eight later records per scope; session plus last eight measurement epochs) |
| `--fps-window <s>` | Full long measurement window, finite 0.1..30 seconds (default 5); unavailable until warmup completes |
| `--auto-fg` / `--no-auto-fg` | Automatic LSFG3 adaptive/fixed selection (default on) |
| `--fg-shadow` | Log policy-only hypothetical decisions; does not disable legacy automatic selection |
| `--fg-target <hz>` | Adaptive target, i.e. the profile's `Lsfg3Target` (default 144) |
| `--fg-threshold <fps>` | Source FPS at or above which adaptive is used (default 60) |
| `--fg-fixed <2\|3>` | Pin the fixed-fallback multiplier (default: chosen automatically) |
| `--no-fg-auto-fixed` | Same as `--fg-fixed 2` |
| `--fg-band <fps>` | Hysteresis band (default 5) |
| `--fg-dwell <s>` | Minimum seconds between switches (default 20) |

### Shadow-only policy output

`--fg-shadow` runs a separate policy evaluator against telemetry snapshots and
logs desired decisions only. It never submits native settings, changes an active
mode, applies a pre-activation profile, or starts/stops capture. Its native
capability remains `unknown`, submission is `NotAttempted`, and adoption is
`Unknown`.

This is additive: legacy `AutoFrameGen` is still enabled by default and continues
to perform its existing automatic profile changes. Those actions are separate
from, and not represented by, shadow logs. For controlled shadow observations
without that automatic selector, pass `--no-auto-fg --fg-shadow`. The manual
hotkey remains available and can still make native calls; the option does not
make the whole application a no-actuation process. Deterministic shadow tests use
fake snapshots and do not load or call the native engine.

The native status callback has no owning PID or callback-origin session token.
Shadow associates a callback with the session and telemetry target generation
current when it is received, then checks the reported HWND. A delayed pre-boundary
callback or same-HWND process reuse cannot be reliably identified; decision logs
are therefore best-effort observations, not evidence of applied settings or a
basis for native control.

The profile applied is the app's stock default with one change, the capture
API: x1.5 scale, fullscreen fit, scaling type off, LSFG3 adaptive to 144 (x2
fixed fallback), sync default, G-Sync on, **WGC** capture, FPS counter on, GPU
and display 0. `--capture dxgi` gives you the app's own default. The full
mapping is in `openls/Profile.cs`.

### First-fault ETW diagnostics (opt-in)

`--etw-first-fault` records the first observed telemetry fault and up to eight
later faults per scope, with a separate session scope and the last eight
measurement epochs. It is diagnostic-only: it never clears a loss latch, never
adds recovery, and never changes health, validity, policy or native behavior.
With the flag absent, no journal is created and the healthy collection path has
no diagnostic allocation.

Records go to **stderr**, not stdout, on a separate bounded worker, prefixed
`etw-first-fault-schema:`, `etw-first-fault-status:`, `etw-first-fault:` and
`etw-first-fault-omitted:`. "First" means producer reservation order, not the
earliest GPU/ETW occurrence; null fields mean unavailable, never zero. The sink
is best effort: a blocked stderr consumer or a stopped worker can lose final
records, and absence of emitted faults is not proof of healthy collection.
Retention is bounded (nine records per scope; at most 81 retained references),
and attempts beyond retention are counted. See
[TELEMETRY](docs/subsystems/TELEMETRY.md#first-fault-diagnostics-opt-in) for the
schema semantics and qualification limits.

## How it works

### Threading

The app calls the core from its WPF UI thread: STA, OLE-initialised, with a
message pump, and marshals every later `ApplySettings` / `Activate` back onto
it. Calling `Init` from a plain console `Main` (MTA, no pump) makes the core
throw a native `winrt::hresult_error`, which surfaces in .NET as an opaque
`SEHException`. `CoreThread.cs` reproduces the original's threading exactly:
one STA thread with a message loop owns the core, and everything else posts
to it. When `Init` does fail, the message carries the core's own HRESULT and
description, recovered with `GetRestrictedErrorInfo` on that thread.

### Hotkey

Primary engine: `RegisterHotKey` on a hidden message-only window owned by the
core thread, so `WM_HOTKEY` is handled by the pump that owns the core.
Fallback: `GetAsyncKeyState` polling (20 ms, edge-triggered) if class
registration or `RegisterHotKey` is refused. The app itself uses a
`WH_KEYBOARD_LL` hook.

### Capture API

`ApplySettings` takes `captureApi` as an int: `0` DXGI, `1` WGC, `2` GDI
(the app's `Profile.CaptureApiEnum`; its combo box lists only the first two).
The app's own tooltip is the best summary of the trade-off: WGC output can be
recorded by any software and is colour-managed by Windows 11's "Automatically
manage color for apps", while DXGI needs OBS game capture and the HDR option
instead; WGC may also perform better when the core runs on a secondary GPU.

### FPS measurement

`Lossless.dll` exports exactly 11 functions and none of them report a
framerate; the status callback carries resolutions and a scale factor only.
So both numbers are measured from outside with a real-time ETW session on
`Microsoft-Windows-DXGI` counting `PresentStart` events (`EtwFps.cs`):

* **native**: presents by the captured window's owning process.
* **output**: presents by *this* process, since the core presents the
  scaled and interpolated frames from inside openls.
* **eff**: output/native ratio over matching valid windows. This is an aggregate
  process estimate, not proof of the multiplier applied or synthetic-frame count.

Notes:

* Keyword `0x2` ("Events"), not `0x1`; event id 42 is `PresentStart`, 43 is
  `PresentStop`, and only 42 is counted so a frame counts once. Verify on your
  own machine with `--fps-dump`.
* An ETW session normally needs administrator rights or membership in
  Performance Log Users. Where it cannot start, openls logs one line and runs
  on with the FPS features (and therefore auto-fg) off; scaling and hotkeys
  are unaffected.
* Each collector owns a unique session and stops only its own handle. Abrupt
  termination may require operator cleanup of that specific orphan; startup
  does not reclaim other sessions by name.
* `native` reads the *window's* owning process. Apps that render in a child GPU
  process (browsers, Electron) show `n/a`. Vulkan and OpenGL titles that bypass
  DXGI are another blind spot. Broader API coverage would need separately
  validated provider parsing; it is not implemented here.

The collector now requests explicit ETW flushes nominally every 20ms and drains
events on a dedicated measurement thread. It publishes confirmed immutable
250ms/1s/5s rolling measurements nominally every 100ms. The console and existing
automatic selector still use the configured long window, with an experimental
1.25s confirmation delay. Default long-window
warmup therefore takes about 6.25s after target binding, plus scheduling delay.
A flush request or publication cadence does not guarantee event delivery or drop detection.
`--fps-window` below one second also shortens the other windows to fit.

A separate provisional API view publishes nominally every 25ms without that
holdback, with explicit delivery uncertainty. Undelivered events can bias it
downward; it is not confirmed FPS and is not used by the existing selector or
console rates. No new protective controller is implemented. Windows delivery
improvements remain unverified. The [latency investigation and standalone Windows
utility](docs/reference/TELEMETRY_LATENCY.md) describe comparisons, diagnostics, and remaining
acceptance tests; diagnostic histograms are disabled normally.

At each read, the console and automatic selector enforce the experimental 2s
freshness limit against the **measurement endpoint**, including the delivery
allowance and elapsed time since publication. Last-event age also advances until
the read. Expired measurements yield `n/a`; automation holds its current mode.
Publishing another snapshot cannot make an old measurement current. This guard
does not remove the 1.25s baseline lag or five-second averaging: a default long
window spans events roughly 1.25s to 6.25s old at publication. Windows drop/recovery
tests must establish whether that delay is acceptable for responsive control.

Rates stay `n/a` during warmup, stale/unsupported attribution, permission or trace
failure, event loss, process exit and stopped telemetry. Fresh, supported quiet
windows can report zero; unknown telemetry is never treated as zero. Target
changes/off/on reset both histories. All swap chains in each PID remain aggregated;
this Windows backend does not provide trustworthy per-chain frame-time statistics.
Its provider/timestamp/process/shutdown behavior still needs controlled Windows
validation. See [Phase 2 contract, checks and Windows runbook](docs/reference/PHASE2_TESTING.md)
for the exact limits, portable test commands and managed-only performance results.
The existing adaptive/fixed policy, native ABI and capture switching are unchanged.

### Automatic LSFG3 mode

A separate [Phase 3 pure policy and deterministic checks](docs/reference/PHASE3_TESTING.md)
models responsiveness decisions with explicit confirmed and provisional freshness
budgets; it is integrated on this branch, but the application never applies its
output. The policy can accept a separately aged, protective-only provisional
input: fresh provisional evidence may request bypass but never generation,
recovery or an increased target. It preserves read-time telemetry validity and
can reject a valid measurement as too old for protective control. Its windows,
delivery allowance and timing remain experimental and configurable in code
pending Windows validation. The ETW flush request is configurable through
`TelemetryOptions.EtwFlushSeconds`, retaining its one-second default and
validated against the explicit millisecond flush; these programmatic options add
no CLI flags. The existing mode selector below remains current behavior.

Driven by the real (source) framerate:

* `source >= threshold + band`: LSFG3 **adaptive**, targeting `--fg-target`.
* `source < threshold - band`: LSFG3 **fixed**; x2 by default, or **x3** when
  `source * 3` still lands under `target + band`. With the defaults (60 fps
  threshold, 144 target) that means roughly: below ~50 fps picks x3, between
  ~50 and 60 picks x2, above 60 adaptive. `--fg-fixed` pins the multiplier.

The band prevents flapping on the threshold and `--fg-dwell` keeps switches
rare. While the source rate is unavailable, the current mode is held.

A switch is applied as a toggle-cycle spread over three one-second ticks:
`Activate` off and `ApplySettings`, then `Activate` back on, then confirm via
the status callback. Firing the three calls back-to-back lands the
re-activation inside the core's asynchronous capture teardown, where it is
silently dropped. Re-applying settings to a live core is also the only path the
app exercises (it does so while scaling is paused), so a live `ApplySettings`
mid-scale is deliberately avoided.

## Troubleshooting

For isolated experiments with active native settings, see the
[Phase 1 diagnostic utility and Windows runbook](experiments/native-fg-probe/README.md).
It is separate from the frontend and automatic controller. Native live-update,
FG bypass and capture continuity capabilities remain unverified; a successful
settings call or active callback is not confirmation that a change was adopted.

* **`CORE UNAVAILABLE`**: run `--diagnose`. It prints who owns the core
  (process list and the `LosslessScaling` single-instance mutex), elevation,
  OS build, monitors and adapters, a class-registration probe, and finally an
  Init probe that reports the core's own HRESULT. Treat that HRESULT as the
  cause; the environment is rarely the problem.
* **`FPS: ...could not start the ETW session`**: run elevated, or add your user
  to the Performance Log Users group. Everything else keeps working.
* **Scaling goes off and stays off after an auto-fg switch**: the log says so
  explicitly; press the hotkey to re-engage. Raise `--fg-dwell` if it is
  frequent.
* **`native n/a`**: check the printed telemetry validity. Warmup, unsupported
  renderer ownership/API, stale events, process exit and trace failure are distinct
  states; see the FPS notes above.

## The core's ABI

Everything below was recovered from the app's managed assembly
(`LosslessScaling.dll`, `UI/Core.cs` and friends) and from the export table of
`Lossless.dll`. The decompiled sources are not part of this repository.

Exactly 11 exports, all `Cdecl`:

| Export | Signature | Use |
|---|---|---|
| `Init` | `bool Init(StatusListener cb)` | bring the core up; installs the status callback |
| `UnInit` | `void UnInit()` | teardown |
| `Activate` | `bool Activate(HWND)` | toggle: off to on focuses target, on to off. `HWND 0` = current foreground |
| `ApplySettings` | 33 args (below) | load a profile into the core |
| `GetForegroundWindowEx` | `HWND` | core's notion of the foreground window |
| `GetAdapterNames` | `BSTR` (`;`-separated) | gpuId list, valid **after `Init`** |
| `GetDisplayNames` | `BSTR` (`;`-separated) | displayId list, valid **after `Init`** |
| `SetDriverSettings` | `bool` | (re)apply driver settings |
| `IsWindowsBuildAtLeast` | `bool IsWindowsBuildAtLeast(uint)` | the app's 19041 gate, valid **after `Init`** |
| `GetDwmRefreshRate` | `float` | DWM refresh; works before `Init` |
| `SetWindowsSettings` | `bool SetWindowsSettings(int gpuPreference)` | GPU preference (the app restarts itself after) |

Status callback (Cdecl, 9 args):
`void(int status, HWND, int iw, int ih, int ow, int oh, bool resized, float scale, int errorCode)`
with `status` 0 = off, 1 = paused (focus elsewhere), 2 = active, and
`errorCode` 1 = RESIZE_FAILED, 2 = LARGE_OFFSET, 3 = CAPTURE_FAILED.

`ApplySettings` argument order (byte-for-byte the app's `UI/Core.cs` contract;
the order is part of the ABI):

```
int scalingMode, int scalingFitMode, int scalingType, int scalingSubtype,
float scaleFactor, bool resizeBeforeScale, int sharpness, bool vrs,
int frameGenerationType, int frameGenerationSize, int frameGenerationMode,
float frameGenerationMultiplier, float frameGenerationTarget, int frameGenerationFlowScale,
bool clipCursor, bool cursorSensitivity, bool hideCursor, bool scaleCursor,
int syncMode, int maxFrameLatency, bool gsyncSupport, bool hdrSupport,
int captureApi, int queueTarget, bool drawFps, int gpuId, int displayId,
int captureOffsetLeft, int captureOffsetTop, int captureOffsetRight, int captureOffsetBottom,
bool multiDisplayMode, int setupPhase
```

Enums keep the app's values: `FrameGeneration {Off=0, LSFG3=1, LSFG2=2,
LSFG1=3, LSFI=4, LSFI1=5}`, `LSFG3Mode {FIXED=0, ADAPTIVE=1}`,
`SyncMode {Off=0, Default=1, Vsync1..4}`, `CaptureApi {DXGI=0, WGC=1, GDI=2}`,
`ScalingType {Off=0, LS1, FSR, NIS, SGSR, BicubicCAS, Anime4K, XBR,
SharpBilinear, Integer, Nearest}`.

Toggle semantics mirror the app's `MainWindow.ActivateCore`: off to on is
`ApplySettings(profile)` then `Activate(0)`; on to off is `Activate(0)` again.
The status stream is authoritative; local state is only optimistic between
events.

### Things that bit us

Recorded because each one looked like an environment problem and was not:

* `RegisterClassExW` failing with Win32 error 87 was a `WNDCLASSEX` declaration
  missing its 12th field (`hIconSm`), so `cbSize` was 72 instead of 80. The
  `probe/` project isolates this.
* `Init` throwing `SEHException` was the threading issue described above, not
  a missing GPU.
* `IsWindowsBuildAtLeast`, `GetAdapterNames` and `GetDisplayNames` read state
  that `Init` populates. Called before it they return "build too old" and an
  empty adapter list on a perfectly good machine.

## Layout

```
openls/openls.csproj   net10.0-windows Exe, x64, no packages
openls/app.manifest    asInvoker + PerMonitorV2, matching the app's manifest
openls/Native.cs       ABI: 11 DllImports, StatusListener, BSTR helpers, export check,
                       LoadLibraryEx, GetRestrictedErrorInfo, SendInput, console helpers
openls/CoreThread.cs   the STA, message-pumped thread that owns the core
openls/Hotkey.cs       message-only window + RegisterHotKey; register/poll engines
openls/EtwFps.cs       Windows ETW collection, target/process/session ownership
telemetry/            portable monotonic aggregation and immutable snapshots
tests/telemetry-checks/ simulated-stream checks, runnable on macOS/Windows
experiments/telemetry-perf/ managed overhead characterization
openls/AutoFrameGen.cs adaptive/fixed LSFG3 control loop
openls/Profile.cs      profile model, Default(), 33-arg Apply(), capture-API names
openls/Startup.cs      --install-startup / --uninstall-startup via the HKCU Run key
openls/Program.cs      CLI: args, probe, diagnose, init, engines, status stream, fps
probe/                 standalone RegisterClassExW probe
```

## Roadmap

* Wire the reviewed policy to a serialized native actuator once capability
  evidence exists: live target/multiplier updates, FG bypass and
  capture-preserving switching. Editing the policy is not the same as verifying
  engine acceptance.
* Investigate a smoother output-pacing curve, including fractional and odd
  effective multipliers, only where the engine accepts them.
* Profiles: persistence, several of them, `Settings.xml` compatibility.
* A tray icon and a hidden (rather than minimised) console when run at sign-in.
* `Microsoft-Windows-DxgKrnl` present events, for Vulkan/OpenGL titles.
* `SetDriverSettings` / `SetWindowsSettings` / GPU-preference management.
* Restart the core if it crash-exits.

## License

MIT, see [LICENSE](LICENSE). OpenLS is an independent fork of
[Jossec101/openls](https://github.com/Jossec101/openls); the original project's
attribution and MIT license are preserved. Lossless Scaling and `Lossless.dll`
are the property of their respective owner and are not covered by this license.
