# OpenLS project state and agent onboarding

**Metadata** — Scope: full pre-refactor project-state snapshot. Status: historical; superseded by [PROJECT_STATE](../PROJECT_STATE.md). Load: provenance for the 2026-12-02 audit. Related: [BRANCH_AUDIT](../reference/BRANCH_AUDIT.md), [PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md).

Audit date: **2026-12-02**. This is the cross-branch coordination entry point,
not a claim that all described code is on main. The documentation delivery is
based on `origin/main` at `6d3b4f503b1e87b99c6efcfc11897893481b2a18`.
Fetch again before work: branch heads, ownership and test conditions can change.
See [branch audit](../reference/BRANCH_AUDIT.md) for ancestry, overlaps and reproduction.

## Documentation integration update: 2026-12-02

The user has authorized merging `docs/multi-agent-onboarding` into `main`
through the GitHub connector. The reviewed original delivery tip is
`efa47fb3d6f63cea2fed73e12a85341478d8b8d8`, based on main at
`6d3b4f503b1e87b99c6efcfc11897893481b2a18`; subsequent commits record only
the merge handoff and this dated note. The resulting PR merge history identifies
the exact published delivery commit. The audit tables below retain their
pre-merge commit scope and historical evidence; main's production sources do not
change in this documentation merge. The documentation review step in the
recommended sequence is complete once that PR is merged. Phase 2, age fix,
low-latency telemetry and Phase 3 remain unmerged and require separate tasks.
See the [merge handoff](./PROGRESS_ARCHIVE.md#documentation-merge-handoff-2026-12-02).

## Reconciliation review: 2026-12-02

A later same-day review re-fetched every origin head and re-executed the managed
suites. Current verified main is `e964920`; Phase 2 (`2e2ef97`), the age fix
(`789e254`), Phase 3 (`728bd8b`) and low-latency telemetry (`bd7c4f4`) remain
unmerged, with Phase 3 and low-latency sharing only `789e254`. The
[reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md) records reproducible
managed counts, a trial-merge result, seven blocking defects, a measured
policy-over-collector latency table and the proposed integration order. It also
records the owner-reported operating region as
[decision D-035](../reference/DECISIONS.md#product-operating-region-direction-2026-12-02).
No feature merge, production edit or native call is included. Steps 1–2
(collector) and step 3 (policy contract) of the sequence below still require
separate authorization.

## Read first and establish ownership

Read [AGENTS.md](../../AGENTS.md), this document, [architecture](../reference/ARCHITECTURE.md),
[roadmap](../reference/ROADMAP.md), [decisions](../reference/DECISIONS.md), [progress](./PROGRESS_ARCHIVE.md),
and [README](../../README.md). Then read the runbook and source at the **task's base
commit**, including implementations on other branches. Declare owner, task,
base/starting SHA, affected files, tests and next handoff in progress before edits.
Do not recreate functionality merely because it is absent from your checkout.

## Objective and nonnegotiable boundaries

Build latency-aware adaptive frame generation. Priorities are input responsiveness,
native frame pacing, stable capture and reliable user control, ahead of output FPS.
The objective includes a configurable effective-multiplier limit, native-FPS floor,
FG bypass, separate recovery hysteresis/persistence, rolling measurements and
capture-preserving changes. These objectives do not establish native support.

- Keep measurement, pure policy and native application separate. Preserve the
  [STA/OLE/message-pump owner](../../openls/CoreThread.cs), Cdecl ABI, argument order
  and boolean marshaling. Recover native thread-local errors on the calling thread.
- Manual stop, shutdown and session/target replacement must override automation
  and invalidate pending actions. The legacy controller does not yet guarantee this.
- Provisional undercounts may support future conservative protective decisions;
  they must never establish confirmed recovery. No such controller path exists yet.
- `min(target, measured native FPS * cap)` limits an estimated request; it is not
  an instantaneous native multiplier guarantee. Multiplier one is not proven bypass.
- Active settings adoption and capture-preserving FG off/on remain unverified.
  Never silently substitute a capture restart for seamless bypass.
- macOS checks, simulations, throughput benchmarks and Windows packaging establish
  neither Windows delivery latency nor GPU performance, capture continuity or input latency.
- Keep the licensed engine externally installed. Never commit proprietary DLLs,
  proprietary decompiled source, credentials, private raw diagnostics or private paths.

## Evidence vocabulary

| Label | What it establishes |
|---|---|
| Source-verified | Code/contract exists at the specified inspected commit; does not prove native execution |
| Reported managed result | A branch's committed handoff records a build/check result; not rerun by this documentation audit |
| Simulation | Deterministic event/clock model; not an observed Windows scheduler, ETW delivery or GPU workload |
| Native runtime evidence | Requires engine version/hash, Windows/GPU/workload conditions and observations; none closes the new capability gates here |
| Historical report | Original README/comments or earlier handoff; preserve provenance and limitations |
| Proposed | Requires separately authorized implementation and acceptance evidence |

## Repository and verified branch map

Development/push destination: [lafiean/openls](https://github.com/lafiean/openls),
default branch main. Original project: [Jossec101/openls](https://github.com/Jossec101/openls).
Preserve attribution and [MIT license](../../LICENSE). Each clone configures `origin`
and `upstream` locally; commits do not configure remotes.

All origin branches were fetched and inspected. Exact remote heads at audit:

| Remote branch | Verified commit SHA | Relationship and delivery |
|---|---|---|
| [main][main] | `6d3b4f503b1e87b99c6efcfc11897893481b2a18` | Shared baseline; Phase 1 probe merged via [PR #1](https://github.com/lafiean/openls/pull/1) |
| [investigation/phase1-native-capabilities][phase1] | `e9d0ebd8699fe93c118cf28bb16f15ad3e8ba40c` | Ancestor of main; diagnostic implementation included |
| [development/phase2-fps-telemetry][phase2] | `2e2ef974ffb8637a1f9315efc1df4e94e1259e67` | One commit after main; unmerged telemetry replacement |
| [fix/telemetry-measurement-age][age] | `789e254c5a269d0f39e8819710f5b0765c3f5888` | One commit after Phase 2; unmerged read-age correction |
| [development/phase3-responsiveness-policy][phase3] | `728bd8b46fc64731edaefda5919a28149e975831` | Two commits after age fix; unmerged portable policy and audit |
| [development/low-latency-telemetry][latency] | `bd7c4f4cbb207cae02f8d623f85776f5740c2ee9` | One commit after age fix; unmerged dual-path collector |

Phase 3 and low-latency share **only the age-fix ancestry**, not each other's
changes. main has neither portable telemetry nor the new policy. No feature
branch is merged by this documentation delivery. Upstream main remains
`a382695fe853500479d8eba393653744b36f6ac2`; upstream `openls-hdr` is a separate
two-commit extension at `ecb34f506150c1d761e689f731674a69fc5489b9`, not integrated.

## Architecture and implemented functionality by branch

| Layer | Source-verified behavior and location |
|---|---|
| main frontend | [Program](../../openls/Program.cs) handles CLI, startup, hotkeys, status and diagnostics. [Profile](../../openls/Profile.cs) maps complete settings; [Native](../../openls/Native.cs) declares eleven exports. The opaque engine owns capture/scaling/interpolation/output; no managed frame loop or texture access exists. |
| Legacy automation, all audited origin branches | [AutoFrameGen](../../openls/AutoFrameGen.cs) chooses adaptive/fixed x2/x3 from a long process-present estimate, nominally once per second with 20s dwell. Switching toggles capture off/apply/on across ticks. It has no responsiveness floor/bypass/cap policy. |
| Phase 1 diagnostic, merged | [Standalone probe/runbook](../../experiments/native-fg-probe/README.md) links unchanged ABI/profile/STA sources. Independent paired target/multiplier/mode/FG-type/multiplier-one trials, baseline/no-op/restart controls, watchdog, JSONL journaling and external present-gap analysis. It does not implement production control. |
| Phase 2, unmerged | [Portable aggregation][telemetry-source], bounded SPSC handoff and [Windows adapter][phase2-adapter]: immutable 250ms/1s/5s full windows, monotonic timestamps, process/target generations, validity/health/loss, owned unique ETW sessions and optional trusted-chain statistics. Windows uses process aggregates; per-chain statistics remain unavailable. |
| Measurement-age fix, unmerged | [Read guard][freshness-source] checks endpoint age and advancing per-stream event age at consumption. Default 2s freshness includes the experimental 1.25s holdback. Re-publication cannot renew old evidence. Expiry clears rates/ratio; the legacy selector holds its mode. This is safety, not faster delivery. |
| Low-latency telemetry, unmerged | [Delivery measurement][delivery-source] adds bounded reordering, a distinct provisional view, optional stage histograms and a [standalone Windows utility][latency-utility]. Adapter requests 20ms explicit flush/query, 10ms dedicated owner waits, 25ms provisional and 100ms confirmed publication. Confirmed 1.25s holdback/read guards remain; legacy selector/console still use confirmed long-window rates. All cadences are requests, not measured guarantees. |
| Phase 3 policy, unmerged | [Pure policy][policy-source] references only portable telemetry; explicit user intent/target/settings/state produce desired bypass/generation and reason. Includes independent measurement-age suitability, native-FPS floor, target saturation, abstract/fractional cap, per-evaluation target calculation, separate recovery bands/persistence/gaps/dwell and stop/pause resets. No Windows wiring, native conversion, call or settings acknowledgment. |
| Phase 4, proposed | One serialized controller must own settings and state, marshal callbacks, invalidate stale operations and map requests only to verified native operations. No implementation exists. |

DXGI event 42/keyword `0x2` and raw-QPC collection remain subject to Windows
provider/clock verification. Native FPS is the target window-owner process's
present-start rate; output FPS is the frontend process's total presentation rate,
including native-derived output. Neither is displayed unique/synthetic frame count
or input latency. Child renderers, per-chain isolation and non-DXGI APIs remain
unsupported. Unknown/failed telemetry must not become zero game FPS.

## Development phases and reported checks

| Phase/work | Implementation status | Recorded evidence and remaining gate |
|---|---|---|
| 1: native capabilities | Diagnostic merged; capability investigation incomplete | 54 managed configuration/scenario assertions and 9 Python analyzer tests; builds/x64 packaging reported. Native WGC/DXGI trials pending. [Phase 1 evidence](../reference/PHASE1.md) |
| 2: telemetry | Portable/Windows adapter implementation unmerged | 126 managed assertions; managed benchmark and x64 packaging reported. Windows attribution, clock, loss, lifecycle and cost acceptance pending. [Phase 2 runbook][phase2-tests] |
| Measurement-age correction | Implemented, unmerged | 150 telemetry assertions (24 additions) reported; no Windows execution. [Fix handoff][age-progress] |
| Dual-path delivery | Implemented, unmerged | 150 retained telemetry + 1358 delivery assertions and 54 probe checks reported; utility/app/probe x64 publishing reported. Actual delivery/drop-response unverified. [Latency evidence/runbook][latency-tests] |
| 3: responsiveness policy | Portable implementation/tests unmerged; application integration absent | 4449 policy + 153 telemetry assertions reported. Later audit reran 153 telemetry checks; its attempted policy rebuild stalled and was terminated, so it claimed no fresh policy pass. [Phase 3 evidence][phase3-tests] |
| 4: native actuation | Not started | Depends on policy/telemetry reconciliation and native capabilities; ordering and Windows continuity tests required |
| 5: startup/runtime configuration | Not started for new controller | Existing CLI/startup registration exists; policy constructor settings are not a shipped runtime interface |
| 6: validation/release | Not started for new feature | Numeric response/pacing/CPU/GPU/latency budgets and reproducible Windows evidence required |

These counts are branch-specific and **not additive combined-suite results**.
This audit reruns no managed/native suite. Recorded managed environment is macOS
ARM64, SDK 10.0.404/runtime 10.0.15, Release. Simulated Phase 3 drop decisions at
200/400/600ms and low-latency provisional threshold observations at 150ms use
different scenarios/contracts; they do not rank Windows implementations.
Managed throughput benchmarks exclude real ETW scheduling and GPU work.

## Defects, limitations and unresolved native questions

Source review confirms unchanged legacy defects: initial `--fg-target` does not
reach the initial profile; fixed multiplier is not recalculated while staying
fixed; paused status remains eligible; overlapping timer work/shared mutable
profile and pending reactivation can conflict with user stop; native dispatcher
waits are unbounded; shutdown does not await legacy timer callbacks; optimistic
activation/status cannot acknowledge settings; one-shot smoke waits can consume
an initialization callback. See [architecture sections 4–8](../reference/ARCHITECTURE.md#4-existing-automatic-and-adaptive-logic).

main still has legacy wall-clock sampling, partial warmup, unbounded PID history,
shared ETW session naming and trace-failure/zero ambiguity. Phase 2 replaces these
paths only on its descendants; do not diagnose them as unchanged on those branches.
Even corrected confirmed telemetry has a default interval spanning events roughly
1.25..6.25s old at publication. Freshness limits the endpoint, not every event in
that average. Provisional delivery can undercount and does not certify recovery.

[Q-001..Q-011 and Q-023](../reference/DECISIONS.md#open-native-questions) remain open:
active target/multiplier/mode/FG-type adoption, capture/scaling continuity,
adaptive cap semantics, accepted/fractional/multiplier-one ranges, acknowledgments,
`setupPhase`, queue/latency semantics, engine compatibility, callback threads and
teardown guarantees. No engine version/hash-scoped native finding resolves them.
Production defaults, runtime interface, strict cap enforcement, refresh policy,
broader attribution and release budgets also remain open. Phase 3 resolves
missing/unsuitable-input desired bypass and protective dwell precedence **only
inside the unintegrated pure policy**; it does not fix legacy automation.

## Integration priorities and ownership

**Phase 3 and low-latency telemetry require reconciliation before a controller
can consume provisional measurements.** Existing Phase 3 reads confirmed windows
only. Keep protective inputs and confirmed recovery evidence distinct; specify
age/health/generation precedence and add combined tests before any native wiring.
See the [interface/settings/test reconciliation matrix](../reference/BRANCH_AUDIT.md#reconciliation-required-before-controller-integration).

Recommended sequence, requiring separate implementation/integration authorization:

1. Review this documentation delivery independently against main.
2. Review/integrate Phase 2, then the measurement-age fix, preserving both histories.
3. Use the age fix as the common integration base; review low-latency changes and
   Phase 3 together. Retain both sets of settings/tests and branch handoffs.
   A practical order is low-latency collector, then explicitly reconciled policy.
   A clean textual merge alone does not establish compatible semantics.
4. In parallel with managed review, have a Windows operator execute Phase 1 and
   telemetry acceptance runbooks. Accept/reject timing defaults from evidence.
5. Begin Phase 4 only under a new task with native operation evidence, serialized
   state/manual-stop design and agreed response budgets. Then Phase 5 and Phase 6.

| Responsibility | Ownership at this audit / next action |
|---|---|
| Onboarding documentation | Current documentation agent; `docs/multi-agent-onboarding`, base main SHA above; affected files and handoff in [progress](./PROGRESS_ARCHIVE.md#multi-agent-onboarding-handoff-2026-12-02) |
| Existing Phase 1/2/age/Phase 3/latency deliveries | Prior handoffs name the local development agent; commits establish delivery, not a current exclusive editing lock |
| Incoming agent | No implementation task assigned by this document; declare exact task/base/files before editing and review existing work |
| Shared-doc/integration reviewer | Unassigned; coordinate conflicting edits with the task owner; no feature merge authorized here |
| Windows execution | Awaiting suitable Windows machine/operator; no runtime results supplied by this audit |
| Separate GitHub-connected agent | Coordinate through commits and shared docs; no unseen activity or live ownership is assumed |

Avoid concurrent edits to telemetry contracts, controller/native application or
shared docs without agreement. Preserve unrelated staged/untracked work. Never
force-push or merge unrelated branches without authorization. Record exact delivery
SHA after publication, checks, limitations and next owner; unmerged is not baseline.

## Environment, commands and Windows handoff

Prior verified toolchain: SDK **10.0.404**, MSBuild **18.9.15**, .NET runtime
**10.0.15**, Python **3.9.6** for analyzer tests; see [build provenance](../reference/PHASE1.md#1-reproducible-build-baseline).
Current IDE discovery during this audit reports SDK **11.0.100 ARM64** and
Microsoft.NETCore.App/Microsoft.AspNetCore.App **11.0.0**. It does not establish a
system .NET 10 installation or reproduce the old runs. No SDK upgrade/pin is
introduced; there is no repository SDK pin or package lock. Select and record the
actual .NET 10 toolchain when reproducing the recorded evidence.

The frontend/native probe target `net10.0-windows`, x64; portable telemetry,
policy and assertion runners target `net10.0`. No application package references.
Windows runtime requires x64 .NET 10, Windows 10 build 19041+ graphics desktop,
compatible GPU/driver and a licensed external engine; native dependencies still
need inspection. ETW needs appropriate permissions; the manifest is `asInvoker`.

Run from the repository root **on the branch that contains each project**:

```sh
dotnet --info
dotnet --list-sdks
dotnet --list-runtimes
dotnet build openls -c Release
dotnet build probe -c Release
dotnet build experiments/native-fg-probe -c Release
dotnet run --project experiments/native-fg-probe-checks -c Release
python -m unittest discover -s experiments/native-fg-probe -p test_analyze.py
# Phase 2/age/low-latency/Phase 3 descendants:
dotnet run --project tests/telemetry-checks -c Release
dotnet run --project experiments/telemetry-perf -c Release
# Phase 3 branch only until integration:
dotnet run --project tests/policy-checks -c Release
# Low-latency branch only until integration (builds here; runs on Windows):
dotnet build experiments/telemetry-latency -c Release
```

Assertion runners use exit codes, **not `dotnet test`**. Check every command.
`--no-build` requires a successful prior build. The Win32 probe's reported CS8632
warning predates this work; hotkey/Win32 smoke checks do not validate FG policy.
Offline builds need cached SDK/reference packs; offline cross-publish additionally
needs the Windows x64 apphost pack (10.0.15 in recorded runs).

```sh
dotnet publish openls -c Release -r win-x64 --self-contained false -o openls/bin/win-x64
dotnet publish experiments/native-fg-probe -c Release -r win-x64 --self-contained false -o experiments/native-fg-probe/bin/win-x64
# On the low-latency branch:
dotnet publish experiments/telemetry-latency -c Release -r win-x64 --self-contained false -o experiments/telemetry-latency/bin/win-x64
```

Use the published folder and installed Windows x64 .NET 10 runtime. A macOS
default build apphost is not a Windows executable. [justfile](../../justfile) offers
existing PowerShell build/publish/probe/diagnose/startup recipes; it does not run
the newer suites. Do not commit generated packages or engine files.

Windows operator entry points: [native probe runbook](../../experiments/native-fg-probe/README.md),
[Phase 2 acceptance][phase2-tests] and [dual-path comparison utility/runbook][latency-tests].
Record exact source/tool/engine versions/hash, OS/GPU/driver/display, workload
PID/HWND/chain attribution and QPC domain. Validate WGC and DXGI independently.
Measure delivery tails, endpoint/read age, drop/recovery/window/persistence delay,
permissions/loss, process/session replacement, teardown, continuity, long-run
memory/CPU/GPU cost and dedicated input latency. Preserve failed/unavailable
trials. Agree numeric budgets before acceptance; <100ms delivery and ~250ms
protective observations are investigation targets, not obtained Windows results.

[main]: https://github.com/lafiean/openls/tree/6d3b4f503b1e87b99c6efcfc11897893481b2a18
[phase1]: https://github.com/lafiean/openls/tree/e9d0ebd8699fe93c118cf28bb16f15ad3e8ba40c
[phase2]: https://github.com/lafiean/openls/tree/2e2ef974ffb8637a1f9315efc1df4e94e1259e67
[age]: https://github.com/lafiean/openls/tree/789e254c5a269d0f39e8819710f5b0765c3f5888
[phase3]: https://github.com/lafiean/openls/tree/728bd8b46fc64731edaefda5919a28149e975831
[latency]: https://github.com/lafiean/openls/tree/bd7c4f4cbb207cae02f8d623f85776f5740c2ee9
[telemetry-source]: https://github.com/lafiean/openls/blob/2e2ef974ffb8637a1f9315efc1df4e94e1259e67/telemetry/Telemetry.cs
[phase2-adapter]: https://github.com/lafiean/openls/blob/2e2ef974ffb8637a1f9315efc1df4e94e1259e67/openls/EtwFps.cs
[freshness-source]: https://github.com/lafiean/openls/blob/789e254c5a269d0f39e8819710f5b0765c3f5888/telemetry/TelemetryFreshness.cs
[delivery-source]: https://github.com/lafiean/openls/blob/bd7c4f4cbb207cae02f8d623f85776f5740c2ee9/telemetry/DeliveryMeasurements.cs
[latency-utility]: https://github.com/lafiean/openls/blob/bd7c4f4cbb207cae02f8d623f85776f5740c2ee9/experiments/telemetry-latency/Program.cs
[policy-source]: https://github.com/lafiean/openls/blob/728bd8b46fc64731edaefda5919a28149e975831/policy/ResponsivenessPolicy.cs
[phase2-tests]: https://github.com/lafiean/openls/blob/2e2ef974ffb8637a1f9315efc1df4e94e1259e67/docs/PHASE2_TESTING.md
[age-progress]: https://github.com/lafiean/openls/blob/789e254c5a269d0f39e8819710f5b0765c3f5888/docs/PROGRESS.md#measurement-age-follow-up-2026-12-02
[latency-tests]: https://github.com/lafiean/openls/blob/bd7c4f4cbb207cae02f8d623f85776f5740c2ee9/docs/TELEMETRY_LATENCY.md
[phase3-tests]: https://github.com/lafiean/openls/blob/728bd8b46fc64731edaefda5919a28149e975831/docs/PHASE3_TESTING.md
