# Project state

**Metadata** — Scope: cross-branch current state. Status: current snapshot,
2026-12-06. Load: always (Tier 0), after [AGENTS](../AGENTS.md) and
[INDEX](./INDEX.md). Related: [ACTIVE_TASKS](./ACTIVE_TASKS.md),
[BRANCH_AUDIT](./reference/BRANCH_AUDIT.md), [ROADMAP](./reference/ROADMAP.md).

This is the **single current-status page**. Subsystem pages own contracts and
current behavior; runbooks own procedures; [ROADMAP](./reference/ROADMAP.md) owns
acceptance criteria; historical detail lives in
[STATE_DETAIL_2026-12-05](./history/STATE_DETAIL_2026-12-05.md) and
[PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md). Do not copy status into a
second progress log.

Dated snapshot, not a claim that all described code is on `main`. Re-fetch before
work.

## Verified repository heads (2026-12-06)

| Ref | Verified head | Notes |
|---|---|---|
| `origin/development` | `363c73a` | Active implementation branch; local `development` is at this head. |
| `origin/main` | `eadbc7c` | Stable inherited baseline; no controller, policy wiring or new release. |
| local `main` | `8be7bed` | One documentation commit behind `origin/main`; do not treat local `main` as the remote head. |
| local-only `backup/*` | various | Provenance only; not deliveries. `upstream/main` `a382695` and `upstream/openls-hdr` `ecb34f5` remain read-only. |

The working tree has one pre-existing untracked file, `openls.code-workspace`,
which is preserved and not part of any delivery. **No `main` edit is authorized
by this snapshot.** Promotion from `development` to `main` requires explicit
authorization ([AGENTS](../AGENTS.md#permanent-branch-model)).

The shared drive (`/Volumes/Main-Data`) is currently unavailable on this Mac.
Exact physical raw directories cannot be reopened here; preserved hashes,
committed handoffs and the local ignored artifacts are the available evidence.
Nothing was deleted, reclassified or invented to fill that gap.

## Current status at a glance

| Workstream | Current state | Scope label | Authority |
|---|---|---|---|
| Native capability | Probe reaches an active callback; strict focus guard fails closed on a null Win32 foreground; no accepted per-operation capability matrix, adoption or capture-continuity evidence | reported Windows runtime, blocked | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md), [NATIVE_ENGINE](./subsystems/NATIVE_ENGINE.md) |
| Telemetry | Portable core, low-latency collector and opt-in first-fault diagnostics are integrated and managed-verified; Windows delivery observations exist; acceptance is blocked by `EventLoss` | integrated managed + reported Windows observations, blocked | [TELEMETRY](./subsystems/TELEMETRY.md), [PHASE2_TESTING](./reference/PHASE2_TESTING.md) |
| Responsiveness policy | Pure policy integrated and deterministic; `--fg-shadow` observes only; no native actuation | integrated managed | [POLICY](./subsystems/POLICY.md), [PHASE3_TESTING](./reference/PHASE3_TESTING.md) |
| S2 physical shadow | Harness and deterministic suites pass on the build host and under reported Windows PowerShell 5.1; every preserved physical stable-45 run and the latest Disabled/Enabled diagnostic pair fail acceptance | reported deterministic + failed physical | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#phase4-s2-physical-retest-evidence-and-five-finding-harness-correction-2026-12-05) |
| Native integration | Legacy `AutoFrameGen` remains the default behavior; S1/S2 shadow observer integrated; serialized controller/actuator not started | integrated observer only | [ROADMAP](./reference/ROADMAP.md#phase-4-serialize-state-and-apply-supported-changes) |
| Output verification | Reference playback is CPU/present-call evidence only; image acquisition is isolated, source-ABI resolved, capture absent; no acquired output pixel | isolated, not integrated | [PROJECT_STATE detail](./history/STATE_DETAIL_2026-12-05.md#isolated-prototypes-and-preactivation-status-2026-12-05) |
| Configuration / release | Phase 5 design only; no runtime reconfiguration; no public release | design | [CONFIGURATION](./subsystems/CONFIGURATION.md), [UI](./subsystems/UI.md) |
| Documentation | Two permanent branches, progressive loading, one current-status page; this consolidation shortened Tier 0 without deleting history | current | [INDEX](./INDEX.md), [CONTEXT_BUDGET](./reference/CONTEXT_BUDGET.md) |

## Recent verified results (2026-12-05 and 2026-12-06)

### First-fault diagnostic S2 qualification (`9880fe6` app, `f9ad474` harness)

The isolated release `phase4-s2-first-fault-harness-9880fe6-r3` combines the
reviewed `9880fe6` first-fault application with the byte-preserved `f9ad474`
physical harness. Offline verification records a `571/571` payload manifest
(SHA-256 `781b563aecec636aadc856d40adb6b60efeab710f5cddfe686e5af0fe3282d4e`),
release ZIP SHA-256
`77119b05d36e70877222f0d6055f8b4ad26a82bc082f87c4eed6f89e02738c34`, app archive
`e0e518d7c5cbc89649a1cd51bb0b570014e1491461da421f3cbcc7a4a4fb0e73`, `openls.exe`
`24a8f0903dbcfcb80b16db4de8dd3bf5642311508750292b75736ad05bd54307`, `openls.dll`
`5cce390d959cfd22c2135cd8ed908578e64d289a33c7ee13151fe4041ea4f09e`, and the
baseline `f9ad474` manifest `918b596d11fd139b1a9b82e20af7b3107901a1f788f0df7ea0ff91c346f3bc46`
(319 files).

Build-host deterministic checks are `42/42` (`Test-ShadowHarness.ps1`), `71/71`
(`Test-ShadowHarnessRobustness.ps1`) and `124/124`
(`Test-ShadowDiagnostic.ps1`). The operator also reports the same three suites
passing under Windows PowerShell 5.1 (`42 + 71 + 124`, exit 0) at timestamp
`053049`. That is reported Windows evidence for the deterministic suites, not a
physical-scenario pass and not rerun on this build host.

The physical stable-45 Disabled/Enabled diagnostic pair is **0/2 acceptance**;
the pair-comparability check is `1/1`. Twenty-three files are preserved under the
shared results directory `phase4-s2-first-fault-9880fe6-r3`. In the **Enabled**
trial the first retained fault recorded epoch `0`, request generation `0`, window
`0` and no bound target, with `EventsLost=8`, `LogBuffersLost=0`,
`RealTimeBuffersLost=0` and queue drops `0`. Its first reservation QPC is
`1066914729690`; a later observed callback is `1066919952932`, about `522 ms`
after the reservation. A fault reserved before the callback is **not proof of
the root cause**, and the preserved record does not identify which event was
lost. The shared raw directory cannot be reopened from this Mac.

### Engine-free preactivation startup investigation

The preserved engine-free, capture-free observer run
`preactivation-stable45-20261205T044615` exited `4` after a `30.6742 ms`
post-`Start` window (QPC `1038101995303` → `1038102302045`). Its **first**
`ControlTrace(QUERY)` (after one flush, `19.366 ms` interval) already reported
`EventsLost=32` with `LogBuffersLost=0`, `RealTimeBuffersLost=0`, queue drops `0`,
flush errors `0`, diagnostic drops `0` and late deliveries `0`; it failed its own
identity gate. Effective buffers were `64 KiB` with minimum/allocated `24` and
maximum `64`; `7` buffers were written; CPU was `152.8%` of one core over that
30 ms window. The loss therefore occurred between `StartTrace` and roughly
`19.8 ms` after the flush worker started, but the preserved single summary
cannot localize it further.

This does **not** establish a startup-order cause. The same production order
produced `21/21` zero-loss runs at `27d186d` under the telemetry matrix, so the
production order is not deterministically lossy. A bounded engine-free
startup-order comparison is implemented in the ignored
`artifacts/etw-startup-experiment/` directory; it has not run on Windows. The
candidate explanations (enable-before-consumer, buffer growth, explicit-flush
interaction, fresh-process CPU contention, late delivery) remain unestablished.

### Acquisition calibration runtime and handoff

The source-level native ABI blocker for every used DXGI/D3D11 slot, GUID,
HRESULT, format/usage constant and struct size/offset is resolved from pinned
official Microsoft headers plus an MSVC-ABI clang layout derivation. A new
source-only renderer (`calibration-source`) and coordinator
(`calibration-coordinator`) implement a live handshake, exact pins, geometry and
overlapping-lifetime audit. Verification records `80` deterministic core checks,
passing source/coordinator self-tests, `5/5` raw/PGM/RGBA CPU parity, a `196`-file
self-contained `win-x64` publish, a `238`-file package manifest
(`ccdefbd470beac6cc33e79628993c1421bb8c17f8a3721e0569b4c531b8ec5c2`) and a
`239`-entry archive (SHA-256
`8abdc45f588b87f7f24845e4e42f4c312fe3d960a9702124bce044f97ea6f7bc`). Capture is
absent; no Windows native/graphics run occurred; physical calibration and rate
eligibility are `false`.

The earlier handoff records `95` preparation checks, `215` payload hashes, all
`239` reference-playback manifest entries, the isolated image-acquisition
prototype's `34/34` managed checks, `26/26` auditor methods and `5/5` CPU parity.
These are offline/CPU checks; they do not establish Windows capture. The `34/34`
figure is the isolated acquisition prototype's managed/CPU suite, not a Windows
graphics run; only the separate reference-playback CPU export has
operator-reported Windows execution. A prior launcher/pin discrepancy was an
operator **transcription error**, not artifact corruption: the preserved payload
and reference hashes verify. Both acquisition packages remain isolated under
ignored `artifacts/` and are not integrated.

### Capability manifest v2 and preactivation reviews

The capability-manifest-v2 independent review accepts the isolated slice as
**design validation** with four required corrections and twelve host/integration
gates; production authority remains closed. It reproduces `118/118` pinned
hashes, `838` deterministic cases, `25/25` guard-removal mutants, `47` C# vectors
and an adversarial baseline with `11` strict failures that become `0` after the
four corrections. It is not integrated and grants no native capability.

The isolated preactivation review confirmed five defects and two boundary
observations. The original `295`-assertion suite plus a `49`-assertion correction
regression pass; the corrected full suite reports `348` assertions. Reviewed
rebased patches and an observer-only package exist at `9880fe6`/`7bfb42a`, but no
production-path edit was applied and the observer-only Windows experiment is
pre-registered, not authorized. The engine-free run above is a separate physical
data point; it does not close the review.

### Reference playback and telemetry matrix

Reference playback retains `239/239` package manifest entries and `5/5`
raw/PGM/RGBA CPU-export parity. The operator-confirmed source-only visual smoke
`qual-r1-visual-20261205T041245` exited `0` with `13` ordered JSONL records,
`terminal.status=complete`, `acquisition=absent` and `7/7` archived hashes. This
is CPU raster and Present-call chronology only: no acquired or visible pixels, GPU
completion, scanout, output FPS, pacing or input latency. The Windows telemetry
matrix remains `21/21` exit `0` at `27d186d`, with results outside Git.

## Windows and native evidence state

- What is established: Windows execution of the toolkit, launcher, graphics
  smoke, native probe, capability launcher, telemetry matrix and S2 harness
  deterministic suites, each under the conditions recorded in
  [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md) and
  [VALIDATION](./subsystems/VALIDATION.md).
- What is **not** established: settings adoption, seamless FG bypass,
  capture-preserving switching, a healthy physical shadow-policy decision, an
  acquired output pixel, input-latency improvement, or a production cost budget.
- The earlier preserved stable-45 run (`20261205-024630`) remains `ok=false`
  after identity and measurement-gate failures; the retest (`20261205-030849`)
  remains `ok=false` with `35/35` `EventLoss` readings and no Running decision.
  The later Disabled/Enabled pair also fails acceptance (0/2), with `EventsLost=8`
  in the Enabled trial. The counter that fired and its physical cause are
  **inferred, not established**; no production telemetry was changed to
  accommodate it.
- An accepted native call, an active status callback or continuous presents is
  not adoption. A higher output FPS is not evidence of lower input latency.

## Current phase status

Phase 1 capability is blocked on Windows/engine evidence. Phase 2 telemetry is
integrated and managed-verified but its Windows acceptance is blocked by loss
diagnosis. Phase 3 policy is integrated and deterministic, with no native wiring.
Phase 4 has an integrated shadow observer and a physical harness but no actuation.
Phase 5 is design only. Phase 6 is not started. Acceptance criteria and
dependencies remain in [ROADMAP](./reference/ROADMAP.md); this page records only
the current result.

## Progress checklist and evidence

The user-facing six-workstream checklist is in
[README](../README.md#project-progress). Each box describes only its labelled
scope: design, managed, physical, isolated or integrated. The 2026-12-05 evidence
for the existing boxes is preserved in
[STATE_DETAIL](./history/STATE_DETAIL_2026-12-05.md#progress-checklist-evidence-2026-12-05);
the newer first-fault qualification, diagnostic pair and startup investigation are
above. A diagnostic pair that fails acceptance does not check the physical
shadow-policy box, and a deterministic Windows suite pass does not check a
physical milestone.

## Evidence vocabulary and boundaries

Definitions: [AGENTS](../AGENTS.md#evidence-standards). Source-verified is not
native execution; a reported managed result is not rerun; a simulation is not
Windows scheduling/ETW/GPU; native runtime evidence requires engine version/hash
plus Windows/GPU/workload conditions. Never promote a report or simulation to
runtime-verified without those conditions.

The product objectives — maximum effective multiplier, native-FPS floor and
bypass, hysteresis, rolling averaging and capture-preserving switching — remain
objectives, not shipped automatic control. Manual stop and shutdown override
automation. Phase 3 and dual-path telemetry reconciliation precede any controller
use of provisional measurements.

## Where detail lives

| Need | Page |
|---|---|
| Completed task handoffs and delivery records | [PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md) |
| Superseded detailed project-state sections | [STATE_DETAIL_2026-12-05](./history/STATE_DETAIL_2026-12-05.md) |
| Superseded task-board rows and prose | [TASK_BOARD_2026-12-05](./history/TASK_BOARD_2026-12-05.md) |
| Pre-refactor state snapshot | [PROJECT_STATE_2026-12-02](./history/PROJECT_STATE_2026-12-02.md) |
| Windows toolkit, launchers, packages, runbooks | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md) |
| Commands, checks and acceptance gates | [VALIDATION](./subsystems/VALIDATION.md) |
| Decisions and open questions | [DECISIONS](./reference/DECISIONS.md) |
| Branch ancestry and retired refs | [BRANCH_AUDIT](./reference/BRANCH_AUDIT.md) |
