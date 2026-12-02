# Phase 1: build baseline and native capability investigation

Date: 2026-12-01. Starting commit:
`887597cffef0b1257968cec24549781cc6907f0a`.
Branch: `investigation/phase1-native-capabilities`.
Owner: local development agent. Scope: build verification, dependency review,
capability analysis, and an isolated proof-of-concept proposal. No production
source, project definition, manifest, or existing probe source was modified.

Related: [architecture](./ARCHITECTURE.md), [roadmap](./ROADMAP.md),
[decisions](./DECISIONS.md), [progress](./PROGRESS.md).

## Result and evidence levels

The unmodified managed projects build, and Windows x64 packaging succeeds.
Repeat builds on the same host produced identical managed DLL/PDB hashes.
Native experiments remain pending: this investigation ran on macOS ARM64,
without a Windows graphics session or the proprietary engine binary.

| Question | Result | Evidence |
|---|---|---|
| Can the current projects compile without application packages? | Yes, with SDK reference/host packs present | Builds passed with empty package feeds/cache; restored library graphs were empty |
| Can a Windows x64 executable be packaged here? | Yes | Framework-dependent publish passed; executable and managed assembly identified as PE32+ x86-64 |
| Can FG be disabled/enabled during active capture? | Undetermined | FG-off/type settings exist, but no active-session experiment or acknowledgment exists |
| Can the adaptive target change during active capture? | Undetermined | Target is an input to full-profile application; current controller restarts capture |
| Can scaling operate without FG? | Independently configurable; runtime result unverified | Separate scaling/FG fields, FG-off enum; vendor describes scaling separately |
| Can transition cost be measured? | Call and observed-output timing can be instrumented | Proposed measurements below; none taken against the native engine yet |

An exposed setting is source evidence, not proof that a live update is adopted,
that capture survives, or that no internal resources are recreated.

## 1. Reproducible build baseline

### Toolchain and isolation

No SDK was initially installed. Downloaded Microsoft's macOS ARM64 SDK into a
temporary tools directory, verified its SHA-512 against the official release
metadata, and built a clean Git archive of the starting commit in a separate
temporary directory. The repository working tree was not used for build outputs.

| Component | Verified value |
|---|---|
| Build host | macOS 27.2.1, ARM64 |
| .NET SDK | 10.0.404 |
| MSBuild | 18.9.15 |
| Bundled Microsoft.NETCore.App runtime | 10.0.15 |
| SDK archive | `dotnet-sdk-10.0.404-osx-arm64.tar.gz` |
| SDK archive SHA-512 | `1c9a13f625d0c08f08ef5a53597bababe3d2473527e98db2199210940c69dd5fc599a39a4d7c30ebf297ca2334a81b2f64b9bf05ff99585de9af4a5d85215e96` |

Sources: [Microsoft release metadata](https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json)
and the [exact SDK archive](https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.404/dotnet-sdk-10.0.404-osx-arm64.tar.gz).
SDK selection is pinned in this experiment's recipe, not in repository build
configuration. There is no repository SDK pin or package lock file.

The editor task integration returned `No invocation context`; the same build
commands were therefore executed directly. No editor configuration was added.

### Commands and results

Run from the root of a clean export/checkout of the starting commit, with SDK
10.0.404 selected. Use the platform-appropriate SDK on Windows. Check
`dotnet --version` before building; invoking a different SDK is a different test.

For an offline baseline, create a temporary NuGet configuration containing only:

```xml
<configuration><packageSources><clear /></packageSources></configuration>
```

Set `DOTNET_CLI_HOME` and `NUGET_PACKAGES` to new temporary directories and set
`DOTNET_CLI_TELEMETRY_OPTOUT=1`. Put that configuration in the temporary working
directory as `NuGet.Config`; the commands below use that relative location.
No credentials or user NuGet configuration are needed for this test.

```sh
dotnet --version
dotnet build openls/openls.csproj -c Release --nologo --configfile NuGet.Config
dotnet build probe/probe.csproj -c Release --nologo --configfile NuGet.Config
dotnet build openls/openls.csproj -c Release --no-restore --no-incremental --nologo -t:Rebuild
dotnet build probe/probe.csproj -c Release --no-restore --no-incremental --nologo -t:Rebuild
```

The test used no external package source and did not create a package cache.
Both dependency-library graphs in the restored assets were empty. Reference
assemblies and the host-platform apphost were already supplied by the SDK.

| Check | Outcome |
|---|---|
| Application Release build | Exit 0, zero warnings, zero errors |
| Existing Win32 probe Release build | Exit 0, one CS8632 warning, zero errors |
| Forced application rebuild without restore | Exit 0; DLL/PDB unchanged |
| Forced probe rebuild without restore | Exit 0; DLL/PDB unchanged |

The existing warning is at [probe/Program.cs](../probe/Program.cs): `string?` is used
while nullable annotations are disabled in [probe.csproj](../probe/probe.csproj).
It was not fixed in this phase.

| Same-location output | SHA-256, identical before/after rebuild |
|---|---|
| Application DLL | `ce228dcd2661bf2b2f81f0f810861aa0320ce204a16cc842b59ef8a63f41b1ab` |
| Application PDB | `d66fc3f7afea97f1e07e9ad77e6386803b8cc603bfa340fc1ddecdcb07fc3a4d` |
| Existing probe DLL | `f2b49ae24d7a02820ec69feb1895dc03192068c2b561b74ce8ea2fef0d900bbb` |
| Existing probe PDB | `ca351208b564f66947493e8dd0937a611d55a0922ed53b7bd58ff1aa89be2a02` |

This demonstrates repeatability at the same source/output location and toolchain.
It is not a cross-machine or different-path bit-for-bit reproducibility claim;
portable PDBs may embed build paths. Raw logs, SDK files, build outputs, and PDBs
remain outside the repository.

### Windows packaging

A default build on macOS produced an ARM64 Mach-O apphost alongside the x64
managed assembly. A Windows target framework alone did not select a Windows
executable host. The following explicit publish produced a Windows x64 package:

```sh
dotnet publish openls/openls.csproj -c Release -r win-x64 --self-contained false --source https://api.nuget.org/v3/index.json --output windows-publish --nologo
```

Outcome: exit 0. The SDK downloaded the implicit
`Microsoft.NETCore.App.Host.win-x64` pack, version 10.0.15. There were still no
application package dependencies. This packaging step used the public NuGet feed;
an offline cross-publish requires pre-provisioning the Windows host pack.

The executable was 163,328 bytes, PE32+ x86-64, SHA-256
`8572d4cc7813e5e2b445575059ed284b672d6c624a0107f766c0b1e7ee047ff7`.
The package is framework-dependent; its runtime configuration references
`Microsoft.NETCore.App` 10.0.0, with normal runtime selection applying. A Windows
x64 .NET 10 runtime is required. The package was not executed on Windows.

Microsoft documents [build and implicit restore](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-build)
and [restore/feed selection](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-restore).

## 2. Dependencies and missing requirements

| Requirement | Verification / availability |
|---|---|
| .NET 10 SDK | Initially missing; temporary SDK 10.0.404 verified and used |
| Framework/reference packs | SDK-provided; offline baseline builds passed |
| Windows apphost pack | Downloaded and verified by successful x64 publish; implicit SDK dependency |
| Application NuGet packages / WPF workload | No package references, no WPF project flag; not needed by observed builds |
| Windows x64 .NET 10 runtime | Required for framework-dependent runtime tests; unavailable in this host OS |
| Windows graphics desktop | Required; repository floor is Windows 10 build 19041; unavailable here |
| Licensed installed engine and its native dependencies | Not present; export table, native imports, exact ABI/version, and redistributable requirements cannot be verified |
| Compatible GPU/driver and display | Not exercised; vendor lists DirectX 11 and modern integrated graphics as minimum product requirements |
| ETW privileges | Required for observation where applicable; admin or Performance Log Users behavior must be tested on Windows |
| PowerShell / just | Not available here; `just` is optional and unnecessary for direct .NET builds |
| PresentMon / Windows performance tools | Optional external measurement tools for the proposed experiment; not installed or run here |

System imports in the managed code include Windows kernel, windowing, COM/OLE,
WinRT error, and ETW libraries. They are runtime Windows dependencies, not NuGet
packages. The engine is loaded dynamically, so compilation cannot verify that it
or its transitive native imports will load. Do not invent a Visual C++ runtime
requirement without inspecting the installed binary. `dumpbin /DEPENDENTS` or
equivalent PE import inspection on Windows can identify imports, followed by an
actual load/init check; an import list alone is not a full runtime test.

The vendor's [product requirements](https://store.steampowered.com/app/993090/Lossless_Scaling/)
also specify windowed/borderless use and available GPU headroom. Treat those as
vendor guidance, not a compatibility result for this frontend/engine combination.
Use a known working native Windows GPU system for capability evidence; a VM or
compatibility layer requires separate graphics/ABI validation.

## 3. Existing runtime configuration interfaces

| Interface | Existing behavior and limitation |
|---|---|
| CLI in [Program.Main](../openls/Program.cs) | Startup-only capture API, target, automatic-mode thresholds, band, dwell, fixed fallback, averaging, hotkey, diagnostics |
| Hotkey in [Hotkey.cs](../openls/Hotkey.cs) | Toggles the entire scaling/capture session; no separate FG toggle |
| [AutoFrameGen](../openls/AutoFrameGen.cs) | Internal once-per-second adaptive/fixed selector; applies settings through capture restart |
| Mutable [Profile](../openls/Profile.cs) | Exposes FG type/mode/target and separate scaling fields; not a live user control surface |
| [Native.ApplySettings](../openls/Native.cs) | Full-profile, 33-argument, void-returning native submission; no acknowledgment/readback |
| [Native.Activate](../openls/Native.cs) | Session toggle, not an FG enable/disable operation |
| `LS_INSTALL` / `--dll` | Select engine location at startup; not runtime reload |
| [Startup](../openls/Startup.cs) | Saves launch arguments, not live settings |

There is no stdin command loop, IPC endpoint, configuration watcher, profile
reload, or existing runtime API dedicated to FG. `--no-auto-fg` leaves the profile's
FG enabled. `--fg-target` has the documented initial-propagation defect; it cannot
be used to prove target updates under `--no-auto-fg`.

## 4. Capability matrix requiring Windows tests

Keep the target, scaling profile, capture API, sync, queue settings, and source
rate stable during each trial. Change one native argument at a time where possible.

| Trial | Source-supported input | Result required before calling it supported |
|---|---|---|
| Initial scaling with FG off | FG type 0 plus a known working nonidentity scaling profile | Captured content visibly scaled, valid dimensions, moving source updates; characterize output cadence/content without assuming a rate ratio of one |
| Active FG disable | LSFG3 fixed x2 to FG type 0, without activation calls | Expected output/content change while scaling continues; record gaps, errors, and resource observations |
| Active FG enable | Type 0 to LSFG3 fixed x2, without activation calls | Expected output/content change with the same scaling behavior and continuity evidence |
| Active target update | LSFG3 adaptive target A to B and back | Output settles toward the distinct accepted target, with unchanged source rate and no confounding display cap |
| Scaling persists across FG changes | Fixed scaling settings throughout off/on trials | Same nonidentity geometry/visual scaling and continuing source updates in both states |
| Control: unchanged profile reapply | Identical profile, no activation calls | Reveals whether any ApplySettings call itself disrupts output |
| Control: explicit restart | Existing off/apply/on pattern in a separate trial | Reference interruption cost; never counted as a live-update success |

Start FG off/on trials in fixed mode: [Profile.Apply](../openls/Profile.cs) chooses
the mode argument from LSFG3 mode only when type is LSFG3, otherwise from LSFG2
mode. Keeping both mode values zero avoids unintentionally changing mode as well
as FG type. Test adaptive target updates in a separate session.

Use accepted targets from the installed application's verified range, above the
source rate and within display/output capacity. Do not infer support for target
values, fractional multipliers, or multiplier-one bypass from the ABI types.
Use an already validated scaling configuration; identity-sized output cannot
establish that nontrivial scaling remains active.

Each result is scoped to engine version/hash, Windows build, GPU/driver, backend,
display/sync settings, and source workload. Run WGC and DXGI separately. GDI,
other graphics APIs, and other engine versions remain unverified.

No result above has been measured. A returned call, active status, matching HWND,
or continuous presents alone cannot prove internal capture-resource preservation.
If direct lifecycle evidence is unavailable, report observable output continuity
and keep internal capture continuity unresolved.
Output cadence alone also cannot distinguish interpolated content from repeated
presentations. Use content evidence for FG-off/on classification; an unchanged
present rate is not by itself proof that an FG change failed.

## 5. Measuring transition cost and duration

Use monotonic QPC-compatible timestamps. On Windows, managed Stopwatch uses QPC;
see [Microsoft's timing guidance](https://learn.microsoft.com/en-us/windows/win32/sysinfo/acquiring-high-resolution-time-stamps).
Use one time basis or explicitly calibrate the harness and external trace clocks.

| Metric | Definition |
|---|---|
| Dispatch delay | Core-call start minus request submission |
| Synchronous native-call duration | ApplySettings return minus call start |
| Observed response delay | First externally detected change minus request/call time; state which origin was used |
| Settling duration | Time to a predefined sustained output-rate/content condition |
| Presentation interruption | Largest output-present/display gap around transition compared with baseline gap distribution |
| CPU/GPU cost | Process CPU and GPU execution/busy changes in matched before/during/after windows |
| Native workload impact | Source FPS/frame-time change, not only output FPS |
| Capture lifecycle | Resource/session observations where exposed by tracing; otherwise unknown |

The synchronous call duration is not native completion, GPU execution time, or
input-to-display latency. The current five-second averages, 250-ms sampling, and
one-second console output cannot resolve short transitions.

Use an external [PresentMon](https://github.com/GameTechDev/PresentMon) capture or
equivalent Windows trace for per-present timing of source and output processes.
Pin the observer version, record QPC/trace settings, lost events, swap-chain
identity, and instrumentation overhead. Depending on available events, distinguish
submitted from displayed frames; do not infer synthetic-frame identity from PID
counts. Use GPU/CPU tracing where available for execution cost, not just call time.

A controlled moving pattern with visible source frame IDs can help distinguish
new source content, held frames, and interpolation, and confirm nonidentity
scaling. External high-speed observation may be needed for display-level claims.
Do not collect unrelated application/window titles or publish raw private traces.

After an initial successful trial, repeat paired A/B and B/A transitions with
unchanged-profile controls and warmup. Proposed exploratory protocol: 10 seconds
baseline, at most 10 seconds to observe an update, and 2 seconds of stable behavior
before classification; then 20 paired trials for variability if the operation is
reliable. These are experiment parameters, not production performance budgets.
Report median/p95/max durations, baseline pacing, errors, timeouts, and sample
counts. A single repeated trial cannot establish an engine-wide guarantee.

## 6. Smallest isolated proof of concept

Recommendation: implement a separate `experiments/native-fg-probe` executable in
a subsequent scoped task. Do not add policy, averaging changes, a new backend,
production CLI flags, or refactoring to conduct this test.

The proposed project should target `net10.0-windows`, x64, use the existing
[manifest](../openls/app.manifest), and link these existing sources unchanged:
[Native.cs](../openls/Native.cs), [Profile.cs](../openls/Profile.cs),
[CoreThread.cs](../openls/CoreThread.cs), and [Hotkey.cs](../openls/Hotkey.cs).
The fourth file is a compile dependency of CoreThread's HotkeyWindow field; the
probe does not need to register a hotkey. Exclude the production entry point,
automatic controller, and rolling ETW reader. Use external observation instead.

Add only the probe entry point/project definition and, if needed, a tiny external
launcher for a bounded process watchdog. No changes are needed to the production
ABI or existing profile mapping. A project placed outside the application folder
avoids being included by its default C# source glob.

The entry point should:

1. Require explicit engine path, known target HWND/PID, capture API, and one trial
   selection. Record a sanitized engine version/hash and settings snapshot.
2. Use the existing loader/export check; create the core owner, root the native
   callback, initialize, apply the initial profile, and activate once.
3. Keep the workload foreground and wait for a matching active callback plus
   observed baseline output. The callback alone is not baseline verification.
4. At a predetermined delay, dispatch one profile change on the core owner.
   Never sleep on the STA, call Activate, or automatically restart capture during
   the live-update measurement. Allow a no-op trial and a separate restart control.
5. Record request/start/return QPC timestamps, thread identity, callback status,
   dimensions, errors, and every submitted native argument. Queue callback records
   cheaply; write them outside the callback. Capture native errors on the owner.
6. Use external traces to classify response and continuity. Distinguish no change,
   observable update, visible stall, error, crash, and unknown resource lifecycle.
7. Uninitialize on the owner after observation. A parent watchdog must bound a
   hung native call, since CoreThread.Invoke has no timeout; terminate only the
   probe process it owns and record the timeout as a failed trial.

Run initial scaling-only, fixed off/on, adaptive target, and no-op scenarios in
separate fresh sessions. Add the explicit-restart comparison after those. The
smallest first implementation is this manual/scheduled native-settings probe,
with one known stable DXGI workload and external tracing; automatic adaptation
comes only after its capability results.

## 7. Remaining Windows validation and next action

The next machine must provide Windows x64, a suitable GPU/driver and display,
the installed licensed engine, x64 .NET 10 runtime/SDK, a controlled workload,
and measurement privileges/tools. First run the unchanged application's existing
probe/diagnostics there with automation disabled for ordinary capture tests.
Verify exports, native dependency loading, initial capture, and source attribution
before live-setting experiments.

No DLL export scan, native load/init, capture, FG-off/on, adaptive target change,
scaling-independence runtime test, GPU timing, or input-latency test was run here.
Phase 1 is in progress, not complete. Implement the isolated probe next; do not
implement the full latency-aware feature until evidence resolves the live-update
and bypass constraints.
