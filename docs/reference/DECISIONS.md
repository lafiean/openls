# Architectural decisions and open questions

**Metadata** — Scope: accepted decisions D-001..D-046 and open questions Q-001..Q-024. Status: current, with dated branch-scoped notes. Load: design/policy/native decisions. Related: [ROADMAP](./ROADMAP.md), [ARCHITECTURE](./ARCHITECTURE.md).

Initial record: 2026-12-01. These are project directions and constraints; they do
not assert that the feature is implemented or that native experiments passed.

Related documents: [architecture](./ARCHITECTURE.md), [roadmap](./ROADMAP.md),
[progress](../history/PROGRESS_ARCHIVE.md), and [agent instructions](../../AGENTS.md).

Cross-branch reconciliation: 2026-12-02. [PROJECT_STATE.md](../PROJECT_STATE.md)
locates exact implementation heads; [BRANCH_AUDIT.md](./BRANCH_AUDIT.md) records
their differences. Decisions describing unmerged code do not change main's
behavior or establish native capabilities. Original branch records remain linked
below; this summary preserves their IDs and evidence scope.

## Accepted directions

| ID | Decision | Reason and consequence |
|---|---|---|
| D-001 | Prioritize input responsiveness and native frame pacing over increased output FPS. | Output FPS is not evidence of reduced input latency. Low native FPS must not automatically justify more interpolation. |
| D-002 | First feature includes a configurable maximum multiplier, native-FPS floor, bypass, hysteresis, rolling averaging, and capture-preserving runtime changes. | This defines the objective, not verified engine capability. Unsupported requirements remain explicit blockers. |
| D-003 | Preserve the native STA/OLE/message-pump ownership model. | Existing code and repository history depend on it; new control paths must dispatch native work through the owner. |
| D-004 | Separate measurement, pure policy, and native application. | Enables deterministic policy tests and keeps native assumptions out of decision logic. |
| D-005 | Distinguish capture off, FG bypass, paused capture, and generating. | Automatic bypass must not be implemented by quietly stopping capture. |
| D-006 | User stop, target replacement, and shutdown invalidate pending automatic actions. | Prevents unwanted reactivation and stale-target updates. |
| D-007 | Prove native update behavior before claiming seamlessness. | Export names, active status, and the existence of a settings call do not prove capture continuity. |
| D-008 | Keep desired settings, last submission, and observable native status separate. | There is no declared settings readback or application acknowledgment. |
| D-009 | Treat native/output FPS as measured present-rate estimates with health and attribution. | Do not describe present starts as displayed unique frames, or trace failure as zero game FPS. |
| D-010 | Keep runtime policy configuration validated and atomic. | Partial profile mutation and overlapping decisions can produce inconsistent behavior. |
| D-011 | Keep the managed build small and dependency-free unless a change is justified. | Current project has no package references; proposed dependencies need explicit tradeoffs. |
| D-012 | Publish only project code, documentation, and sanitized evidence. | No credentials, proprietary DLLs/decompiled proprietary source, local secrets, raw private diagnostics, or machine-specific paths. |
| D-013 | Use lafiean/openls as the development destination and preserve the original project as upstream. | `origin` is the development remote; `upstream` is Jossec101/openls. Upstream is for comparison/integration, not a push destination for this work. |
| D-014 | Keep this initial delivery documentation-only. | Production code changes begin as separately scoped implementation work after the plan and capability constraints are reviewed. |
| D-015 | Phase 1 preserves production sources and uses a separate native-settings probe. | The [probe](../../experiments/native-fg-probe/README.md) links the wrappers, profile mapping, STA owner, hotkey compile dependency, and manifest unchanged; no adaptation or production refactoring. Implemented; native trials pending. |
| D-016 | Separate compile/packaging evidence from native runtime validation. | Repeatable .NET 10.0.404 builds and Windows x64 publishing on macOS do not validate native loading, GPU compatibility, or capture continuity. |
| D-017 | Use external per-present observation for the isolated probe, without changing production ETW telemetry. | The declared native ABI has no per-frame/settings readback. Analyze independently attributed PID/swap-chain records on a verified raw-QPC clock. Callback activity and void ApplySettings returns are not adoption acknowledgments. |
| D-018 | Bound diagnostic native calls with a parent watchdog and retain failure evidence. | The unchanged STA dispatcher can wait indefinitely. A shared cancellation event prevents later submissions after Ctrl+C; forced termination applies only to the owned worker tree and is a failed trial, never automatic capture recovery. |

## Telemetry and policy decisions

The following summarize existing branch decisions. D-019..D-025 and D-030..D-033
are integrated on `development` (delivered via the retired
`integration/telemetry-controller`); D-026..D-028 are Phase 3 policy work,
consolidated there too. See the original
[Phase 2/age decision record](https://github.com/lafiean/openls/blob/789e254c5a269d0f39e8819710f5b0765c3f5888/docs/DECISIONS.md),
[Phase 3 record](https://github.com/lafiean/openls/blob/728bd8b46fc64731edaefda5919a28149e975831/docs/DECISIONS.md),
and [low-latency record](https://github.com/lafiean/openls/blob/bd7c4f4cbb207cae02f8d623f85776f5740c2ee9/docs/DECISIONS.md).
Below, P means the Phase 3 branch and L means the low-latency branch. Detailed
D-030..D-033 text is in [Delivery latency decisions](#delivery-latency-decisions).

| ID | Direction and scope | Remaining limitation |
|---|---|---|
| D-019 | Portable single-writer aggregation; atomically published immutable snapshots | Phase 2 source exists; Windows collection acceptance pending |
| D-020 | Raw monotonic event time and complete windows; experimental 250ms/1s/5s and 100ms publication | Cadence/window values are not response budgets |
| D-021 | Independent experimental 1.25s Windows delivery holdback | Not an observed upper bound; may be unsuitable for responsive decisions |
| D-022 | Process aggregates are distinct from reliable single-chain statistics | Header-only Windows adapter cannot report per-chain pacing/display/synthetic semantics |
| D-023 | Bound queue/history and fail closed on loss, identity ambiguity and clock faults | Actual Windows PID/session/loss behavior still needs validation |
| D-024 | Unique owned ETW session; no shared-name reclamation | Operator cleans confirmed orphan sessions; test teardown on Windows |
| D-025 | Check endpoint and advancing last-event age at consumption | Fresh publication cannot renew old intervals; freshness does not shorten delivery or averaging |
| D-026 | Separate measurement validity from independent controller-age suitability; preserve read guard | Pure policy only. Its integer-second EtwFlushSeconds option must be reconciled with explicit millisecond flushing |
| D-027 | Missing/invalid/unsuitable evidence requests desired bypass; protection overrides dwell; recovery requires bands, advancing endpoints/new activity, persistence and bounded gaps | Resolves Q-014/Q-015 for pure policy only; no native application |
| D-028 | Estimated request `min(target, measured native FPS * cap)`; cap one means desired bypass; intent/target/settings changes reset recovery | Fractional inputs are abstract managed calculations, not native accepted values or instantaneous guarantees |

D-029 is unused at this audit. L's reservation of D-026..D-029 predates discovery
of P's assigned D-026..D-028; do not reuse those assigned IDs or discard either
record. [D-037](#int-002-reconciliation-implementation-2026-12-03) resolves
D-026's flush-reconciliation note without changing D-026's meaning. [Interface/settings/test reconciliation](./BRANCH_AUDIT.md#reconciliation-required-before-controller-integration)
is required before any controller consumes provisional telemetry. Undercounts
may justify conservative protective bypass, never recovery or increased generation.

## Coordination decision: 2026-12-02

**D-034:** Use PROJECT_STATE as a dated cross-branch onboarding index, with exact
remote refs and commit-pinned source/runbook links. Read/fetch/claim a task before
editing; preserve branch-specific history and separate implementation, managed
test, simulation and native runtime evidence. Record starting/delivery commits
and ownership in progress. General documents must not silently replace another
branch's historical evidence. No feature merge or production work is authorized
by this documentation delivery.

## Product operating region direction: 2026-12-02

**D-035 (user-reported field observation, not a measurement):** the project owner
reports that with Lossless Scaling frame generation in *Star Citizen*, generating
on the order of 10–15 additional frames feels smooth and responsive, while
approaching a doubling of the native rate makes input latency extremely
noticeable. Treat that small-ratio region as the intended operating range for
defaults: keep the effective cap close to `1 + a few additional frames per native
frame`, and let the output target act as a ceiling rather than a goal to chase.

Provenance and limits: reported from ordinary gameplay. Engine version/hash, GPU,
driver, display mode, VRR state, native rate and 1% low behaviour are unrecorded,
so this is a product-direction input, not a measured result. It refines Q-013
(initial defaults) and Q-017 (saturation bypass); it resolves neither Q-012
(instantaneous enforcement), Q-022 (release budgets) nor Q-024 (delivery
feasibility). A candidate parameterization,
`cap = 1 + maxAdditionalFramesPerNativeFrame`, is recorded for evaluation and is
not adopted; it remains an abstract managed calculation with no native conversion
or instantaneous guarantee. Acceptance still requires measured input latency
under the Phase 6 protocol.

## Reconciliation corrections: 2026-12-02

**D-036 (reconciliation direction; implementation not included):** provisional
delivery tolerance and confirmed holdback are independent contracts. A
`MaximumDeliverySeconds` provisional allowance (for example 100 ms) does not need
to cover a `MeasurementDelaySeconds` confirmed holdback (for example 1.25 s); do
not widen the provisional tolerance to match the holdback. Protective precedence
is by freshness and purpose, not merely by the confirmed/provisional label: a
fresh provisional observation indicating a protective condition may request
bypass and must take precedence over older confirmed observations even when those
confirmed observations remain valid. Recovery must require sufficiently new
confirmed evidence following the protective event. Provisional observations never
independently authorize recovery, generation, or increased output targets. This
supersedes the R-2 interpretation in the 2026-12-02 reconciliation review, which
is retained as historical evidence. Native actuation and Windows budgets remain
open.

## INT-002 reconciliation implementation: 2026-12-03

**D-037 (implements D-036; managed integration, no production wiring):**

- `PolicySettings` requires an explicit provisional protection budget and
  `MaximumMeasurementAgeSeconds >= MeasurementDelaySeconds + SnapshotSeconds`
  (R-4). The confirmed holdback remains a structural latency budget that flushing
  cannot shorten (R-3); the 100 ms provisional tolerance stays independent (R-2).
- A fresh provisional observation below the minimum native FPS latches a
  protective bypass that may override older, still-valid confirmed generation. It
  never generates, recovers or raises a target.
- Recovery after a protective event requires an advancing confirmed endpoint and
  a last native present newer than the protection instant, plus the ordinary
  advancing-evidence persistence, gap and dwell rules. Repeated snapshots,
  overlapping provisional windows and pre-event evidence cannot recover. Manual
  stop/pause, settings changes and target replacement clear the latch.
- `TelemetryFreshness.AtRead` requires the provisional budget (R-5). Explicit
  millisecond flushing is primary and the automatic `EtwFlushSeconds` timer is the
  validated fallback (R-6). Health/loss publications drain eligible records to one
  frozen endpoint before latching and publishing (R-7).
- Combined `34` telemetry/policy checks and the deterministic
  `experiments/policy-simulation` are committed alongside `153` telemetry, `1370`
  delivery and `4532` policy assertions. These are managed simulations and
  packaging checks, not Windows ETW, GPU, delivery or input-latency evidence.
- The controller is not wired into production; the content is not on main
  (consolidated on `development`).
  Native actuation, strict caps and Windows response budgets remain Phase 4/6
  gates.

## INT-002 review corrections: 2026-12-03

**D-038 (independent review follow-up; preserves D-036/D-037, no production
wiring):**

- **Automatic-only diagnostics.** Disabling explicit flushing (`--flush-ms 0`) is a
  supported confirmed-only diagnostic condition, not a validation error. Automatic
  delivery cannot meet the 100 ms provisional tolerance, so the collector publishes
  `ProvisionalStatus.AutomaticOnly` with no rate and `Unavailable` confidence
  instead of widening the tolerance or implying reliable fast telemetry. Confirmed
  windows and the documented flush/buffer/confirmed-delay comparison matrix remain
  valid. Neither a flush request nor automatic-only operation proves callback
  completion.
- **Validity-horizon compatibility.** `PolicySettings` requires
  `Telemetry.StaleSeconds >= MeasurementDelaySeconds + SnapshotSeconds` and
  `MaximumMeasurementAgeSeconds <= Telemetry.StaleSeconds`. The first rejects a
  configuration whose confirmed measurements are always stale before they can be
  read; the second rejects a decision budget the collector will never accept.
  Explicit bypass-only settings (for example multiplier one) and documented
  long-window diagnostics remain valid when the horizon covers the holdback.
- **Evidence-time protection anchors.** A protective event anchors recovery at the
  provisional publication's evidence time, not the evaluation/read time. Repeated
  reads or evaluations of one protective publication cannot advance the anchor; a
  new protective publication advances it monotonically. Recovery therefore needs
  confirmed native activity after the latest *new* protective evidence, plus the
  D-037 persistence, gap, dwell and endpoint rules. Overlapping pre/post windows,
  long averaging windows, zero persistence, brief drops, repeated snapshots and
  settings/target epochs are covered by deterministic regressions.
- Managed results only: `153` telemetry, `1396` delivery, `4563` policy and `43`
  combined checks pass, with builds and Windows x64 publishing. Simulations remain
  distinct from Windows ETW/GPU/delivery/input-latency evidence; no native call,
  capture-lifecycle change, production policy wiring or main merge is authorized.

## WIN-001 toolkit decisions: 2026-12-03

**D-039 (toolkit preparation only; no production wiring):**

- **Transferable self-contained package.** Operator tools publish as
  self-contained Windows x64 apps into one shared runtime folder. One runtime
  (~80 MiB uncompressed, ~35 MiB ZIP) serves all 13 tools; per-tool single-file
  runtimes would multiply size and add no deployment benefit. Framework-dependent
  output remains the smallest alternative but requires a .NET 10 x64 runtime on
  the gaming PC. `PROVENANCE.json` and a SHA-256 manifest are generated; compiled
  artifacts stay ignored and no engine binary is included.
- **Controlled workload instead of a commercial game.** A minimal D3D11 flip-model
  workload renders visible moving content, paces Present against QPC, and logs
  submitted Present start ticks plus `steps.csv` markers. Short low-FPS segments are
  dips; `fps: 0` is a complete presentation pause and must not be read as zero game
  FPS. Windowed `Present(0,0)` cadence is pacing evidence, not displayed/synthetic
  frame proof.
- **Observation is not actuation.** `policy-observer` runs the reconciled policy
  library against real ETW with no engine load and no settings submission. Its
  output is labelled desired decisions; actual engine behavior requires separate
  observation. This preserves the Phase 4 boundary.
- **Baseline gate.** A native baseline must pass for the same capture API and
  engine hash before settings-change trials; failed/ambiguous trials are retained.
  Status callbacks and continuous presents never establish adoption or capture
  continuity.
- **Automatic-only remains confirmed-only.** `--flush-ms 0` is a control condition,
  not a fast-telemetry mode; the 100 ms provisional tolerance and 1.25 s holdback
  stay independent.

## Native probe foreground policy: 2026-12-04

**D-040 (diagnostic probe only; no production wiring):** keep the native-probe
focus guard fail-closed by default and make engine-output acceptance an explicit,
provisional opt-in.

- The C2-package WGC baseline reached `status=2 error=0` for the correct target
  after `Activate`, then failed because Win32 foreground was no longer the target.
  The engine-output-window hypothesis is not confirmed.
- The probe records the exact ownership, Win32 foreground, engine
  `GetForegroundWindowEx` (native STA) and callback facts before deciding.
- `strict` accepts only the target HWND and is the default. Target closure,
  ownership changes, callback errors/non-active states, cancellation and watchdog
  termination remain fatal.
- `engine-output` accepts only a visible, top-level, engine-host (probe PID) window
  that is not the console and is confirmed by the engine as either the foreground
  HWND or the source target. Unrelated applications and target-PID siblings are
  rejected. This policy is provisional and does not prove settings adoption or
  capture continuity.
- No settings-change trial runs until the baseline passes for the same capture
  API, engine hash, focus policy and freshness window. The production tolerance
  and automation behavior are unchanged.

## Post-activation focus settlement: 2026-12-04

**D-041 (diagnostic probe only; fail-closed; no production wiring):** tolerate a
transient null Win32 foreground for one bounded settlement window after
activation, and never treat sustained null as valid focus.

- Evidence: strict WGC run `20261204-010200-native-baseline-wgc-r1` (engine
  `3.2.2.0`, SHA-256 `626B196D…F0EB`) recorded, about 4.5 ms after `Activate`
  returned true, Win32 foreground HWND `0` (no window), `GetForegroundWindowEx`
  resolving the exact target HWND `1705782`/PID `11856`, and an active
  `status=2 error=0` callback for that target (age 2 ms). `UnInit` was clean and
  the probe/watchdog exited 3. This is not evidence of an engine-owned output
  window; it does not justify changing engine-output identity or the default
  policy.
- The settlement classifier is pure and deterministic. It continues only while
  Win32 foreground is null, the target is a window owned by the expected PID, the
  callback is active/error-free for that target, and the engine resolves the exact
  target. Any actual foreground ends settlement and is evaluated by the unchanged
  `FocusGuard`, so strict and opt-in engine-output decisions are identical.
- The window is 250 ms sampled every 15 ms, starting when the matching active
  callback is observed after the activation return. The deadline aborts with
  `settlement-timeout`; sustained null is a failure, not a newly accepted steady
  state.
- Settlement never submits settings and runs once per initial activation. It is not
  re-entered during an ordinary active phase, so later transient null foregrounds
  still fail normally. Restart is a separate control: its post-activation waits are
  ownership-only and do not reuse the settlement grace.
- Abort codes: `settlement-target-not-window`, `settlement-target-owner-changed`,
  `settlement-callback-not-active`, `settlement-engine-mismatch`,
  `settlement-<guard code>` for an actual foreground, and `settlement-timeout`.
- The settlement is diagnostic. Passing it does not prove Windows restored the
  target foreground, and no runtime Windows evidence exists for this change yet.
  If a later run shows sustained null beyond 250 ms, the design must be revisited
  and documented rather than widening the grace silently.

## Telemetry marker file sharing: 2026-12-04

**D-042 (diagnostic file access only; fail-closed; no production wiring):** read
the workload's live evidence files with shared write access and ignore an
incomplete trailing record, rather than requiring the producer to exit first.

- The C3 package `0dac301` telemetry matrix exited `2` in analysis although
  collection succeeded. Both consumers used `File.ReadAllLines`, whose read-only
  share mode conflicts with the workload's append handle opened with
  `FileShare.Read`. Each consumer also re-read its own CSV while its writer handle
  was open.
- The workload marker writer flushes each marker immediately, but a trailing line
  can still be split across a buffer flush. A record without its newline is not
  committed evidence; it is reported and ignored, never parsed.
- Missing, empty, header-only, malformed, non-finite/non-positive thresholds,
  out-of-window QPC and non-ascending markers remain errors. No eligibility,
  threshold or telemetry policy behavior changes.
- Manual stop and shutdown are unaffected; the launchers still stop the workload
  after the consumer. The fix must not depend on that ordering.
- macOS does not enforce Windows share modes, so managed checks validate parsing
  and snapshot behavior only. A Windows matrix rerun is required before claiming
  the matrix is repaired.

## Telemetry matrix reporting: 2026-12-04

**D-043 (harness reporting only; fail-closed; no telemetry or safety-gate
change):** aggregate the already-collected telemetry matrix evidence without
contaminating comparisons or dropping failures.

- Flush comparisons contain flush-matrix runs only; buffer comparisons contain
  buffer-matrix runs only. A 20 ms buffer trial never enters the 20 ms flush group.
  Every group exposes both `flushMs` and `bufferKb` so a consumer cannot trip
  StrictMode on the grouping dimension it does not own.
- Collection exceptions and missing, unparsable or shape-invalid response
  artifacts stay in the run list and every denominator, and make the run fail
  closed. The coordinator explicitly approved this future pass/fail change.
- Eligibility, measurement and unobserved counts remain separate so an
  eligible-but-unmeasured trial is not reported as zero latency, and a zero
  provisional window is not reported as healthy.
- Medians and percentiles follow the existing 20/100/1000-sample rule. Smaller
  samples expose descriptive minimum/observed median/maximum only and are never
  labelled as percentiles.
- A reporting or record-validation failure writes an error artifact and exits
  nonzero instead of allowing the gate to become unreachable. No telemetry
  behavior, threshold, eligibility rule or native/safety gate changes.

## Overhead diagnostic validation: 2026-12-04

**D-044 (diagnostic measurement only; no production overhead claim):** treat the
toolkit's overhead run as a measurement that must fail closed when its target or
collector evidence is invalid.

- Workload duration covers startup, the 15 s workload-only baseline, one or two
  sequential collector runs and a 30 s margin; the input duration is bounded to
  1-3600 seconds.
- The controlled workload must be alive at startup settling and before/after each
  collector run. A disappeared target invalidates the measurement rather than
  producing a low-overhead result.
- A collector must return an integer exit code, a readable summary, finite
  in-range values and integer byte counts covering at least the requested
  duration. On any failure the summary is marked `status: failed` and the script
  exits nonzero.
- The measured CPU/working-set values describe this diagnostic pipeline only. They
  are not engine GPU cost, presentation cost, input latency or a production
  overhead budget.

**D-045 (diagnostic restart control only; fail-closed; no production wiring):**
classify the intentional restart stop from ordered evidence instead of accepting
`false` generically or rejecting it unconditionally.

- Only `restart-stop-N` may return `false`; every other call keeps the generic
  rejection. `false` alone is never success.
- The pre-stop focus guard, the observed-status sequence check and the native call
  execute on the native STA with no dispatch between them. A sequence change or
  callback-history overflow aborts the transition; the guard is retried by a new
  run, never bypassed.
- Acceptance requires an allowed `ActiveTarget` pre-stop decision, an active
  pre-stop callback with QPC/sequence evidence, a first fresh
  `status=0 error=0 hwnd=0` callback, no unordered or contradictory late callback,
  target identity, no native error, a `false` return and an actual arrival inside
  the bounded five-second deadline. `true`, missing/stale callbacks, `status=1`/`2`,
  nonzero error/HWND, target loss, denied precheck and timeout are rejected and
  logged before the failure is raised.
- Reactivation keeps the generic `false` rejection, requires a fresh
  `status=2 error=0 hwnd=<target>` callback, requires the exact target foreground
  immediately before the call and the ordinary `ActiveTarget` policy immediately
  after, and reuses no settlement grace or relaxed foreground kind.
- The journal reader requires exactly two accepted, ordered stop/start pairs for a
  restart trial and rejects missing, duplicate, unordered or contradictory
  evidence, paused `2 -> 1` transitions and non-restart `false` returns.
- The watchdog, the ABI, production code, capture and policy are unchanged. A
  passing classification is not teardown, adoption, continuity, seamless-update,
  output-FPS or latency evidence. The correction has not run on Windows.

## Phase 4 S1/S2 shadow integration: 2026-12-04

**D-046 (shadow-only; non-authoritative; no native control):** integrate the S1
portable controller and S2 observation surface without connecting shadow
evaluation to native application.

- The separate `ShadowPolicyController` evaluates immutable telemetry snapshots;
  it does not instantiate `FrameGenController`, a dispatcher, an actuator, profile
  mapping, or capture lifecycle operations.
- `--fg-shadow` is additive. Legacy `AutoFrameGen` remains enabled by default;
  `--no-auto-fg --fg-shadow` disables only that existing automatic selector for
  controlled shadow observations. Manual hotkey/native behavior is unchanged.
- Native capability is unknown, native submission is `NotAttempted`, and adoption
  is `Unknown`. Shadow output cannot authorize S3-S5, settings changes, or
  capture-preserving behavior.
- The native status callback supplies no owning PID or origin session token.
  Receipt-time session/generation/HWND checks reject known mismatches but cannot
  distinguish a delayed pre-boundary callback or same-HWND process reuse. Such
  observations remain explicitly best-effort and block active-control claims.

## C11 probe stability observation: 2026-12-04

**D-047 (diagnostic probe only; fail-closed; no production wiring):** replace the
C10 single-sample `restart_focus_*` classifier with a bounded C11 stability
observation and tighten the journal reader.

- Three consecutive observations of one verified engine-output identity
  (HWND/PID/visibility/root/root-owner/class) at least 10 ms apart, all inside one
  `restartReturnedQpc + frequency * 250 / 1000` deadline computed once and never
  extended, are required for `stability-confirmed`. `null` and
  `invalid-nonzero` are unresolved, never recovered; they reset the consecutive
  run while retaining the pinned candidate.
- The original post-restart focus rejection, `restart_start_rejected`, rethrow,
  exit code 3, failure record and `UnInit` cleanup are unchanged. The observation
  makes only read-only foreground/window/engine queries and never accepts a
  restart. C10 journals remain rejected/failed evidence.
- The reader re-derives a distinct visible top-level engine-output identity owned
  by the session `outputPid` (never the target), mirrors the probe's integer QPC
  math, applies spacing to accepted samples only, requires a non-empty
  non-shrinking cumulative callback tail with a matching non-regressing watermark,
  rejects records outside or inside the begin/end window, requires the actual
  error-free `UnInit` call, validates the consecutive/verdict state machine and
  requires every security-relevant field to be present.
- No controller, policy, telemetry, ABI, watchdog, capture or manifest change is
  included. A confirmed observation says nothing about generated frames,
  adoption, capture continuity, output FPS or latency, and is not Windows
  evidence.

**Correction (2026-12-04, `a30eee5`):** accepted `stability-pending` samples now
serialize `guard.ForegroundKind` (`engine-output`), not the raw window kind. The
raw C11 restart journal at `2d87fb3` showed pending samples carrying `valid`,
which the reader correctly rejected; unresolved samples keep their raw
`null`/`invalid-nonzero` labels. This is a producer labeling correction within
D-047, not a change to the observation contract, rejection or exit 3.

## Delivery latency decisions

Delivery decisions (2026-12-02, `development/low-latency-telemetry`):

- D-030: Request explicit 20ms ETW flushes with ordinary interruptible waits on a
  separate worker; retain the one-second automatic timer. Query loss separately
  after each flush. Preserve default 64KiB buffers until measured comparisons
  justify smaller ones. Flush completion is not a callback-progress acknowledgment.
- D-031: Add a separately typed, explicitly provisional short-window delivered
  count, alongside conservative confirmed windows. Never substitute it into the
  legacy rate facade, console or recovery/controller decisions. Missing tail
  events can bias it low; delivery/stall/loss uncertainty suppresses its number.
  D-021's 1.25s holdback remains for confirmation, not the provisional view.
- D-032: Sort bounded pending events before the fixed confirmed endpoint. Capture
  that endpoint once across draining/aggregation/publication. Equal per-process
  timestamps are ambiguous without a verified unique event key: fail closed
  rather than silently deduplicate or double-count. Past-endpoint arrivals remain
  explicit loss. Do not shrink watermarks based only on observed delay percentiles.
- D-033: Keep fixed-memory pipeline diagnostics disabled normally; validate with
  a standalone Windows collector and workload QPC markers. No Windows latency
  success is inferred from macOS tests. Full comparison, costs, limitations and
  fallback investigations are in [TELEMETRY_LATENCY.md](./TELEMETRY_LATENCY.md).

D-026..D-028 remain the Phase 3 pure-policy decisions and are not part of this
collector delivery; D-029 is unused. This delivery adds no Phase 3 logic and no
controller adoption. Q-024 remains open pending Windows evidence.

## Open native questions

| ID | Question | Evidence needed / consequence |
|---|---|---|
| Q-001 | Can target FPS change during active capture without resource recreation? | Engine-specific Windows experiment; prerequisite for continuous target adaptation. |
| Q-002 | Can fixed multiplier or fixed/adaptive mode change without capture interruption? | Independent tests per operation and capture API. |
| Q-003 | Can FG type off/on change while capture remains active? | Capture lifecycle and output evidence; prerequisite for seamless bypass. |
| Q-004 | Does multiplier constrain native adaptive mode, or only fixed mode? | Verified contract or controlled measurements; cannot assume a built-in cap. |
| Q-005 | Which multipliers/targets are accepted, including fractional values and multiplier one? | Accepted ranges and observed semantics, not float-type inference. |
| Q-006 | Is any settings completion/failure observable beyond general status? | Determine what can be proven without undocumented acknowledgment. |
| Q-007 | What does setupPhase mean beyond the existing zero value? | Verified contract only; no guessed values in production. |
| Q-008 | What do MaxFrameLatency and QueueTarget mean for each backend? | Native evidence and measured effects; avoid claiming known latency units or guarantees. |
| Q-009 | Which engine versions share this ABI and behavior? | Version/hash-scoped capability matrix and compatibility policy. |
| Q-010 | Which callback thread(s) deliver status, and when does teardown stop callbacks? | Thread/lifetime observation; informs marshaling and safe shutdown. |
| Q-011 | Can capture continuity be observed directly with available diagnostics? | If only presentation continuity is measurable, retain the distinction and limitation. |

## Open policy and product questions

| ID | Question | Direction / decision criteria |
|---|---|---|
| Q-012 | Is the cap a requested, rolling-measured, or instantaneous maximum? | State the guarantee explicitly. An averaged target formula cannot enforce an instantaneous cap. |
| Q-013 | What are the initial minimum FPS, maximum multiplier, and recovery defaults? | Choose from responsiveness tests; current 60-FPS mode threshold is not automatically the eligibility floor. |
| Q-014 | How should FG behave during startup, missing telemetry, or trace failure? | D-027 resolves desired bypass in the unmerged pure policy. Legacy automation still holds its mode; actual bypass depends on native capability. |
| Q-015 | Should protective bypass override ordinary dwell? | D-027 resolves yes in the pure policy, with separate recovery persistence. Native application remains gated. |
| Q-016 | Is a shorter drop-detection window needed alongside rolling averaging? | Measure detection delay and transient sensitivity before choosing. |
| Q-017 | When is native FPS sufficient to bypass near the output target? | Separate enter/exit boundaries and target/refresh policy. |
| Q-018 | How should display moves or refresh changes update the target? | Current DWM refresh is only logged; monitor selection and VRR behavior need validation. |
| Q-019 | What happens when no capture-preserving update exists? | Record a capability blocker. Native support, a new backend, or explicitly reduced scope requires a decision. |
| Q-020 | What runtime configuration mechanism is appropriate? | Small local interface, atomic validated snapshots, no unsolicited network service. |
| Q-021 | How are renderer subprocesses, multiple swap chains, and non-DXGI APIs supported? | Start with trustworthy supported attribution; do not silently infer native FPS. |
| Q-022 | What numeric release budgets define acceptable response time, pacing, overhead, and latency? | Establish measured baselines and dedicated latency tests before claims. |
| Q-023 | Does nonidentity scaling persist while FG is initially off and across live FG changes? | Separate scaling/FG inputs exist, but Windows content, dimension, output, and lifecycle evidence are still required. |
| Q-024 | Can ETW delivery and averaging support the required protective response? | Measure event/callback/queue/publication/read/window/decision delays and tails under Windows load. Reject unsuitable defaults; nominal flush/publication cadence and macOS simulations do not prove response. See [Windows runbooks](../subsystems/VALIDATION.md#windows-handoff-and-evidence-checklist). |

## Phase 1 evidence update: 2026-12-01

[PHASE1.md](./PHASE1.md) records successful unmodified-source builds, repeat DLL/PDB
hashes, Windows x64 packaging, missing runtime requirements, and an experiment
matrix. No native question Q-001 through Q-011 or Q-023 is resolved by compilation.
The baseline build needs no application packages; cross-publishing on this host
downloads the implicit Windows apphost pack. The exact native dependency graph
remains unknown without the installed engine binary.

## Estimated policy request, not a native guarantee

The candidate below is implemented only in the unmerged portable Phase 3 policy;
native conversion, submission and guarantee remain unimplemented/unverified.

For valid averaged native FPS `F`, requested target `T`, and maximum multiplier
`M`, a candidate output request is `min(T, F * M)` while eligible for generation.
Bypass below the configured native-FPS floor and when native FPS already satisfies
the output goal. Recovery uses separate hysteresis/persistence.

Example: 60 native FPS, target 144, cap 2 requests 120 output FPS. This is a policy
calculation, not an engine test result. A sudden source-rate drop can temporarily
exceed the ratio implied by an older average; a strict instantaneous cap requires
native enforcement or per-frame access.

## Updating this record

Use stable IDs. For each resolved question, record the decision, date, rationale,
source commit or experiment, limitations, and affected roadmap phase. Keep
superseded decisions with a replacement reference rather than silently erasing
history. Never promote a repository-reported claim to runtime-verified without
evidence. Keep experiment reports sanitized and exclude proprietary artifacts.
