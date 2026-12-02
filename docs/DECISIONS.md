# Architectural decisions and open questions

Initial record: 2026-12-01. These are project directions and constraints; they do
not assert that the feature is implemented or that native experiments passed.

Related documents: [architecture](./ARCHITECTURE.md), [roadmap](./ROADMAP.md),
[progress](./PROGRESS.md), and [agent instructions](../AGENTS.md).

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
| D-015 | Phase 1 preserves production sources and uses a separate native-settings probe. | The [probe](../experiments/native-fg-probe/README.md) links the wrappers, profile mapping, STA owner, hotkey compile dependency, and manifest unchanged; no adaptation or production refactoring. Implemented; native trials pending. |
| D-016 | Separate compile/packaging evidence from native runtime validation. | Repeatable .NET 10.0.404 builds and Windows x64 publishing on macOS do not validate native loading, GPU compatibility, or capture continuity. |
| D-017 | Use external per-present observation for the isolated probe, without changing production ETW telemetry. | The declared native ABI has no per-frame/settings readback. Analyze independently attributed PID/swap-chain records on a verified raw-QPC clock. Callback activity and void ApplySettings returns are not adoption acknowledgments. |
| D-018 | Bound diagnostic native calls with a parent watchdog and retain failure evidence. | The unchanged STA dispatcher can wait indefinitely. A shared cancellation event prevents later submissions after Ctrl+C; forced termination applies only to the owned worker tree and is a failed trial, never automatic capture recovery. |
| D-019 | Use a portable, single-writer measurement library and immutable atomic snapshots. | Phase 2 separates raw Windows collection from rolling measurement; readers never traverse shared mutable histories. No packages added. |
| D-020 | Count raw monotonic present-start timestamps over full event-time windows. | Partial warmup, failure and stale data never become control rates. UTC creation times identify processes only. Experimental 250ms/1s/5s windows and 100ms publication are investigation defaults, not performance requirements. |
| D-021 | Expose a separate experimental 1.25s delivery allowance in the Windows adapter. | ETW's one-second flush does not promise 100ms delivery. Measurement endpoints lag publication; arrivals behind a published endpoint invalidate the epoch. This allowance needs Windows measurement and may be unsuitable for a later responsiveness policy. |
| D-022 | Keep process aggregate attribution separate from reliable single-chain timing. | Header-only DXGI collection can estimate process activity after matching events. It cannot provide per-chain pacing or displayed/synthetic frame semantics. Frame-time statistics stay null in this backend; the portable contract supports isolated streams. |
| D-023 | Bound queues/histories and fail closed on loss, process ambiguity and timestamp faults. | Two process histories, fixed SPSC queue, generation invalidation, retained process handles, and no automatic reused-PID adoption. Explicit off/on or a new target request establishes a new epoch. |
| D-024 | Own uniquely named ETW sessions and never reclaim by shared name. | Stop only the successful instance's session handle; join consumer before releasing callback state. Crashed-process cleanup is an operator task. Windows lifecycle/permission/loss validation remains required. |
| D-025 | Enforce measurement freshness at consumption using monotonic event time. | The existing rate facade rejects an endpoint older than the configured freshness limit (currently 2s), including delivery allowance plus publication age. Last-event age also advances at read. Unknown/stale rates hold the current mode. The limit is experimental, not a response budget; a new publication cannot renew an old interval. Phase 3 must account for window length as well as endpoint age. |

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

IDs D-026..D-029 are left available for independent unmerged policy work; this
delivery adds no Phase 3 logic. Q-024 remains open pending Windows evidence.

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
| Q-014 | How should FG behave during startup, missing telemetry, or trace failure? | Prefer conservative explicit behavior. Actual bypass still depends on native capability. |
| Q-015 | Should protective bypass override ordinary dwell? | Prioritize responsiveness while avoiding oscillation; separate recovery persistence. |
| Q-016 | Is a shorter drop-detection window needed alongside rolling averaging? | Measure detection delay and transient sensitivity before choosing. |
| Q-017 | When is native FPS sufficient to bypass near the output target? | Separate enter/exit boundaries and target/refresh policy. |
| Q-018 | How should display moves or refresh changes update the target? | Current DWM refresh is only logged; monitor selection and VRR behavior need validation. |
| Q-019 | What happens when no capture-preserving update exists? | Record a capability blocker. Native support, a new backend, or explicitly reduced scope requires a decision. |
| Q-020 | What runtime configuration mechanism is appropriate? | Small local interface, atomic validated snapshots, no unsolicited network service. |
| Q-021 | How are renderer subprocesses, multiple swap chains, and non-DXGI APIs supported? | Start with trustworthy supported attribution; do not silently infer native FPS. |
| Q-022 | What numeric release budgets define acceptable response time, pacing, overhead, and latency? | Establish measured baselines and dedicated latency tests before claims. |
| Q-023 | Does nonidentity scaling persist while FG is initially off and across live FG changes? | Separate scaling/FG inputs exist, but Windows content, dimension, output, and lifecycle evidence are still required. |
| Q-024 | Can ETW delivery plus window averaging support the required drop response? | Measure event-to-callback, endpoint-to-read, filter/threshold and decision delays under Windows CPU/GPU load. Validate or reject the 1.25s allowance and 2s freshness limit; 100ms publication is not evidence of current performance. See the dedicated [delivery-age investigation](./PHASE2_TESTING.md#delivery-age-and-drop-response-investigation). |

## Phase 1 evidence update: 2026-12-01

[PHASE1.md](./PHASE1.md) records successful unmodified-source builds, repeat DLL/PDB
hashes, Windows x64 packaging, missing runtime requirements, and an experiment
matrix. No native question Q-001 through Q-011 or Q-023 is resolved by compilation.
The baseline build needs no application packages; cross-publishing on this host
downloads the implicit Windows apphost pack. The exact native dependency graph
remains unknown without the installed engine binary.

## Candidate policy, not a native guarantee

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
