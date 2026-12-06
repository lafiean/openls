# Task board archive (through 2026-12-05)

**Metadata** — Scope: superseded task-board rows and completed handoff prose.
Status: historical evidence; not current ownership. Load: provenance only.
Related: [ACTIVE_TASKS](../ACTIVE_TASKS.md), [PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md),
[STATE_DETAIL_2026-12-05](./STATE_DETAIL_2026-12-05.md).

This page preserves the full 2026-12-04/05 [ACTIVE_TASKS](../ACTIVE_TASKS.md) board,
including every completed row's evidence and the long handoff prose beneath it.
It was archived by the 2026-12-06 documentation consolidation. Relative links were
rebased one directory deeper; wording, commits, hashes, counts and limitations are
unchanged. Current ownership and next actions live only in
[ACTIVE_TASKS](../ACTIVE_TASKS.md).

---

# Active tasks and ownership

**Metadata** — Scope: current work board. Status: current. Load: always (Tier 0).
Related: [INDEX](../INDEX.md), [PROJECT_STATE](../PROJECT_STATE.md),
[history archive](./PROGRESS_ARCHIVE.md).

Claim a row before editing by replacing `unassigned` with your agent/role and the
current date. One owner per row; coordinate before touching the same subsystem or
shared docs. An old handoff is not a lock. Move finished rows to
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md) with exact commits, checks,
limitations, and next action. Do not delete history.

| ID | Task / owner | Branch / base | Scope | Depends / blockers | Next action |
|---|---|---|---|---|---|
| CONSOLIDATION-001 | Repository consolidation — Copilot SDK agent 2026-12-03 (start `d61db95`) | `development` (from `testing/win001-toolkit` tip `d61db95`; no change to `main` `be23501`) | Create permanent `development` from integrated history, adapt coordination docs to the two-branch model, retire redundant refs after ancestry verification | None; all candidate branches verified ancestors of `d61db95` | Complete (see below); no feature behavior added |
| WIN-001-C1 | Windows toolkit launcher correction — Copilot SDK agent 2026-12-03 (start `d2fbf54`) | `development` (content was delivered on now-retired `testing/win001-toolkit`; launcher fix `ca3ae2f`) | Fix empty `-ArgumentList`, unreliable exit codes, argument quoting and process cleanup in `tools/win001/scripts`; add launcher regression test; refresh package/manifests/provenance | Windows host evidence from WIN-001 initial session | Complete: corrected launchers ran on Windows (exit 0, 30/30 checks); see WIN-001-C2 |
| WIN-001-C2 | Windows DXGI workload runtime correction — Copilot SDK agent 2026-12-03 (start `606077e`) | `development` (implementation `907032a`) | Correct the FLIP_DISCARD buffer-access strategy and D3D11 context vtable indices, add graphics diagnostics and a standalone smoke mode, fix Python-alias/unittest/Steam registry PowerShell defects, refresh regression checks and full/incremental packages | Complete: graphics smoke passed on Windows; native baseline exposed a probe foreground guard failure | See WIN-001-C3 |
| WIN-001-C3 | Native probe foreground validation and Windows runtime corrections — Copilot SDK agent 2026-12-04 (start `d857f42`; implementation `6aeb690`; package `0dac301`) | `development` (implementation `6aeb690`, package source `0dac301`; no promotion) | Instrument the exact foreground/ownership/callback predicate, add a pure focus classifier and deterministic cases, keep the guard fail-closed by default with an opt-in engine-output policy, replace the two verified local PowerShell patches, refresh launchers/docs/packages | Complete: strict WGC baseline `20261204-010200-native-baseline-wgc-r1` produced the precise focus record (null Win32 foreground, engine-resolved target, active callback) | See WIN-001-C4 |
| WIN-001-C4 | Post-activation focus settlement diagnostic — Copilot SDK agent 2026-12-04 (start `1aa260e`; implementation/package `f2a2d72`) | `development` (implementation `f2a2d72` from `1aa260e`; no promotion) | Add a pure bounded settlement classifier for a transient null Win32 foreground immediately after activation: only while the target/callback/engine identity remain valid, 250 ms deadline, 15 ms sampling, fail-closed timeout, no settings during settlement, no repeated grace later, restart treated separately; deterministic cases; docs and packages | Complete: `99` probe checks; packages `f2a2d72` staged; C4 probe not yet run on Windows | Run the C4 strict WGC (then DXGI) baseline, review `focus_settlement` records; do not retry a null foreground with `-FocusPolicy engine-output` |
| WIN-001-C5 | Telemetry marker file sharing correction — Copilot SDK agent 2026-12-04 (start `3e273c1`; implementation/package-source `c08e3cd`) | `development` (implementation `c08e3cd` from `3e273c1`; no promotion) | Shared `steps.csv` reader with `FileShare.ReadWrite`, incomplete trailing record handling, fail-closed marker validation, portable regression checks, documentation and packages | C4 package deployed on Windows; C3 telemetry matrix reproduced exit 2 from sharing violations | Complete: commit `c08e3cd`, packages staged, pushed to `origin/development`; coordinator reruns the telemetry/policy matrices on Windows |
| WIN-001-C6 | Native capability launcher/journal correctness — Copilot SDK agent 2026-12-04 (start `b52e318`) | `development` (from `b52e318`; no promotion) | Fix `Get-ProbeJournalStats`/`Test-NativeCapabilities`: real JSONL schema mapping, terminal `session_end`+`journal_end` semantics, fail-closed malformed/truncated/duplicated/dropped/inconsistent evidence, PowerShell 5.1-safe collection, per-trial evidence retention, nonzero exit on error/zero trials, baseline gate policy/API/hash validation, sanitized regression fixtures | C5 complete; operator evidence in ignored `artifacts/win001-evidence/f2a2d72` | Complete: implementation/package source `d914cca`, packages staged and pushed to `origin/development`; Windows PowerShell 5.1 rerun is the coordinator's gate |
| WIN-001-C6F-C8 | Consolidated C6 follow-up, C7 matrix reporting and C8 overhead integration — Copilot SDK agent 2026-12-04 (start `bb5b4e2`; package base `d914cca`) | `development` (commits `d4e50a9`, `57e678c`, `598f3b9`; no promotion) | Initialize the baseline watchdog sidecar path and add a launcher-level undefined-variable regression; integrate the reviewed telemetry matrix reporting patch, helper, fixtures and fail-closed response policy (D-043); integrate the overhead liveness/duration/summary-validation patch and checks (D-044); refresh packages and records | Complete: C6 baseline/noop/target schedules passed on Windows PowerShell 5.1; C7 Windows PowerShell 5.1 and real matrix still pending; C6 native settings adoption/content unverified | Apply the `598f3b9` update over the `d914cca` installation, run `Test-Environment.ps1`, the C7 checks and a real matrix on Windows PowerShell 5.1, then the strict WGC/DXGI baseline/capability matrix |
| WIN-001-C9 | Diagnostic restart-stop classification correction — Copilot SDK agent S1 (sole tracked writer) 2026-12-04 (start `4d85108`; implementation `12bfab0`, `27d186d`) | `development` from `4d85108`; isolated ignored artifacts in `artifacts/win001-c9-s1`; no promotion | Fail-closed restart diagnostics only: intent-aware `ActivateOutcome` classifier, STA pre-stop guard/sequence check, callback-history overflow rejection, ordered transition with contradictory late callbacks and actual elapsed deadline, rejected-classification logging before throwing, target-foreground guard before restart activation, no settlement grace, journal reader requiring exactly two accepted stop/start pairs and rejecting missing/duplicate/inconsistent evidence | `artifacts/native-restart-review` read; no Windows actuation in this task | Complete (see below); Windows restart rerun is the operator gate |
| WIN-001 | Windows capability/delivery acceptance — operator on the Windows host; toolkit prepared by Copilot SDK agents 2026-12-03/04 | `development` (toolkit content at `d61db95`; C1 launchers and C2 graphics smoke verified; C2 package `907032a`; C3 probe/package `0dac301`; C4 probe/package `f2a2d72`; C5 `c08e3cd`; C6 `d914cca`; C6F/C7/C8 `598f3b9`; C9 base `27d186d`; C10 source `48a1913`, delivery record `93849e3`) | Phase 1 WGC/DXGI, telemetry attribution/clock/loss/delivery, provisional/confirmed timing, automatic-only control, cost | Suitable Windows host/operator; C10 full toolkit and exact-`27d186d` update staged (see [C10 delivery record](../reference/WIN001_TOOLKIT.md#win-001-c10-diagnostic-restart-focus-observation-2026-12-04)) | Apply the C10 update over the exact `27d186d` package; run the strict WGC `restart` trial and review `restart_stop`/`restart_start`, run `Test-Environment.ps1` including the journal, matrix-reporting and overhead checks and the graphics gate, then the strict WGC/DXGI baseline and review `focus_settlement`; do not retry a null foreground with `-FocusPolicy engine-output`; then the C7 checks and a real matrix; publish sanitized engine-scoped evidence; measure Q-024 |
| WIN-001-C11 | C11 probe stability observation implementation and reader corrections — Copilot SDK agent (sole tracked writer) 2026-12-04 (start `6ac6a91`) | `development` from `6ac6a91`; ignored inputs `artifacts/c11-stability-prep`, `artifacts/c11-stability-review`; no promotion | Apply the reviewed C11 diagnostic stability patch (three consecutive same-identity engine-output samples, immutable 250 ms deadline): correct the journal reader for all review findings F1-F12 — strict field presence/types, distinct target vs `outputPid` engine-output identity, non-empty non-shrinking cumulative callback tail/watermark, begin/end ordering with forbidden interior records, integer QPC math, accepted-only spacing, actual `UnInit` call evidence, consecutive/verdict state-machine consistency and one-object-per-line fixtures; add negative regression fixtures for each; update C10 supersession and reader-result documentation | S2 harness and its docs preserved; no Windows execution; no production/native authorization; historical C10 evidence and original failure semantics retained; coupled clean-build fix for the S2 `openls` policy reference | Complete (see below); implementation `7cb7eed`, clean-build fix `2d87fb3`, docs-only delivery commit; packages staged as `win001-toolkit-c11-2d87fb3-r2` (full SHA-256 `a583a0a8…`), update over exact base `48a1913` (`9362b19f…`, reproduces all 370 hashes); this agent releases tracked ownership, and Windows PowerShell 5.1 plus a native C11 run remain the coordinator/operator gate |
| WIN-001-C11F | C11 producer stability-label correction — Copilot SDK agent (sole tracked writer) 2026-12-04 (start `b9c9b90`) | `development` from `b9c9b90`; implementation `a30eee5`, docs `50b06b0`/`a844b49`, corrections `ce2c45a`/`ecaa216` pushed to `origin/development`; ignored raw evidence `/Volumes/Main-Data/OpenLS/results/2d87fb3`; no promotion | Correct the accepted `stability-pending` producer label from the raw window kind to `guard.ForegroundKind`, preserving unresolved raw labels and every identity/callback/timing guard, original rejection and exit 3; add all-three-step label assertions plus a genuine producer-to-reader serialization regression; refresh the unique C11 toolkit and records | Raw restart journal at `2d87fb3` shows pending samples 2–3 carried `foregroundKind:"valid"` while the reader requires `engine-output`; Windows S2 testing runs independently; no Windows execution, native grant, display/security change or GPT delegation | Complete (see below); implementation `a30eee5`; probe `224`, producer-to-reader `22/22`, journal `290/290`, launcher `46/46`, matrix `126/126`, overhead `17/17`, `29` scripts parsed; complete package `376` files / SHA-256 `e466db51…`, update over exact base `win001-toolkit-c11-2d87fb3-r2` SHA-256 `22cfa016…` staged as `win001-toolkit-c11f-a30eee5`; this agent releases tracked ownership, and Windows PowerShell 5.1 / `.NET` 10 execution remains the coordinator/operator gate |
| PHASE4-001 | Serialized native actuation — unassigned | after INT-002 review + WIN-001 | Controller state/settings serialization, manual-stop precedence, verified operations | INT-002 (review complete, now on `development`), WIN-001, native capability evidence | Design under a new authorized task; do not wire the policy into production before then |
| PHASE4-S2-HARNESS | Phase 4 S2 physical shadow validation harness — Copilot SDK agent (sole tracked writer) 2026-12-04 (start `bae5563`; implementation `5766a8e`, delivery record `76a01c5`; acceptance correction `0982f66` from `21d9cef`) | `development` from `bae5563`; ignored staging `artifacts/phase4-s2-selfcontained/harness/`; no promotion | Add a PowerShell 5.1-compatible, auditable physical harness for the self-contained `4a920f7` app: explicit `--dll`, `--capture wgc`, `--no-auto-fg`, `--fg-shadow`, `--fg-target 60`, `--fg-threshold 25`, `--fg-band 5`; stable-45/60 and drop/recovery scenarios with marked holds; bounded startup/activation/terminal/stop deadlines; verified workload foreground/PID, exact startup markers and status callback; ordered post-activation terminal decisions anchored at the activation request (default 20s dwell); no pre-stop workload-targeted Paused/Stopped interruption; workload-live manual stop with new callback, changed-epoch Stopped/UserStopped and no later Running; `--fps-line` context; deterministic parser/fixture checks including pre-activation-stop/stale-epoch/post-stop-Running/incorrect-policy/early-generation negatives; preserve failures and logs; record no output/adoption inference | 480 Hz virtual display is intentional VibeShine transfer and must be preserved; operator-reported Windows standalone `--help`/`--probe` passed with 11 exports, RX 6700 XT core initialization and DWM ~480 Hz; self-contained package staged; Windows execution is the coordinator/operator gate, not this task | Complete (acceptance corrected): implementation `5766a8e`, correction `0982f66`; `36/36` deterministic checks; package manifest `197/197`; standalone stage `artifacts/phase4-s2-selfcontained/harness/` (277-file manifest, sidecar SHA-256 `db0eee669dc5022ae35e6b24cfc9a3c753a5a32d4798c521b6552b4c1b59e995`); archive `phase4-s2-shadow-harness-0982f66.zip` SHA-256 `b1baf4e8edf4700f8a42d435cc0e13a26ae9a1a7e770df5cc22822c8b5aa7af5` staged uniquely as `phase4-s2-shadow-harness-0982f66.zip` with manifest/sidecar and deterministic checks re-verified from the staged copy; not run on Windows; the earlier empty `phase4-s2-shadow-harness-7a1522a` directory is marked `INCOMPLETE-DO-NOT-USE.txt` because the mount reported Resource busy; pushed to `origin/development`; this agent releases tracked ownership, and the coordinator/operator runs Windows PowerShell 5.1 next |
| PHASE4-S2-HARNESS-ROBUSTNESS | S2 harness robustness integration — Copilot SDK agent (sole tracked writer) 2026-12-04 (start `ebdbfa6`) | `development` from `ebdbfa6`; ignored review input `artifacts/phase4-s2-harness-robustness/`; no promotion | Apply the reviewed review-finding patch to the S2 physical harness: one monotonic scenario deadline with per-phase budgets, ownership retained before readiness/identity waits, independently protected cleanup with guaranteed failure-result persistence, bounded asynchronous process-tree termination, monitored terminal persistence, and telemetry-health/attribution-gated `--fps-line` evidence; add the deterministic 39-check orchestration suite and four negative fixtures; keep `Common.ps1`, C11 packages and the `4a920f7` application package unchanged | Windows execution remains the coordinator/operator gate; no production, native, display or security change; operator-approved `RemoteSigned` documented without bypass examples | Complete (see below); implementation `f1f617c`; `42/42` harness and `39/39` robustness checks plus C11 `46/46` launcher, `290/290` journal, `126/126` matrix and `17/17` overhead on the build host; corrected stage `artifacts/phase4-s2-selfcontained/harness-f1f617c/` (282-file manifest, sidecar `79e39766…`) and archive `phase4-s2-shadow-harness-f1f617c.zip` (SHA-256 `61ba3b16…`) staged uniquely in the shared builds area (harness folder `/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-f1f617c/harness/` plus the archive and hash sidecar at the builds root) and re-verified from the staged copy; operator-reported Windows PowerShell 5.1 `36/36` for the pre-correction harness, C11 `494` environment checks and strict WGC baseline pass; this agent releases tracked ownership and the coordinator/operator runs the corrected harness on Windows next |
| PHASE4-S2-PS51 | S2 PowerShell 5.1 correction integration — Copilot SDK agent (authorized sole tracked writer S2) 2026-12-04 (start `9fb4f44`) | `development` from `9fb4f44`; integration `d30df9e`; tested patch from qualification release `phase4-s2-ps51-qualification-4a920f7-24514f8f-r1`; no promotion | Apply the reviewed `ps51-correction.patch` unchanged to the two S2 harness scripts, preserve the exact tested bytes, verify hashes and deterministic suites, update the state/task/toolkit records, and hand off the physical Windows gate; do not rebuild or restage an equivalent package | C11F released tracked ownership; no Windows/native execution, security/display change, package rebuild or production wiring in this task | Complete (see below); integrated hashes `2c525535…` and `f51d6a0c…`; build host `42/42`, `39/39`, 16 correction checks and parser review; C11 launcher `46/46`, journal `290/290`, matrix `126/126`, overhead `17/17`; coordinator-verified reported Windows PowerShell 5.1 `42/42` + `39/39` (`81/81`), exit 0, process `20840`; qualification archive `36879a94…`; physical scenario pending; this agent releases tracked ownership |
| PHASE4-S2-PHYSICAL | S2 stable-45 physical evidence investigation and correction — Copilot SDK agent (authorized sole tracked writer S2) 2026-12-05 (start `0f0ef23`) | `development` from `0f0ef23`; ignored raw evidence `/Volumes/Main-Data/OpenLS/results/4a920f7/20261205-024630-phase4-s2-shadow-stable45-r1`; no promotion | Investigate the failed stable-45 physical run: capture the activation callback HWND→PID identity live and bind it to the receipt instead of re-resolving after teardown, and allow a bounded initial telemetry-warmup prefix before the first valid `--fps-line` sample while rejecting any post-readiness loss; preserve the raw failure; add positive and negative regression fixtures | Exact tested app `4a920f7` unchanged; no Windows execution, native grant, display/security change or GPT delegation | Complete (see below); implementation `af3d3bc`, docs/handoff `c8bf545`; preserved raw failure unchanged; stage/archive `harness-af3d3bc` / SHA-256 `30babb61…`; this agent releases tracked ownership |
| PHASE4-S2-HARNESS-REVIEW | S2 physical retest evidence and five-finding harness review correction — Copilot SDK agent (authorized sole tracked writer S2) 2026-12-05 (start `d630bfe`) | `development` from `d630bfe`; ignored raw retest `/Volumes/Main-Data/OpenLS/results/4a920f7/20261205-030849-phase4-s2-shadow-stable45-r1`; no promotion | Investigate the failed retest and fix the five independently reviewed P2 harness findings: require five healthy attributed readings (warm-up never satisfies the count), capture a nonempty workload process name before cleanup and compare attribution against every reading in the interval, verify owner-process liveness and creation identity at capture and bind the complete receipt (index/HWND/raw/timestamp/status) to the post-boundary callback, bound sample cadence and endpoint freshness through an explicit pre-stop acceptance endpoint, and enforce warm-up elapsed time only with mandatory monotonic timing evidence; add targeted regression fixtures; preserve the failed result and do not modify production telemetry | Exact tested app `4a920f7` unchanged; no Windows execution, native grant, display/security change or GPT delegation; ETW loss cause is investigated from source/logs and reported as observed versus inferred | Complete (see below); implementation `ce39b55`, teardown regression `f9ad474`; retest preserved as `ok=false` with 35/35 `EventLoss`; `42/42` harness and `71/71` robustness plus C11 `46/46`, `290/290`, `126/126`, `17/17`; stage 319 files / `918b596d…`, archive `b3da5cfd…`; this agent releases tracked ownership, and the Windows PowerShell 5.1 physical run remains the coordinator/operator gate |
| ETW-FIRST-FAULT | Opt-in bounded first-fault ETW diagnostics review and integration — Copilot SDK agent (authorized sole tracked writer) 2026-12-05 (start `38d74f6`) | `development` from `38d74f6`; code `9880fe6`; ignored input `artifacts/etw-first-fault-diagnostics`; ignored stage `artifacts/etw-first-fault-diagnostics/integration-9880fe6`; no promotion | Independently review the isolated first-fault patch for concurrency, first-slot reservation, bounded retention, disabled overhead, state semantics, stale epochs, output-worker shutdown and integration compatibility; resolve defects; integrate the exact patch or a minimal correction; rerun deterministic suites; cross-build and stage a self-contained win-x64 diagnostic package with exact manifest/archive/provenance; prepare a separate S2 diagnostic-harness compatibility plan; do not integrate preactivation patches | Preactivation correction patches overlap three modified paths and remain unapplied; no Windows execution, engine/ETW/GPU operation, display/security change or GPT delegation; the existing S2 `4a920f7` gate must reject the new package | Complete (see below); exact patch SHA-256 `6afb4009…` applied unchanged at `9880fe6`; `148` first-fault + `153` telemetry + `1396` delivery + `250` controller + `43` combined + `4563` policy, cross-build 0/0; self-contained package manifest `890f420d…`, archive `e0e518d7…`; S2 plan and review record in the ignored stage; this agent releases tracked ownership and physical qualification remains an operator gate |
| README-001 | Front-page differentiation and permanent vibe-coded identity — Copilot SDK agent (sole tracked writer) 2026-12-04 (start `a6d1c78`) | `development` docs `8c09271`; authorized documentation-only `main` delivery `0ab1538` (README) + `8be7bed` (AGENTS philosophy mirror) from dedicated temporary worktrees | Rewrite `README.md` on both branches: latency-first framing, upstream credit and external-purchase prerequisite, responsiveness-versus-max-FPS rationale, permanent 100% vibe-coded development section, objectives versus shipped behavior, inherited selector versus development-only `--fg-shadow` observer, accurate evidence labels, deployment status, preserved installation/options/ABI detail and license attribution; record the philosophy in `AGENTS.md` and the shared docs | No conflicting writer; `main` code, capture, telemetry and policy untouched; no promotion or branch merge | Complete; documentation-only, no Windows runtime claim |
| README-PROGRESS-002 | Front-page progress checklist and evidence refresh — Copilot SDK agent (authorized sole tracked documentation writer) 2026-12-05 (start `7bfb42a`) | `development` docs from `7bfb42a`; authorized README-only `main` delivery from `8be7bed` in a dedicated temporary worktree; no promotion | Add the active-development warning and six-workstream checkbox checklist to both READMEs; distinguish the buildable inherited frontend from the not-ready latency-first controller; record the operator-confirmed reference-playback Stage A/B, the `f9ad474` Windows PowerShell 5.1 result and the isolated acquisition/capability-v2/preactivation/config status in PROJECT_STATE and VALIDATION; add the AGENTS checklist-maintenance rule; preserve attribution, MIT and vibe-coded identity | No conflicting tracked writer; previous ETW owner released; isolated DeepSeek preactivation review and two GPT prototypes stay untouched and active; no implementation promotion, native execution, issue creation or user-settings change | Complete (see below); published `9c294ed` on `origin/development` and README-only `eadbc7c` on `origin/main`; this agent releases tracked ownership |

PHASE4-S2-HARNESS-ROBUSTNESS (Copilot SDK agent, sole tracked writer,
2026-12-04) integrated the reviewed S2 physical-harness robustness patch on
`development` from start `ebdbfa6` as implementation `f1f617c`. The patch renames
the foreground helper's `$pid` local (read-only `$PID` collision) to `$ownerPid`,
replaces phase-local timeouts with one monotonic `Stopwatch` scenario deadline and
per-phase `min(phase, remaining)` budgets, retains workload/app process ownership
on a holder before readiness and identity waits, runs app then workload cleanup as
independently protected steps with retained failures and a guaranteed
`incomplete`/`ok=false` result, drains redirected streams asynchronously before a
bounded kill, monitors terminal persistence across the whole hold, and gates
`--fps-line` evidence on `Running/Valid/Valid` telemetry plus workload PID and
process-name attribution. `Test-ShadowHarness.ps1` grew from `36` to `42` checks
and the new `Test-ShadowHarnessRobustness.ps1` adds `39`; both pass on the build
host (macOS ARM64, PowerShell 7.7.0) from the worktree and the staged archive.
C11 regressions still pass: launcher `46/46`, journal reader `290/290`, matrix
reporting `126/126`, overhead `17/17`. `Common.ps1`, the C11 packages and the
`4a920f7` application package are unchanged; no production, capture, display or
security setting was changed. The operator reported Windows PowerShell 5.1
results for the pre-correction harness (`36/36`), C11 `Test-Environment.ps1`
(`494` checks) and the strict WGC baseline; those are reported, not rerun here,
and do not verify the corrected bytes. The operator approved `RemoteSigned`;
tracked and staged runbooks use plain `-File` invocation with no `Bypass` example.
The corrected stage `artifacts/phase4-s2-selfcontained/harness-f1f617c/`
(282 manifest files, sidecar `79e3976634a755cffaa50d808089dd427d61a6096f160b6bc76ca664746b0440`)
and archive `phase4-s2-shadow-harness-f1f617c.zip`
(SHA-256 `61ba3b165944659352d249ae091a73ee3134a990eb44f1be11e4614462d2c192`) are
staged uniquely in the shared builds area (harness folder at
`/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-f1f617c/harness/`, with
the archive and `.sha256.txt` sidecar at the builds root) and re-verified from the
staged copy. PowerShell 5.1 execution, Win32/hotkey/ETW
behavior, shutdown and adoption remain the coordinator/operator gate. This agent
releases exclusive tracked ownership.

PHASE4-S2-PS51 (Copilot SDK agent, authorized sole tracked writer S2, 2026-12-04)
integrated the coordinator-tested PowerShell 5.1 correction on `development` from
start `9fb4f44` as integration `d30df9e`, pushed to `origin/development`, after
C11F released tracked ownership. The reviewed
`ps51-correction.patch` (SHA-256
`5dc6ec9d7824424711e7df7345f4faa0c14092bdff6a709c7e1f079cefd5fa41`) from
qualification release `phase4-s2-ps51-qualification-4a920f7-24514f8f-r1` applied
cleanly and changed only `tools/win001/scripts/ShadowHarnessCommon.ps1`
(`2c525535…`) and `tools/win001/scripts/Test-ShadowHarnessRobustness.ps1`
(`f51d6a0c…`); those are exactly the tested bytes. The correction replaces the
three-argument `Join-Path` Windows PowerShell 5.1 cannot bind, separates a
launched `taskkill /T /F` request (`Forced`) from confirmed exit, retains
`taskkill` exit/timeout/drain failures even after a successful fallback, fixes the
null-process error array, and propagates returned termination errors and
unconfirmed exits through independent cleanup into failed-result persistence.
Build-host reruns (macOS ARM64, PowerShell 7.7.0) passed `42/42`, `39/39`, the 16
correction checks and the parser/two-argument-`Join-Path` review; C11 regressions
remained launcher `46/46`, journal `290/290`, matrix `126/126` and overhead
`17/17`. The coordinator-verified reported Windows PowerShell 5.1 results are
`42/42` and `39/39` (`81/81`), exit 0, process `20840`, for qualification archive
`36879a940fa8f751550d1962d809b924c33cfa22376bd4191074895e258f5279`. No package was
rebuilt or restaged because the tested archive already carries these bytes; the
application and C11 packages are untouched. The physical
`Test-ShadowPolicy.ps1` scenario remains the coordinator/operator gate, and no
Windows runtime, adoption, capture-continuity or latency claim is made. This agent
releases tracked ownership.

PHASE4-S2-PHYSICAL (Copilot SDK agent, authorized sole tracked writer S2,
2026-12-05) investigated the preserved failed stable-45 run
`/Volumes/Main-Data/OpenLS/results/4a920f7/20261205-024630-phase4-s2-shadow-stable45-r1`
(raw `ok=false` retained). The schedule, shadow policy sequence, manual stop and
cleanup all passed; the scenario failed on two independent conditions. Root cause
of the identity failure: the harness re-resolved `GetWindowThreadProcessId` for the
activation callback HWND in the evaluation block, which runs after the workload
cleanup in `finally` had already closed the window, so the destroyed window's
lookup returned PID `0` and the check reported a mismatch even though
`activationCallbackHwnd` equaled the workload HWND. Root cause of the measurement
failure: the first six post-activation `--fps-line` readings were
`Running/Warmup/Warmup` and the evidence gate required every attributed reading to
be `Running/Valid/Valid`, so a bounded telemetry warm-up prefix was counted as
failure. The correction captures the HWND→PID identity live, at the same
observation that binds the callback receipt (index/HWND/raw/timestamp), and
rejects any receipt that was not captured live; it allows a bounded initial
warm-up prefix (reading and elapsed-time limits) before the first valid sample and
rejects any unhealthy reading after readiness, any never-valid run and any
allowance overrun. No post-teardown identity resolution remains.

Checks (build host macOS ARM64, PowerShell 7.7.0): `Test-ShadowHarness.ps1`
`42/42`; `Test-ShadowHarnessRobustness.ps1` `51/51` (up from `39`), adding bounded
warm-up positive/negative, post-readiness-loss, never-valid/overrun, live-receipt
positive and fail-closed negative cases plus a static assertion that `WindowPid`
is never called after cleanup. C11 regressions: launcher `46/46`, journal reader
`290/290`, matrix reporting `126/126`, overhead `17/17`. Analysis-only replay of
the preserved raw log through the corrected evaluator classified the six initial
warm-up readings as bounded (`6.471 s`) and the following 18 as healthy (native
45, output 100..120); the preserved `result.json` remains `ok=false` and is not
rewritten. The replay is not a rerun and does not establish live identity for the
historical run.

Delivery: implementation `af3d3bc`; docs/handoff `c8bf545`; unique stage
`artifacts/phase4-s2-selfcontained/harness-af3d3bc/` (285 manifest files, sidecar
`a965043a187c02fa604f208de7289a541a4621095381b564cf428041aa8c85ef`) and archive
`phase4-s2-shadow-harness-af3d3bc.zip` SHA-256
`30babb6156869416b7a89830ddd5dfe8b31016e7cda18e09b4821c893b11bd1e`, staged
uniquely at
`/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-af3d3bc/harness/` plus
the archive and sidecar at the builds root; both suites pass and all 285 manifest
entries verify from the shared staged copy. `artifacts/` is gitignored, so the
archive is staged rather than committed; the corrected scripts, fixtures and
tracked runbook/docs are committed on `development` and pushed to `origin`.

Limitations: no Windows execution, engine/ETW/hotkey/capture run or native grant;
PowerShell 5.1 compatibility is reviewed and statically asserted only. Identity
cannot distinguish delayed same-HWND callbacks, and the warm-up allowance is a
measurement gate, not adoption. Next owner: the coordinator/operator runs
`Test-ShadowPolicy.ps1` under Windows PowerShell 5.1 with the `af3d3bc` stage,
keeps every run directory including failures, and does not treat the analysis
replay as a pass. This agent releases tracked ownership.

PHASE4-S2-HARNESS-REVIEW (Copilot SDK agent, authorized sole tracked writer S2,
2026-12-05) investigated the failed physical retest
`/Volumes/Main-Data/OpenLS/results/4a920f7/20261205-030849-phase4-s2-shadow-stable45-r1`
and fixed the five independently reviewed P2 findings in the S2 harness. The
tested `4a920f7` application, `Common.ps1`, production telemetry, capture, display
and security settings are unchanged. No Windows execution or native grant occurred.

Retest evidence (observed, not rerun): `ok=false` after `37.752 s`. The activation
receipt is correct: `activationCallbackHwnd=4259988`, `Pid=17280`,
`CapturedLive=true`, `WindowAlive=true`, and the HWND/PID match the workload.
All `35/35` post-activation `--fps-line` samples are
`EventLoss/EventLoss/EventLoss`; there is no `Running/Valid/Valid` sample and no
Running decision. Schedule, policy sequence and cleanup therefore have no
post-activation decision to accept. The preserved `result.json` (SHA-256
`b60894bb…`) and `shadow.stdout.txt` (`6a08973f…`) are not rewritten or
reclassified. The old receipt schema did not record owner-process creation
identity, so live identity for the historical run cannot be retroactively
established.

ETW investigation (source/logs only; production telemetry was not modified):
`openls/EtwFps.cs` latches `TelemetryHealth.EventLoss` fail-closed when the 20 ms
`ControlTrace(QUERY)` sees nonzero `EventsLost`, `LogBuffersLost` or
`RealTimeBuffersLost`, or when the bounded event queue/history reports loss. The
preserved artifacts record only the resulting token, not which counter fired or
its value, so the exact cause is **not established**. Session-level loss is the
more likely candidate than internal queue overflow (8192-event queue, 10 ms drain
and roughly 165 presents/s); source-derived but unverified contributors include
verbose DXGI collection on the 480 Hz virtual-display host, the interval between
provider enablement and `ProcessTrace` consumption, fixed 64 KiB/8..64 buffers,
and host ETW/CPU contention. The same app package and host summary produced
healthy measurement evidence at `20261205-024630`, so neither the harness scripts
nor the app bytes explain this loss. A corrected-evaluator replay of the retest
log still fails (35 readings, 0 healthy, cadence 1.001 s, timing valid); the
earlier run's 6-reading warm-up and 18 healthy readings replay as passing
measurement evidence (analysis only; its historical identity failure remains).

Harness fixes (implementation `ce39b55`; teardown regression `f9ad474`): the
five-sample gate now counts only healthy attributed readings; the workload
process name is captured live before cleanup (empty fails closed) and PID/process
attribution is compared against every reading in the acceptance interval;
capture verifies owner-process liveness and creation identity and binds the
complete receipt (index/HWND/raw/timestamp/status) to the post-boundary callback;
an explicit pre-stop acceptance endpoint bounds sample cadence, initial silence
and tail freshness while post-stop teardown stays outside the interval; and warm-up elapsed time requires a parseable activation
timestamp plus a monotonic endpoint (`00:00:00.000` is valid, midnight rollover is
reconciled, missing/backwards timing fails closed). `-MaximumSampleGapSeconds`
(default 3, valid 0.001-30) is the only new harness option. Ten new fixtures and
twenty targeted robustness checks were added, including a post-stop teardown
exclusion case.

Checks (build host macOS ARM64, PowerShell 7.7.0): `Test-ShadowHarness.ps1`
`42/42`; `Test-ShadowHarnessRobustness.ps1` `71/71` (up from `51`); all 29
`tools/win001/scripts` scripts parse. C11 regressions: launcher `46/46`, journal
reader `290/290`, matrix reporting `126/126`, overhead `17/17`. The stage was
re-verified from both the repository copy and the shared builds copy.

Delivery: implementation `ce39b5551d069d119208313117e5d0f78bfdf7a8`; teardown regression
`f9ad47495da326164674a8e5962aa36d99ccc0cd` from
synchronized `d630bfe`; unique ignored stage
`artifacts/phase4-s2-selfcontained/harness-f9ad474/` (319 manifest files, manifest
SHA-256 `918b596d11fd139b1a9b82e20af7b3107901a1f788f0df7ea0ff91c346f3bc46`) and
archive `phase4-s2-shadow-harness-f9ad474.zip` SHA-256
`b3da5cfd2e29e3568a1268a25a243b5f953a8f147b412ceb415bd0476d141c81`, staged
uniquely at
`/Volumes/Main-Data/OpenLS/builds/phase4-s2-shadow-harness-f9ad474/harness/` plus
the archive and sidecar at the builds root; all 319 manifest entries and the
archive hash verify, and both suites pass from the shared staged copy. `artifacts/`
is gitignored, so the stage is not committed; scripts, fixtures and docs are on
`development`.

Limitations: no Windows execution of these bytes, engine/ETW/hotkey/capture run or
native grant; PowerShell 5.1 compatibility is reviewed and statically asserted
only. The ETW loss cause is inferred, not established, and no counter-level
diagnostic exists in the preserved run. Identity still cannot distinguish delayed
same-HWND callbacks, the warm-up allowance remains a measurement gate rather than
adoption, and the corrected evaluator replay is not a rerun. Next owner: the
coordinator/operator runs the `f9ad474` stage's `Test-ShadowPolicy.ps1` under
Windows PowerShell 5.1, preserves every run directory including failures, and
keeps the ETW-loss investigation separate from gate changes. This agent releases
tracked ownership.

ETW-FIRST-FAULT (Copilot SDK agent, authorized sole tracked writer, 2026-12-05)
independently reviewed the isolated first-fault diagnostics artifact delivered
by the GPT writer, integrated the reviewed patch unchanged at `9880fe6` from
synchronized `38d74f6`, and staged a self-contained `win-x64` diagnostic package.
The exact patch (SHA-256
`6afb4009d57d6565cf85dd7c4ba15729ae5ac6900a496a48ab24f79a9f638be2`, base
`d630bfe`) applied cleanly to `38d74f6`; a fresh replay reproduced all `45`
pinned source hashes with zero mismatches. No code correction was required.

Review disposition: `FaultScope` reservation/publication is `Interlocked`-based
and the output cursor is single-worker-owned (a 1000-producer test passed 20/20
repeated runs); a reservation precedes evidence construction, nine unique slots
cannot be overwritten, and attempts beyond nine are counted by reason; retention
is bounded at 9 records per scope and 1 session plus 8 epochs (81 records);
disabled mode creates no journal, no fault delegate and no raw-loss tuple write,
and the healthy ETW path adds no diagnostic allocation; diagnostics never mutate
health, validity, loss latches, policy or native state; an old callback's
captured epoch cannot be relabeled into a new epoch; the 100 ms bounded worker
join can lose final records only when the sink blocks (documented). The existing
`pid != NativePid && pid != OutputPid` return makes the new
`NativePid ? Native : Output` write equivalent to the old two-branch write
(source-verified).

Artifact provenance: `review-input-sha256.txt` pins `result.txt` at
`542166a3…`, but the delivered file is `44fd6f82…` and three minutes newer. The
pin is stale and preserved unrewritten; the patch hash, 45-file source manifest
and fresh replay agree, so the reviewed source identity is unaffected.
`final-head.txt` records `ce39b55` (a descendant of the base); the delivery
states live HEAD advanced and was not adopted.

Evidence (macOS ARM64, SDK 11.0.100, runtime 11 via roll-forward):
`tests/first-fault-checks` `148` PASS; `153` telemetry + `1396` delivery; `250`
controller; `43` combined; `4563` policy. Windows-target Release cross-build:
0 warnings, 0 errors. Self-contained `win-x64` publish from `git archive
9880fe6` (252 tracked files): 194 app files, `Microsoft.NETCore.App` 10.0.15
app-local, no PDB or `Lossless.dll`, embedded version
`1.0.0+9880fe6`; package manifest SHA-256
`890f420d4a56327a70994c386da3663b4c4027f08bd40b6337cffac111ec76a9`, archive
SHA-256 `e0e518d7c5cbc89649a1cd51bb0b570014e1491461da421f3cbcc7a4a4fb0e73`.
The ignored stage also contains the review record, suite/build logs and the S2
compatibility plan: the existing S2 gate is bound to `4a920f7` package identity
and must continue to reject these different binaries and the intentional
diagnostic stderr channel; a separate authorized stage is required.

Coordination: the isolated preactivation correction patches are pinned at
`d630bfe` and modify `telemetry/DeliveryMeasurements.cs`, `telemetry/Telemetry.cs`
and `openls/EtwFps.cs`. They were not integrated. Their owner must rebase and
re-review against `9880fe6` or later; the first-fault hooks are additive
diagnostics and do not change delivery accounting, identity, policy, recovery or
validity. This task did not touch preactivation artifacts.

Limitations: no Windows execution, ETW session, engine load, GPU/display
observation or native qualification; diagnostics are not a measured production
cost budget; blocked stderr/worker failure/crash can lose final records; absence
of emitted faults is not proof of healthy collection. `experiments/telemetry-
latency` and `experiments/policy-observer` already fail to compile at base
`38d74f6` with CS0234 (`OpenLs.Telemetry` not visible through their `openls`
project reference); that is pre-existing and was not changed here. Next owners:
the operator runs a separately authorized physical trial with preserved
failures; the S2 harness owner reviews the compatibility plan; the preactivation
reviewer rebases. This agent releases tracked ownership.

README-001 front-page differentiation (Copilot SDK agent, sole tracked writer,
2026-12-04) delivered documentation-only commits on both permanent branches from
start `a6d1c78`. On `development`, `8c09271` rewrites `README.md` and adds the
permanent 100% vibe-coded rule to `AGENTS.md`; on `main`, `0ab1538` changes
`README.md` only (`be23501..0ab1538`; no code, no merge, no promotion). Both
READMEs now state the latency-first objective and the fork's second objective, an
experiment in fully AI-driven development; credit `Jossec101/openls` and preserve
MIT; require an externally purchased Lossless Scaling install; explain why
responsiveness matters more than maximum output FPS; list cap, native-FPS
floor/bypass, hysteresis, rolling averaging and capture-preserving switching as
objectives, not shipped control; separate the inherited `AutoFrameGen` selector
from the development-only, observe-only `--fg-shadow`; label telemetry validation
as deterministic/simulated only, with no Windows acceptance run; and state that
self-contained deployment is pending, with no download links. Checks: relative
link, anchor and trailing-whitespace validation for both READMEs plus staged-diff
scope review; documentation-only, so no build or engine run, and no Windows
runtime claim. `main`'s `AGENTS.md` was intentionally left unchanged under the
README-only main scope; future work starts from `development`, where the rule is
recorded. An authorized follow-up, `8be7bed`, adds the same permanent
philosophy section to `main`'s `AGENTS.md` (`AGENTS.md` only, no code), so both
permanent branches now record the rule. Next action: none; documentation-only.

README-PROGRESS-002 (Copilot SDK agent, authorized sole tracked documentation
writer, 2026-12-05) refreshed the front page on both permanent branches from start
`7bfb42a` (`development`) and `8be7bed` (`main`). Both READMEs now open with a
GitHub `[!WARNING]` that separates the buildable inherited frontend from the
not-ready new latency-first controller and states that no public release exists.
A `development` checklist covers six workstreams — native research, telemetry,
responsiveness policy, native integration, independent output verification and
configuration/release — with explicit design/managed/physical/isolated/integrated
labels, checked only where linked evidence supports the milestone. It records the
`9880fe6` first-fault integration and `148` managed checks, the `f9ad474` Windows
PowerShell 5.1 `42/42` + `71/71` result, both preserved stable-45 physical
failures, the `239/239` reference-playback manifest and `5/5` raw/PGM/RGBA
parity, the operator-confirmed `20261205T041245` visual smoke (exit 0, complete
13-record journal, `7/7` hashes, no acquired pixels or adoption), and the
in-progress isolated acquisition/capability-v2, preactivation review and
design-only configuration work. Stale "no Windows execution" and "no packaging"
claims were corrected while internal test packages remain explicitly distinct
from a public release; `main` remains the inherited baseline. `Build and run` is
now labelled development/testing. `AGENTS.md` on `development` gains the
checklist-maintenance rule. Checks: Markdown link/anchor and checkbox validation,
trailing-whitespace review, staged-scope review (README-only on `main`); docs-only,
so no build, engine run, Windows execution, issue creation or user-settings
change. Limitations: Windows Stage B evidence is operator-confirmed, not
independently rerun here; the checklist is a summary and detailed evidence stays
in PROJECT_STATE/VALIDATION. Published `9c294ed` on `origin/development` and
`eadbc7c` on `origin/main` (README only; `8be7bed..eadbc7c`). Next owner: none;
documentation-only. This agent releases tracked ownership.

WIN-001-C11 probe stability observation and reader corrections (Copilot SDK agent,
sole tracked writer, 2026-12-04) applied the reviewed C11 patch against
`development` at `6ac6a91` and corrected the independent review findings. The C10
single-sample `restart_focus_*` classifier is superseded: `RestartFocusObservation`
is removed, `RestartStabilityObservation` requires three consecutive observations
of the same verified engine-output identity at least 10 ms apart inside one
immutable `restartReturnedQpc + frequency * 250 / 1000` deadline, and `Program.cs`
emits `restart_stability_begin/sample/error/end`. The original restart rejection,
rethrow, exit code 3, failure record and `UnInit` cleanup are unchanged; no native
call or production path was added. The reader (`Get-ProbeJournalStats`) now
enforces the review fixes: F1 re-derives a distinct visible engine-output identity
owned by the session `outputPid` (never the target itself); F2 requires every
security-relevant field and timestamp to be present instead of defaulting to zero;
F3 requires a non-empty non-shrinking cumulative callback tail whose latest entry
matches the watermark and never regresses; F4 requires every sample strictly
between one begin/end, the rejection before and the failure after, with
`call_*`/`restart_*`/`focus`/`session`/`phase`/`cleanup_failure` records rejected
inside; F5 uses the probe's integer QPC arithmetic; F6 applies spacing only to
accepted samples; F7 requires the actual error-free `UnInit` `call_end`; F8
validates the consecutive/verdict state machine and `confirmedSamples`; F9
cross-checks step/deadline/ended/verdict fields; F10 normalizes every fixture to
one JSON object per line; F12 records the C10 supersession. Deterministic checks
grew to `218` probe cases (integer-truncation and accepted-only-spacing controls);
the journal reader grew to `290` checks over `27` C11 fixtures (positive
frequency-rounding and near-deadline-null controls plus a negative fixture for
each finding); launcher `46/46`, S2 harness `36/36`, matrix `126`, overhead `17`,
policy `4563`, combined `43`, delivery `1396`, workload `117`, marker `37`, `27`
scripts parsed, `9` + `6` Python cases, and clean `openls`/`probe` cross-target
builds pass. No Windows execution, `.NET` 10 runtime or Windows PowerShell 5.1 run
occurred, so native behavior, adoption, continuity and latency stay unverified.
Packaging from a clean worktree exposed a latent S2 build defect (openls used
`OpenLs.Policy` but referenced only the controller; a clean checkout failed with
CS0234). Commit `2d87fb3` adds the direct `OpenLs.Policy` project reference as a
build-correctness fix only. The complete package (`370` files, SHA-256
`a583a0a8528c206d4e3e326973bf5ccbbd6dceccb35634a1cfd933b189e0fee9`) and the
incremental update against exact base `48a1913` (SHA-256
`9362b19f4b43bfbb3948e151adb4ed6d6197971d6e74e30bb37b8196f2b9246d`, reproducing
all `370` hashes) are staged uniquely as `win001-toolkit-c11-2d87fb3-r2`. An
earlier `-2d87fb3` staging (no suffix) is marked superseded because its packaged
validation metadata understated the fixture count. See the
[C11 toolkit record](../reference/WIN001_TOOLKIT.md#win-001-c11-probe-stability-observation-and-reader-corrections-2026-12-04).
This agent releases exclusive tracked ownership; the coordinator runs Windows
PowerShell 5.1 and the separately authorized native C11 trial.

WIN-001-C11F producer stability-label correction (Copilot SDK agent, sole tracked
writer, 2026-12-04) started at `b9c9b90` and published implementation `a30eee5`,
docs `50b06b0`, verification follow-up `a844b49` and delivery/count corrections
`ce2c45a`/`ecaa216` to `origin/development`.
The raw restart journal at `/Volumes/Main-Data/OpenLS/results/2d87fb3` (journal
SHA-256 `9c391d3e011f8dafbaba26a92a19b559b4f424370317ff477762ba81bd2eb4df`) showed
pending samples 2-3 with `foregroundKind:"valid"`; the reader correctly rejected
them. `RestartStabilityObservation.Evaluate` now emits `guard.ForegroundKind` for
`stability-pending`, while unresolved samples keep raw `null`/`invalid-nonzero`
labels and every identity/callback/timing guard, the original rejection,
`restart_start_rejected`, failure record, exit 3 and `UnInit` cleanup are
unchanged. `RestartStabilityJournal` is the one serialization path used by the
producer and checks. Probe checks grew from `218` to `224` (all three accepted
steps must report `engine-output`, rebuilt run included, raw unresolved labels
retained). `StabilitySerializationChecks.ps1` adds `22` producer-to-reader checks:
the real checks executable serializes three classifier records, they are spliced
into the complete restart fixture, and the reader must report
`confirmed-failed-trial` with zero stability problems; the pre-fix producer fails
this regression and the corrected producer passes. Existing C11 regressions remain
launcher `46/46`, journal `290/290`, matrix `126/126` and overhead `17/17`; `29`
scripts parse. `openls` builds with 0 warnings/errors; `probe` keeps its one
pre-existing CS8632 warning; both probe projects build clean from a clean detached
worktree. A read-only simulation patching only the two pending labels in the
untouched raw journal produced `confirmed-failed-trial`, zero stability problems,
`Completed=false`, exit 3 and `UninitReturned=true`, retaining the restart/failure
problems; no raw evidence was modified. The corrected complete package (`376`
files, ZIP `37,373,991` bytes, SHA-256
`e466db5125f12306677861f87aa89ba61cef598f7ac2776336df67ad94437e3f`) and the
incremental update over exact base `win001-toolkit-c11-2d87fb3-r2` (`23`
update-manifest files: `22` changed/metadata plus `UPDATE.md`; `386,717` bytes,
SHA-256
`22cfa0160e1da2c00b4d9e2cd2e1155d6618fe6961310531c8ef0ddbe21d11d8`) are staged
uniquely as `win001-toolkit-c11f-a30eee5` and
`win001-toolkit-update-c11f-a30eee5.zip`; the update also carries intervening S2
robustness files because the base predates `f1f617c`, and applying it over the
exact base reproduced all `376` complete-package manifest hashes with zero
mismatches. No Windows, `.NET` 10 runtime or
Windows PowerShell 5.1 run occurred, and no adoption, capture-continuity,
output-FPS or latency claim is made. This agent releases exclusive tracked
ownership; the coordinator applies the update over the exact base and runs
`Test-Environment.ps1` plus the separately authorized C11 native run next.

WIN-001-C9 diagnostic restart-stop classification (Copilot SDK agent S1, sole
tracked writer, 2026-12-04) delivered implementation commits `12bfab0` and
`27d186d` on `development` from start `4d85108`; ignored artifacts stay in the isolated `artifacts/win001-c9-s1`
directory. The accepted review (`artifacts/native-restart-review`) showed the WGC
restart control aborting on the intentional toggle-off: `restart-stop-1` returned
`false` while a fresh `status=0 error=0 hwnd=0` callback arrived 0.126 ms after the
call started, and the probe's generic `Call` rejects every `false`. The probe now
classifies that one stop with a pure `ActivateOutcome` gate instead of accepting
`false` or rejecting it blindly: only `restart-stop-N` may return `false`, and
acceptance additionally requires no native error, target identity, an allowed
`ActiveTarget` precheck, an active pre-stop callback with QPC/sequence evidence, a
first fresh disabled callback, an ordered tail with no contradictory late
callback, and the actual arrival inside a bounded 5 s deadline. The pre-stop guard
and status-sequence check run on the native STA in the same dispatch as
`Native.Activate` (the sequence is re-read after the precheck journal write); a
sequence change or callback-history overflow aborts before any item is accepted.
Rejected classifications are journaled (`restart_stop_rejected`/
`restart_start_rejected`) before the failure. `restart-apply` gains an explicit
ownership check, and `restart-start` keeps the generic `false` rejection, requires
a fresh active callback and the exact target foreground, then the ordinary
`ActiveTarget` policy immediately with no settlement grace or relaxed foreground
kind. Native thread error capture and the watchdog are unchanged. The journal
reader now requires exactly two accepted, ordered stop/start pairs with focus and
callback evidence and rejects missing, duplicate, unordered, rejected or paused
`2 -> 1` evidence and any non-restart `false` `Activate`; 12 sanitized fixtures
(`155` checks, 62 new). Checks: `147` probe (48 new), `155` journal, `46/46`
launcher, `153` + `1396` telemetry, `4563` policy, `43` combined, `102` workload,
`37` marker, `24` scripts parsed, `9` + `6` Python; `openls` and `probe` builds
clean. Packages built from a clean `27d186d` worktree with republished win-x64
binaries: complete `313` files, ZIP SHA-256
`55ed836f27f943db229bfdbf31f13de838bba34a46db683193a7375867a0ca1f`; incremental
update against exact base `598f3b9`, `50` files, SHA-256
`b071006f8bb421d957c740080bf20a0b35bffc78ac35e3f3e83473a88009779d` (overlay
reproduced all `313` manifest hashes); staged uniquely as
`win001-toolkit-c9-27d186d` on the shared builds volume (the earlier `12bfab0`
package was superseded within the task). Package source is `27d186d`; the
published delivery commit is the documentation-only successor, and the packaged
tree is identical because only repository docs changed. No production
`openls/*`, controller, ABI, capture, telemetry, policy, manifest or watchdog code
changed; no bypass or DXGI trial was added; C9 has not run on Windows, so restart
capability, teardown completion, adoption, continuity, output FPS and latency
remain unverified. Handoff:
[WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md#win-001-c9-diagnostic-restart-stop-classification-2026-12-04).

WIN-001-C3 native probe foreground validation (Copilot SDK agent, 2026-12-04)
delivered implementation `6aeb690` and package-source metadata `0dac301` on
`development` from start `d857f42`. Operator-reported C2 evidence now includes a
passing Windows graphics smoke
(D3D11 `FLIP_DISCARD`, 180 frames/3 s, 60 FPS) and a first WGC baseline that
reached `status=2 error=0` for the target, then failed the probe's fail-closed
foreground guard. C3 adds a pure `FocusGuard` classifier and structured `focus`
journal records, keeps `strict` as the default, adds the opt-in provisional
`engine-output` policy with engine-host/visibility/top-level/`GetForegroundWindowEx`
identity checks, and rejects unrelated foreground apps, target closure/ownership
changes, callback errors/non-active states, cancellation and watchdog termination.
Engine queries run on the native STA with re-entrant dispatch and error draining.
Checks: `77` probe (23 new focus/ownership/status cases), `102` workload, `153`
telemetry, `1396` delivery, `4563` policy, `43` combined, `37/37` launcher on
PowerShell 7.7, 17 scripts parsed, `9` + `6` Python cases, and the
`Win001.Native` helper compiled on the build host (the two local patches were
separately Windows-verified by the operator). Complete package: `274` files,
79.9 MiB, ZIP SHA-256
`147671f206b12607561595a7d3995216b3cf4ce6dba182df32dc67f9f4a5ac36`;
incremental update against exact base `907032a`: `18` entries, 285,424 bytes,
SHA-256 `9f307bdb2aacb27c119847ee69081977774730c2d509a84bb6ac1edb9f8efb43`;
applying it over the base reproduces every complete-package hash. No production
wiring, ABI, telemetry-algorithm or tolerance change; no main promotion. Handoff:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md#win-001-c3-native-probe-foreground-validation-2026-12-04).

WIN-001-C2 workload runtime correction (Copilot SDK agent, 2026-12-03) delivered
implementation `907032a` on `development` from start `606077e`. Actual Windows
evidence first showed the C1 package passing environment verification (exit 0,
274 manifest entries, 30/30 launcher checks, 15 Python tests) and then the
controlled workload failing before collection with `IDXGISwapChain.GetBuffer(1)`
= `DXGI_ERROR_INVALID_CALL`. The D3D11 `FLIP_DISCARD` contract exposes only buffer 0
for read/write; the workload had pre-created views for all buffers, and its context
vtable indices were four slots early (the back-buffer index slot was also wrong).
C2 now uses one buffer-0 view re-bound after every Present, centralizes the verified
contract/vtable slots in `D3DContract.cs`, adds adapter/feature-level/`GetDesc1`/
HRESULT diagnostics, adds `--graphics-smoke`, fixes the Microsoft-Store Python
alias, unittest-stderr and Steam-registry discovery, and adds full/incremental
packages. Build-host checks: `102` workload (54 new contract assertions), `153`
telemetry, `1396` delivery, `4563` policy, `43` combined; `37/37` launcher checks;
PowerShell 5.1 compatibility analysis no findings. Full package SHA-256
`af0d73569515af6251bf9ac4d7823cc563fa5c8cdea883335404d9820b8f9034`; incremental
update `7309a69f37a0a8ab939c29715a208d357cab3b812f261aa6f088c296a4d3f9cd`
(258,559 bytes, base `ca3ae2f`). No production wiring, policy, telemetry or native
ABI change. The corrected workload has not run on Windows. Implementation `907032a`;
documentation/package record `7e020f1` on `origin/development`. Handoff:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md#win-001-c2-workload-runtime-correction-2026-12-03).

WIN-001-C5 telemetry marker file sharing correction (Copilot SDK agent, 2026-12-04)
delivered implementation/package-source `c08e3cd` on `development` from start
`3e273c1`. Windows evidence in
the C3 package `0dac301` showed the telemetry matrix jobs exiting `2` while their
CSV collection itself succeeded (example: `908` healthy rows, `803` valid confirmed
rows). The failure was a Windows sharing violation in analysis: both
`telemetry-latency` and `policy-observer` opened the workload's live `steps.csv`
with `File.ReadAllLines` (a read-only share mode), while the workload keeps the file
open for append with `FileShare.Read`. The same conflict applied to each consumer's
own CSV because its writer handle was still open. C5 adds
[StepMarkerFile.cs](../../experiments/shared/StepMarkerFile.cs) (opens
`FileShare.ReadWrite`, ignores one partially written trailing record, and keeps
strict header/count/direction/finite-threshold/QPC-window/ascending validation) and
[EvidenceLines.cs](../../experiments/shared/EvidenceLines.cs) for the consumers'
own flushed CSV. Both consumers use the shared reader; no telemetry policy,
threshold, eligibility, production wiring or native focus logic changed. Checks:
`37` new portable marker checks (complete/CRLF/BOM, missing/empty/header-only,
field/direction/threshold/QPC/order failures, recording-window and observer bounds,
the 1 MiB/4096 limits, and concurrent writer/reader with a partial append). Windows
share-mode enforcement is only exercised on Windows; the concurrent case passes
trivially on macOS. Problem-state reference evidence in the ignored C3/C4 staging
area: 2 C3 20 ms baselines passed (plus 1 prior C2 baseline), the operator-reported
official engine reference confirmed 60/120 FPS with 26,501 foreground samples and
zero nulls, and all 15 completed telemetry-matrix jobs failed only in analysis.
Full package hashes: complete `278` files, ZIP SHA-256
`4a4a847428aaf3dada6411be9b81348ae1ecfaf6667815a136a8e8c282b6c61d`;
incremental update against exact base `f2a2d72` SHA-256
`5f6740e7500308f4e7feda5f491d75775b5a1e184173e5d8560290f8e7e96f71` (update
reproduced all 278 manifest hashes). See
[WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md#win-001-c5-telemetry-marker-file-sharing-correction-2026-12-04).
Handoff:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md#win-001-c5-telemetry-marker-file-sharing-correction-2026-12-04).

WIN-001-C6 native capability launcher journal correction (Copilot SDK agent,
2026-12-04) delivered implementation/package source `d914cca` on `development` from
start `b52e318`. The C4 package `f2a2d72` produced a healthy capability journal on
Windows (`20261204-013048`: exit 0, watchdog 0, two identical `ApplySettings`
returns at 0.0048 ms and 0.0128 ms, active callback then `off`, clean `UnInit`,
`journal_end` `droppedRecords` 0) but both launcher runs aborted inside
`Get-ProbeJournalStats`. The engine version was read from
`data.version.FileVersion` while the real session record carries `data.FileVersion`
(strict mode terminated; reproduced on PowerShell 7.7.0), and `Completed` compared
the last record with `session_end` although a healthy journal ends with the flat
`journal_end` record. The generic `List[object]` + `Where-Object`/`Group-Object`/
`@(...)` collection path is replaced with `ArrayList`, explicit `ToArray()` and
indexed loops. The reader is now total and fail-closed (missing/unparsable/
duplicated/truncated records, records after the terminal record, dropped records,
non-zero session exit, false `uninitReturned`, failure/cleanup/cancelled records,
callback errors, call exceptions, calls without `call_end`) and cross-checks the
session engine hash, trial, focus policy, HWND and PID against the launcher's own
engine/workload. `Get-WatchdogStats` validates the sidecar and the launcher requires
probe/watchdog exit agreement; failed trials keep their evidence and a session
summary is written even when the gate or workload startup fails; usage errors exit
`2`, and a failed session or zero executed trials exits non-zero. The baseline gate
now validates `ok`, capture, engine hash, focus policy and 24 h freshness. `93`
sanitized journal/watchdog fixture checks run from `Test-JournalReader.ps1` and
`Test-Environment.ps1`. No probe, focus/settlement, policy, telemetry, ABI, capture
or production code changed. Checks: `99` probe, `102` workload, `37` marker, `153`
telemetry, `1396` delivery, `4563` policy, `43` combined, `93` journal, `37/37`
launcher, `19` scripts parsed, `9` + `6` Python cases. Complete package `293` files,
ZIP SHA-256
`ba0d89d9b580a181886805ac88c291083d24f81080f2592ca0e70e60c7daf2bc`; incremental
update against exact base `c08e3cd` SHA-256
`561a7e41838d78b95db86394119595aa646525eed77b9c26e2a05b37bcddb658`. Windows
PowerShell 5.1 execution remains the outstanding gate. See
[WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md#win-001-c6-native-capability-launcher-journal-correctness-2026-12-04).
Handoff:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md#win-001-c6-native-capability-launcher-journal-correction-2026-12-04).

WIN-001-C6 follow-up/C7/C8 consolidated integration (Copilot SDK agent, 2026-12-04)
delivered `d4e50a9` on `development` from start `bb5b4e2`, with package base
`d914cca`. C6 follow-up initializes the baseline launcher's `$watchdogPath` from
`$probeOutput` and adds a 46-check launcher regression including static AST
validation of `Get-WatchdogStats` arguments. The coordinator's Windows PowerShell
5.1 local runs passed the strict WGC baseline (`ok=true`, probe/watchdog 0, complete
journal) plus the noop and target capability schedules (one executed trial, zero
failures each); passing schedules are not native settings-adoption or content
evidence. C7 applies the reviewed matrix reporting helper, `126` checks, `19`
stubbed end-to-end assertions, six detected mutants and the C5-shaped/edge-case
fixtures; flush and buffer groups are independent, failed/invalid evidence stays in
every denominator and missing/invalid responses fail closed (D-043). C8 applies the
overhead liveness/duration/summary-validation patch and `17` checks (D-044); its
reported physical 45 s + 45 s run exited 0 with workload `15.32%` of one core,
telemetry `16.28%`/`46.5 MiB` and observer `1.08%`/`39.8 MiB`, which is diagnostic,
not production, overhead. macOS checks: `99` probe, `102` workload, `37` marker,
`1396` delivery, `4563` policy, `43` combined, `93` journal, `46/46` launcher,
`126/126` reporting, `17/17` overhead, `24` scripts parsed and `9` + `6` Python
cases. Packages from clean `598f3b9` reuse the `d914cca` binaries: complete `301`
files, ZIP SHA-256
`49c033d9943f22fb1b271a06a65f9b42038efcc1ba474043d0b4bf66660f6b82`; update against
exact base `d914cca` SHA-256
`2f4af77b961cf35405c5c9834b51b7605c8170278d2d64e3893eda112ea6eba6` (all `301`
manifest hashes reproduced after overlay). C7 Windows PowerShell 5.1 and the real
Windows matrix remain pending; C6 adoption/content and C7/C8 Windows runtime
behavior are unverified. See
[WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md#win-001-c6-follow-upc7c8-consolidated-integration-2026-12-04);
handoff:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md#win-001-c6-follow-upc7c8-consolidated-integration-2026-12-04).

WIN-001-C4 post-activation focus settlement (Copilot SDK agent, 2026-12-04)
delivered implementation/package-source `f2a2d72` on `development` from start
`1aa260e`. The C3 package `0dac301` ran on Windows: environment verification
passed (274 manifest entries, 37/37 launcher, 15 Python, 77 probe and 102 workload
checks, `GRAPHICS_SMOKE=PASS`), and strict WGC
`20261204-010200-native-baseline-wgc-r1` recorded the precise transition. About
4.5 ms after `Activate` returned true, the target HWND `1705782`/PID `11856` was
valid and visible, the callback was `status=2 error=0` age 2 ms, and engine
`GetForegroundWindowEx` resolved the exact target, but Win32 foreground was HWND
`0` with no window; `UnInit` was clean and probe/watchdog exited 3. This is not
evidence of an engine-owned output HWND and cannot be repaired by the
engine-output policy. C4 adds a pure `FocusSettlement` classifier and one bounded
window per initial activation (250 ms, 15 ms samples): continue only while
foreground is null, ownership and active/error-free callback hold, and the engine
resolves the target; hand any actual foreground to the unchanged `FocusGuard`;
abort immediately on identity/callback/cancel errors; abort at the deadline so
sustained null is never accepted; never submit settings; do not re-enter during
ordinary active phases; keep restart separate. `focus_settlement_begin`/
`focus_settlement` records log every transition and timeout. Checks: `99` probe
(22 new), 102 workload, 153 telemetry, 1396 delivery, 4563 policy, 43 combined,
37/37 launcher on PowerShell 7.7.0, 17 scripts parsed, 9 + 6 Python cases,
frontend/probe builds and Windows x64 publish. Complete package ZIP SHA-256
`631f643c7b94ea5937db7f2073368df1732c59c6122a418ddd2e482adc185e89`; incremental
update against exact base `0dac301` SHA-256
`5c0fe1c2cca7c453d773d25efb8995718d0f7874eff41024aefa03a8a8de6394` (274-file
manifest reproduced with 0 differences); staged in the shared builds directory with commit-named archives. No production
wiring, ABI, telemetry or tolerance change; C4 has not run on Windows. Handoff:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md#win-001-c4-post-activation-focus-settlement-2026-12-04).

**Recently completed:** CONSOLIDATION-001 (Copilot SDK agent, 2026-12-03)
created the permanent `development` branch at `d61db95` (fast-forward of the
integrated history: Phase 1, Phase 2, measurement-age fix, low-latency collector,
Phase 3, INT-001, INT-002, WIN-001 toolkit and WIN-001-C1) and published it on
origin. All eleven candidate refs were verified ancestors before retirement;
`main` remains `be23501`. No feature behavior, native actuation or promotion to
main was added. Regression/build/link checks and the retained inventory:
[BRANCH_AUDIT](../reference/BRANCH_AUDIT.md#consolidation-2026-12-03); handoff:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md#repository-consolidation-2026-12-03).

WIN-001-C1 launcher correction (Copilot SDK agent,
2026-12-03) delivered `ca3ae2f` on the retired `testing/win001-toolkit` (content now
on `development`) from start `d2fbf54`.
It replaces the captured-tool `Start-Process` path with an owned
`System.Diagnostics.Process` (empty argument lists omitted, reliable exit codes),
implements Windows `CommandLineToArgvW` quoting, bounded timeout/process-tree
cleanup, and adds `Test-Launcher.ps1` (30/30 checks on macOS PowerShell 7.7) plus
`Test-Environment.ps1` integration. PSScriptAnalyzer 1.25.0 against the Windows
PowerShell 5.1 syntax/command/type profiles reports no findings. The updated
package reuses the verified 13 binaries from `427f0ab`: 274 files, ZIP
`e1c0ffa6277750fbcb8974d4d1a431fc4fc57a333ae195b1974b89221d4497fe`; correction ZIP
`1e6a07b37b7316ea20371c97b0ff57a32776574046ac2a403920852e3a13fc1c`. The initial
Windows failure and direct-run evidence are recorded in
[WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md). Corrected scripts have not yet run
on Windows; rerun `Test-Environment.ps1` is the next gate.

WIN-001 toolkit preparation (Copilot SDK agent, 2026-12-03)
delivered `testing/win001-toolkit` from `d70a5aa`: controlled DXGI workload,
observational policy dry-run, PowerShell launchers, self-contained Windows x64
package, manifest/provenance and sanitized result collector. Check results: `153`
telemetry, `1396` delivery, `4563` policy, `43` combined, `54` probe and `48`
workload checks, `9` + `6` Python cases; 13 x64 apphosts, manifest and ZIP verify.
Diagnostic/packaging only: no native call, no production wiring, no merge. Delivery
commit `427f0ab`; package archive SHA-256 `24609708…95124` (35.2 MiB). Windows
execution is still WIN-001. Details:
[WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md); handoff:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md#win-001-toolkit-preparation-2026-12-03).

INT-002 policy contract reconciliation delivered
`integration/telemetry-controller` (base INT-001 `dfd912d`; claim `7fe1593`;
Phase 3 merge `1d5f220`; reconciled contract `302a82c`; documentation
`2e4c564`). Resolves R-1 and R-3..R-7 under D-036/D-037 and implements
protective-only provisional evidence with post-event confirmed recovery. Checks:
`PASS: 153` telemetry, `PASS: 1370` delivery, `PASS: 4532` policy, `PASS: 34`
combined; builds and Windows x64 publish. Independent review corrections
`cb4b338` (D-038) and documentation `8eb3997` resolved the automatic-only diagnostic rejection, the
stale-horizon policy gap and the evaluation-time protection anchor; follow-up
checks are `153` telemetry, `1396` delivery, `4563` policy and `43` combined. Not
merged to main. Next owner: WIN-001. Detailed handoff:
[PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md#int-002-policy-contract-reconciliation-2026-12-03).

INT-001 collector integration delivered
`integration/telemetry-controller` (base `be23501`; merges `74ac748`/`82399a1`;
published content head `3423ea4`; `PASS: 150` telemetry + `PASS: 1358` delivery;
Windows x64 publish). It is not merged to main. Reconciliation corrections (content `c53ea31`, merged to main)
applied D-036 and corrected R-2/protective precedence. The context-efficient docs
refactor was merged at `c4db6af` (PR #3); the reconciliation review content (PR #4)
is retained as historical evidence. Documentation onboarding and the Phase 1
delivery review are archived in [PROGRESS_ARCHIVE](./PROGRESS_ARCHIVE.md).
No implementation branch is merged to main. INT-002 and its independent review
follow-up are complete on the unmerged integration branch; WIN-001 is the next
authorized work.
