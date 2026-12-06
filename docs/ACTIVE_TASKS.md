# Active tasks and ownership

**Metadata** — Scope: current work board. Status: current, 2026-12-06. Load:
always (Tier 0). Related: [INDEX](./INDEX.md), [PROJECT_STATE](./PROJECT_STATE.md),
[history archive](./history/PROGRESS_ARCHIVE.md).

Claim a row before editing by replacing `unassigned` with your agent/role and the
current date. One owner per row; coordinate before touching the same subsystem or
shared docs. An old handoff is not a lock. Completed rows leave this board; their
evidence is in [PROGRESS_ARCHIVE](./history/PROGRESS_ARCHIVE.md),
[WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md) or
[TASK_BOARD_2026-12-05](./history/TASK_BOARD_2026-12-05.md). Do not delete history.

## Current board

| ID | Task / owner | Branch / base | Scope | Depends / blockers | Next action |
|---|---|---|---|---|---|
| DOCS-CONSOLIDATION-002 | Documentation consolidation — Copilot SDK agent (sole tracked documentation writer) 2026-12-06 | `development` from `363c73a`; published `0d52dd9`; no `main` change | Consolidate stale/duplicate current status, archive historical detail with exact evidence, shorten onboarding, reconcile ROADMAP/README checkbox semantics, record verified 2026-12-05 results, verify links/anchors/scope | No conflicting tracked writer; no source/native/Windows/security/display change; shared drive unavailable | Complete; published docs-only `0d52dd9` to `origin/development`; this agent releases tracked ownership |
| DOCS-REVIEW-002 | Independent documentation review (second isolated reviewer) — unassigned 2026-12-06 | `development` at the consolidation commit | Read-only review of the consolidated Tier 0/1 pages: single authority, archived evidence, link/anchor integrity, checkbox semantics, stale-commit references | Must not edit the same files concurrently; report findings to the consolidation owner | Review after publication; do not edit tracked docs without a separate claim |
| WIN-001 | Windows capability/delivery acceptance — operator on the Windows host; toolkit prepared by Copilot SDK agents | `development` (`9880fe6` app, `f9ad474` harness, R3 diagnostic stage) | Per-operation capability matrix, telemetry attribution/loss/delivery, automatic-only control, cost | Suitable Windows host/operator; shared results volume; physical diagnostic pair is 0/2 | Run the strict WGC/DXGI baseline and capability trials; review `restart_stop`/`restart_start` and `focus_settlement`; do not retry a null foreground with `-FocusPolicy engine-output`; publish sanitized engine-scoped evidence; measure Q-024 |
| PHASE4-S2-DIAGNOSTIC | S2/ETW first-fault physical follow-up — unassigned (operator evidence collected by coordinator) | `development`; ignored local evidence only | Explain the Disabled/Enabled stable-45 pair failure (0/2 acceptance, comparability 1/1) and the Enabled trial's `EventsLost=8`; keep the 23 preserved files; do not change production telemetry to make the gate pass | Shared drive unavailable on the build host; raw directory cannot be reopened here; fault record has epoch 0/gen 0/window 0 and no bound target; first-fault QPC is ~522 ms before a later callback and does not prove root cause | Preserve the evidence hash list; reproduce only under separate Windows authorization; report observed versus inferred, then decide whether a bounded diagnostic change is warranted |
| ETW-STARTUP | Bounded engine-free ETW startup-order comparison — isolated implementation complete; unassigned for execution | Base `363c73a`; ignored `artifacts/etw-startup-experiment/` | Compare original/open-first/consumer-first startup orders and reservation/flush arms without an engine or capture | No Windows authorization; existing observer loss (`EventsLost=32` in the first query) is a single-run observation; production matrix is 21/21 zero-loss | Obtain separate authorization to run the bounded comparison on Windows; do not infer a production defect from the observed run |
| ACQUISITION-CALIBRATION | Source-only acquisition calibration — isolated; independent review pending | Base `363c73a`; ignored `artifacts/acquisition-calibration-runtime/` and earlier handoff | Source/coordinator handshake, exact pins, geometry and overlap audit; capture remains absent | No Windows native run; physical pixel/scanout/clock mapping unverified; capture is separately authorized and unimplemented | Review the source-level ABI and lifetime audit; do not integrate or claim acquisition without a separate capture authorization and Windows evidence |
| CAPABILITY-MANIFEST-V2 | Capability manifest v2 — isolated review complete; integration decision unassigned | Base `38d74f6`; ignored design/prototype/review artifacts | Schema, encoding, authorization and evidence boundaries for future native capability grants | Review accepts design validation with four corrections and twelve gates; production authority closed; not integrated | Decide whether to apply the four corrections and propose a separately authorized integration task; grant no native capability |
| PREACTIVATION-TELEMETRY | Preactivation telemetry correction — isolated review complete; owner decision pending | Base `9880fe6`/`7bfb42a`; ignored prototype/review artifacts | Identity/synchronization correction and observer-only package for preactivation measurement | Not applied to production; observer-only Windows experiment pre-registered, not authorized; overlaps first-fault paths | Artifact owner decides on the reviewed patches; re-pin and rerun the 348-assertion suite after any change; no production edit without a new task |
| PHASE4-001 | Serialized native actuation — unassigned | After WIN-001 and a new authorization | Controller state/settings serialization, manual-stop precedence, verified operations | Native capability matrix, healthy physical shadow evidence, WIN-001 | Design only under a new authorized task; do not wire policy into production |

## Recently completed (link-only index)

| ID | Result | Evidence |
|---|---|---|
| CONSOLIDATION-001 | Permanent `development` created from integrated history; redundant refs retired after ancestry verification | [BRANCH_AUDIT](./reference/BRANCH_AUDIT.md#consolidation-2026-12-03) |
| WIN-001-C1 | Launcher correction; corrected launchers ran on Windows (exit 0, 30/30) | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md), [archive](./history/PROGRESS_ARCHIVE.md#win-001-c1-launcher-correction-2026-12-03) |
| WIN-001-C2 | DXGI workload runtime correction; graphics smoke passed on Windows | [archive](./history/PROGRESS_ARCHIVE.md#win-001-c2-workload-runtime-correction-2026-12-03) |
| WIN-001-C3 | Native probe foreground validation; precise null-foreground record | [archive](./history/PROGRESS_ARCHIVE.md#win-001-c3-native-probe-foreground-validation-2026-12-04) |
| WIN-001-C4 | Bounded post-activation focus settlement diagnostic | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c4-post-activation-focus-settlement-2026-12-04) |
| WIN-001-C5 | Telemetry marker file-sharing correction | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c5-telemetry-marker-file-sharing-correction-2026-12-04) |
| WIN-001-C6 | Native capability launcher/journal correction | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c6-native-capability-launcher-journal-correctness-2026-12-04) |
| WIN-001-C6F/C7/C8 | Baseline watchdog fix, matrix reporting and overhead validation | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c6-follow-upc7c8-consolidated-integration-2026-12-04) |
| WIN-001-C9 | Diagnostic restart-stop classification; Windows rerun outstanding | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c9-diagnostic-restart-stop-classification-2026-12-04) |
| WIN-001-C10 | Diagnostic restart focus observation; superseded by C11 | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c10-diagnostic-restart-focus-observation-2026-12-04) |
| WIN-001-C11/C11F | Three-sample stability observation and producer label correction | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#win-001-c11f-producer-stability-label-correction-2026-12-04) |
| PHASE4-S2-HARNESS/ROBUSTNESS/PS51 | S2 physical harness, robustness and PowerShell 5.1 correction | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#phase4-s2-powershell-51-correction-2026-12-04) |
| PHASE4-S2-PHYSICAL/HARNESS-REVIEW | Live activation identity, bounded warm-up and five evidence-gate fixes; both stable-45 runs preserved `ok=false` | [WIN001_TOOLKIT](./reference/WIN001_TOOLKIT.md#phase4-s2-physical-retest-evidence-and-five-finding-harness-correction-2026-12-05) |
| ETW-FIRST-FAULT | Opt-in bounded first-fault diagnostics integrated at `9880fe6` | [PROJECT_STATE](./PROJECT_STATE.md#first-fault-diagnostic-s2-qualification-9880fe6-app-f9ad474-harness) |
| README-001 / README-PROGRESS-002 | Front-page differentiation, permanent vibe-coded identity and progress checklist | [archive](./history/PROGRESS_ARCHIVE.md#readme-001-front-page-differentiation-and-vibe-coded-identity-2026-12-04) |

The full prior board, including every completed row's prose, is preserved in
[TASK_BOARD_2026-12-05](./history/TASK_BOARD_2026-12-05.md).
