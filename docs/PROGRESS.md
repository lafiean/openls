# Development progress

Last updated: 2026-12-02.

Repository: [lafiean/openls](https://github.com/lafiean/openls).
Analyzed application baseline: `a382695fe853500479d8eba393653744b36f6ac2`.

## Current status

Phase 1's isolated diagnostic utility is implemented and merged into main via
`6d3b4f503b1e87b99c6efcfc11897893481b2a18`; native Windows/GPU capability trials
remain pending. Phase 2 telemetry implementation, managed checks and performance
characterization are on `development/phase2-fps-telemetry`, with Windows acceptance
pending. Production telemetry integration now changes; native ABI, profile,
STA owner, manifest and adaptive/fixed policy remain unchanged. The latency-aware
adaptive controller remains unintegrated. A separate portable Phase 3 policy and
deterministic delayed-delivery checks are published on
`origin/development/phase3-responsiveness-policy` at
`0db4a4729b37035f1abccd5b093e5f5e7b8af982`, based on reviewed telemetry fix
`789e254`; Windows timing acceptance and Phase 4 native application remain open.
Actual telemetry response-time improvement remains unimplemented and unverified:
freshness rejection, policy age limits and configurable timing do not reduce the
production collection/delivery delay or averaging delay.
Earlier handoffs below retain their
historical publication state; they do not describe today's merged baseline.

The shared documents are intended for the local development agent and the
separate GitHub-connected agent. A plan item is not completed merely because it
is described in documentation. Git history and remote branch state establish
commit/publication status; this initial record does not claim a future commit SHA.

## Completed work

- [x] Reviewed the managed FG lifecycle, native interface, FPS monitoring,
  automatic selection, threading, configuration, and performance risks.
- [x] Distinguished source evidence, repository-reported native behavior, and
  unverified capabilities in [ARCHITECTURE.md](./ARCHITECTURE.md).
- [x] Defined the phased implementation and acceptance gates in
  [ROADMAP.md](./ROADMAP.md).
- [x] Recorded responsiveness priorities, constraints, and unresolved questions in
  [DECISIONS.md](./DECISIONS.md).
- [x] Established project and handoff requirements in [AGENTS.md](../AGENTS.md).
- [x] Verified origin fetch/push points to lafiean/openls and that local main
  matched the remote application baseline before this documentation delivery.
- [x] Preserved Jossec101/openls as the local upstream remote.
- [x] Implemented the isolated Phase 1 diagnostic utility and deterministic
  configuration/scenario and external gap-analysis checks; Windows trials pending.

Remote configuration is local Git metadata and is not transferred by committing
these documents. Each clone must configure its own origin/upstream appropriately.

## Implementation phases

| Phase | Status | Next evidence or deliverable |
|---|---|---|
| 1. Native capabilities | In progress | Isolated probe and deterministic checks implemented; Windows runtime trials and capability evidence pending |
| 2. Trustworthy telemetry | Managed implementation/checks implemented; Windows acceptance pending | Validate delivery age/drop response, raw QPC/event attribution, permissions/loss/process/session lifecycle and overhead on Windows |
| 3. Pure responsiveness policy | Portable implementation/checks published on focused branch; unmerged | Review policy and configure timing using Windows delivery/response evidence; native integration remains Phase 4 |
| 4. Serialized native application | Not started | Session ownership, cancellation, verified live changes |
| 5. Runtime configuration | Not started | Validated atomic settings and chosen runtime interface |
| 6. Validation and release | Not started | Reproducible pacing, continuity, overhead, and latency evidence |

## Important findings to carry forward

- Current automatic selection restarts capture; seamless switching is unproven.
- Low FPS selects fixed x2/x3 rather than bypassing FG.
- A multiplier parameter is not verified as an adaptive-mode cap.
- Initial target propagation is defective; no fix has been applied.
- ETW process rates remain aggregate estimates; Phase 2 supplies explicit health
  and validity, while Windows attribution/lifecycle acceptance remains pending.
- Native-call serialization does not serialize all controller state.
- Increased output FPS is not a demonstrated input-latency improvement.

## Validation performed and limitations

Source review and cross-reference checks support the architectural findings.
Repository access and remote baseline were checked during the initial delivery.
The following checks describe that original documentation commit:
The five Markdown additions were reviewed for consistency and scope. All 50
relative documentation links resolve, and the staged whitespace check passes.
The staged file list contains only the five requested documents. Content checks
found no credential/token patterns or machine-specific paths; no binaries,
proprietary source, or production application changes are included.

The initial documentation baseline had no application build results. The later
Phase 1 handoff below records the build checks now performed. Windows capture/ETW
tests, native settings experiments, automated policy tests, and latency benchmarks
remain unperformed. The native binary and decompiled original application are
absent. Existing CLI smoke tests are not evidence for the planned feature.

## Next development action

Run the implemented [isolated probe](../experiments/native-fg-probe/README.md) on a
suitable Windows/GPU system with a legitimately installed engine, after verifying
its baseline build and external observation. Phase 2 measurement
design can progress independently. Resolve cap semantics, missing-telemetry
behavior, and bypass/recovery rules before production policy implementation.
Do not bypass capability gates by labeling capture restarts seamless.

## Phase 1 handoff: 2026-12-01

- Owner: local development agent; starting commit
  `887597cffef0b1257968cec24549781cc6907f0a`.
- Branch: `investigation/phase1-native-capabilities`. Scope: builds, dependencies,
  runtime-interface review, native capability test matrix, measurement protocol,
  and an isolated probe proposal; see [PHASE1.md](./PHASE1.md).
- Completed: installed a checksum-verified temporary SDK 10.0.404; exported the
  unmodified baseline; built both projects with empty package feeds/cache;
  forced rebuilds without restore and compared DLL/PDB hashes (identical).
- Application build: zero warnings/errors. Existing probe: one CS8632 warning,
  zero errors. No warning fix or production change was made.
- Windows x64 framework-dependent publish passed and downloaded the implicit
  10.0.15 Windows apphost pack. The resulting executable was inspected as x64
  PE32+ but was not run. Default macOS apphost output is not a Windows executable.
- Not run: native export/import inspection, load/init, capture, live FG changes,
  scaling-only operation, GPU timing, and input latency. This host is macOS ARM64
  and lacks the Windows graphics session/installed native engine.
- Unresolved: live enable/disable, target adoption, internal resource continuity,
  and native dependency/compatibility details. No native capability was promoted
  from an assumption to runtime-verified.
- Review: 75 relative documentation links resolve, whitespace checks pass, and
  content scans found no credential/token patterns or machine-specific paths.
  All 12 original application/probe source, project, and manifest files match
  the starting commit in both the checkout and build export.
- Next action: implement the proposed standalone probe without touching production
  sources, then collect version-scoped Windows WGC/DXGI evidence. Raw build logs,
  SDK archives, PDBs, and build binaries remain outside the repository.

## Phase 1 diagnostic implementation handoff: 2026-12-01

- Owner: local development agent; starting commit
  `bab7983bdefdef6eb968233e3e2d66baee4b4a60` on the existing clean dedicated branch
  `investigation/phase1-native-capabilities`. No concurrent repository edits were
  observed. This entry accompanies the implementation commit. No PR/push is
  included in this handoff; the feature branch remains unmerged and is not a
  completed shared baseline.
- Scope: [standalone diagnostic](../experiments/native-fg-probe/README.md), paired
  settings trials, watchdog/cancellation, full native-call/callback JSONL records,
  external raw-QPC present-gap analysis, and deterministic checks. The original
  twelve application/probe source/project/manifest files remain unchanged.
- Baseline: rebuilt the unchanged application before native testing; Release
  build and forced rebuild passed with zero warnings/errors and matching
  same-location DLL/PDB hashes. SDK 10.0.404; no application packages. Detailed
  evidence and limitations are in [PHASE1.md](./PHASE1.md#8-implemented-diagnostic-utility).
- Validation: isolated probe/check project builds pass without warnings; 54
  deterministic configuration/scenario assertions and nine Python gap-analysis
  tests pass. Windows x64 framework-dependent probe publish passed using the
  cached apphost pack; the resulting PE32+ x86-64 package was not executed.
  Editor task integration is unavailable (`No invocation context`),
  so direct SDK commands were used.
- Scope/hygiene review: all 16 changed/new text files reviewed; 87 relative links
  resolve, whitespace/content checks pass, and all 12 original files match the
  starting commit byte-for-byte. No proprietary binaries, raw diagnostics,
  credentials, or private machine paths are included in the changes.
- Decisions: use unchanged linked native/threading sources, external attributed
  per-present observations, and a watchdog instead of production refactoring.
  No native question has been resolved by these checks.
- Not run: Windows native load/init, actual callback/cancellation/watchdog
  behavior, WGC/DXGI sessions, live setting adoption, trace acquisition, scaling
  continuity, capture resource lifecycle, GPU pacing/overhead, or input latency.
  This macOS ARM64 host has no native Windows graphics session or installed engine.
- Next action: use the Windows runbook to verify stable baseline output, then
  collect each independent trial/control under both WGC and DXGI. Retain all
  errors and timeouts, review content and gaps, and publish only sanitized
  engine/version-scoped results. Phase 1 remains in progress.

## Phase 1 testing handoff: 2026-12-01

- Owner: local development agent; testing starts from implementation commit
  `da5a66cdade1f3cdf3e88ebf0c7f27e7aae465f7` on
  `investigation/phase1-native-capabilities`. The implementation is committed
  locally; no push, PR, merge, or native runtime success is claimed.
- Checks rerun against the committed source: Release configuration-check build
  passed without warnings/errors, all 54 scenario/configuration assertions pass,
  and all nine Python gap-analysis tests pass. Windows x64 framework-dependent
  publishing passed; the executable is PE32+ x86-64. SDK: 10.0.404 on macOS ARM64.
- This post-commit package has executable SHA-256
  `a5cad81b1ee211014274fafadc1d1640fd28776017d24478dd523482b3e62c69`
  and probe DLL SHA-256
  `b0f489d98307f7625eea9a9a297e9e5430aeca8bd80459004ee46aaf3b5f48bf`.
  These identify this build, separately from the earlier pre-commit package.
- Prepared a private, ignored Windows test kit from that exact source commit:
  source export, published runtime files, runbook, first-baseline instructions,
  and a verified per-file SHA-256 manifest. No engine DLL, PDB, credentials, or raw
  measurement files are included. The kit is a transfer aid, not tracked content
  or evidence of Windows execution.
- First Windows steps: verify runtime/manifest and `--help`, reproduce the source
  build, run the unchanged frontend's engine probe, then observe one WGC
  `baseline` trial with stable moving content and external presentation tracing.
  Stop and investigate baseline failures before `noop` or live-change trials.
- Pending: access/operator execution on the Windows gaming PC. No Windows
  native call, WGC/DXGI capture, callback/teardown, settings-adoption, presentation
  continuity, or input-latency result was obtained on this Mac. Phase 1 remains
  in progress; follow the [Windows runbook](../experiments/native-fg-probe/README.md).

## Phase 1 delivery review: 2026-12-01

- Owner: local development agent; resumed from the clean commit
  `c40c75b234358d4043b87b9adc0b78f4eca15b71` on
  `investigation/phase1-native-capabilities`, as requested.
- The requested implementation already exists in local commit `da5a66c`,
  with its committed testing handoff in local commit `c40c75b`.
  Reviewed every diagnostic source against the requested scope. All independent
  trials, unchanged source links/ABI/STA owner, JSONL instrumentation, and bounded
  process watchdog are present. Live updates contain no implicit capture restart.
- Repeated Release builds of the application, diagnostic, and check executable
  passed with zero warnings/errors. All 54 configuration/scenario checks and nine
  Python gap-analysis tests passed. Windows x64 framework-dependent publishing
  passed; the executable and DLL are PE32+ x86-64. SDK 10.0.404, runtime 10.0.15,
  Python 3.9.6, macOS ARM64. See [PHASE1.md](./PHASE1.md#9-delivery-review-and-repeated-verification)
  for source identity, commands, package hashes, and limitations.
- Verified the original application and existing probe directories still match
  `887597c`. This follow-up updates documentation only; no production behavior or
  latency-aware controller was added. The [Windows runbook](../experiments/native-fg-probe/README.md)
  remains the build, packaging, execution, and evidence-classification entry point.
- Fetched origin and inspected the branch before publication: remote remained at
  `bab7983`, with both existing local commits ahead and no divergent changes.
  Delivery includes their source content and this verification record on that branch;
  no merge into main is part of this delivery. Local remotes remain origin at
  lafiean/openls and upstream at Jossec101/openls.
- Review: all 99 relative Markdown links resolve; staged whitespace checks pass.
  The staged scope is only the two requested verification documents. Existing
  diagnostic sources and shared documentation were reviewed; content checks found
  no credential/private-path patterns. Build outputs and NuGet migration caches
  are preserved under ignored diagnostic results rather than included in Git.
- Publication method: HTTPS Git has no usable login and the existing SSH identity
  was rejected. The authenticated GitHub connector has verified push permission;
  publish the reviewed tree in a new commit whose parent is the inspected remote
  head, then update the branch with an expected-head check and no force. Preserve
  the original local history on `backup/phase1-native-probe-local`; align the
  investigation branch only after fetching and verifying identical tree hashes.
  Historical local IDs and package hashes above remain build provenance, not
  remote publication IDs. The remote delivery commit/branch is the shared source
  handoff; no main-branch merge is claimed.
- No Windows/GPU test was performed. Native loading/ABI, actual callback and
  watchdog behavior, WGC/DXGI settings adoption, capture continuity, overhead, and
  latency remain open. Next action: execute baseline and controls on Windows,
  then each independent trial under both capture APIs and review sanitized data.
  Phase 1 remains in progress; branch work is not a merged shared baseline.

## Phase 2 implementation handoff: 2026-12-02

- Owner: local development agent. Exact starting commit:
  `6d3b4f503b1e87b99c6efcfc11897893481b2a18` on inspected `origin/main`.
  Dedicated delivery branch: `development/phase2-fps-telemetry`, no main merge.
  Origin remains lafiean/openls; upstream remains Jossec101/openls.
- Branch dependency: main merged the completed diagnostic utility from
  `e9d0ebd8699fe93c118cf28bb16f15ad3e8ba40c` on
  `investigation/phase1-native-capabilities`. Fetched all origin branches before
  implementation and again before publication review; both heads were unchanged
  on the final refresh. No remote changes required integration. Phase 1 Windows
  capability trials remain independent pending work, not a completed native gate.
- Implemented: portable monotonic aggregation, immutable snapshots with three
  windows/counts/coverage/identity/age/health/validity/ratio, optional trusted-chain
  frame-time statistics, bounded SPSC collection handoff, full-window eligibility,
  process/session generations and handles, unique trace ownership, loss/exit
  propagation, serialized sampling and orderly teardown. Native callback status
  only updates an immutable telemetry target request; no new engine calls occur.
- Behavior correction: existing automatic selection receives null during warmup,
  stale/unsupported/failure states and target changes. With experimental Windows
  defaults the full long window takes about 6.25s after binding. The policy,
  profile and settings application are unchanged. There is no new adaptive
  controller, bypass implementation or native capability assumption.
- Checks on macOS 27.2.1 ARM64, SDK 10.0.404/runtime 10.0.15: all 126 deterministic
  telemetry assertions passed, including concurrent queue/read tests and zero
  per-event allocation. All 54 unchanged Phase 1 configuration/scenario assertions
  passed. Release builds of application, telemetry library/checks/benchmark,
  native diagnostic/checks and Win32 probe passed. Only the original Win32 probe
  reports its pre-existing CS8632 warning; other builds report zero warnings/errors.
- Framework-dependent Windows x64 publishes of the application and native
  diagnostic passed using the cached 10.0.15 apphost pack and empty package feeds.
  Both apphosts and the application assembly were inspected as PE32+ x86-64.
  The portable library is AnyCPU IL; it executes in the x64 frontend on Windows
  and in ARM64 managed checks on macOS. Packages were not run on Windows.
- Managed benchmark: fixed work, full warmup and five repetitions. Normal
  process-aggregate snapshots measured median 1778.13ns and 800 bytes/publication;
  filter/queue and aggregation loops measured zero allocated bytes. This excludes
  real timer scheduling, cross-thread callback cost, ETW/process APIs and native/GPU
  work. Results and reproduction commands are in [PHASE2_TESTING.md](./PHASE2_TESTING.md).
- Review: focused performance-pattern review found no critical/moderate issue;
  synchronous disposal wait is intentional and needs Windows validation. All 118
  relative Markdown file links resolve. Whitespace and scoped source/hygiene
  review pass. The diagnostic directories, native ABI/profile/STA/hotkey/controller,
  startup, manifest, original probe and license match the starting commit. Existing
  Finder metadata remains untracked; SDK migration caches and binaries stay ignored.
  The unchanged Phase 1 Python analyzer was not rerun in this telemetry task.
- Not run: Windows collection/provider/QPC/permissions, actual process/PID reuse,
  event loss, session isolation, callback teardown, WGC/DXGI workloads, native
  continuity, Windows CPU/GPU overhead, or input latency. macOS managed evidence
  does not validate these. Header-only Windows collection supplies process
  aggregates, not per-chain frame-time statistics. Phase 2 acceptance remains open.
- Next action: execute the [Windows runbook](./PHASE2_TESTING.md#windows-acceptance-runbook-not-executed-here),
  validate or reject the experimental 250ms/1s/5s windows, 100ms cadence, 1.25s
  delivery allowance and 2s freshness limit, then establish measured budgets.
  Keep Phase 3 policy and Phase 4 native capability gates separate. The reviewed
  implementation and this handoff are committed together on the dedicated branch.
- Publication provenance: reviewed local implementation commit
  `b925bb18310bf9514d77653774327512ab0ffd99`. HTTPS push could not obtain a Git
  username. Use the authenticated GitHub connector to publish the reviewed tree
  with the inspected main commit as parent; verify identical tree hashes after
  fetch. Preserve the local commits on a backup branch before aligning the local
  development branch. This changes commit identity, not source content or shared
  history; no force push or main merge is authorized by this handoff.

## Measurement-age follow-up: 2026-12-02

- Owner: local development agent; starting commit
  `2e2ef974ffb8637a1f9315efc1df4e94e1259e67` on
  `development/phase2-fps-telemetry`. Focused working branch:
  `fix/telemetry-measurement-age`. Delivery target:
  `origin/fix/telemetry-measurement-age`, as requested in the push follow-up;
  no PR or main merge is included. Origin/upstream still point to lafiean/openls and
  Jossec101/openls respectively. Three pre-existing staged Finder metadata
  additions were preserved; no other agent source edits were present at start.
- Scope: respond to the monitor's ETW delivery-age finding. The snapshot/legacy
  rate facade now applies the portable [read guard](../telemetry/TelemetryFreshness.cs)
  against measurement endpoint age and advancing last-event age. The existing 2s
  freshness limit includes the experimental 1.25s delivery allowance plus time
  since publication. Expired inputs yield null; the selector holds its mode.
  Clock inconsistencies yield invalid measurements. Stored snapshots stay
  immutable; affected rates, statistics and ratios are cleared in the read view.
- Decision D-025 and open question Q-024 distinguish freshness from response
  time. The current long window still spans events roughly 1.25s..6.25s old at
  publication; this fix does not establish fast drop detection. Phase 3 policy
  and Phase 4 native actuation remain unimplemented. Native ABI/settings,
  capture lifecycle, controller thresholds/dwell and ETW defaults are unchanged.
- Validation on macOS ARM64, SDK 10.0.404/runtime 10.0.15: Release builds of the
  telemetry/check project and application passed with zero warnings/errors,
  using existing restore assets (`--no-restore`). All 150 deterministic telemetry
  assertions passed, including 24 new read-age checks. These exercise the helper
  used by the Windows rate facade; they do not execute Windows ETW or native
  controller switching. No package or SDK installation was required.
- Publication review: fetched origin; main remains at `6d3b4f5` and the Phase 2
  branch at the starting commit, with no changes requiring integration. The new
  fix branch did not yet exist remotely. All nine changed text files and 87
  relative file links passed content/whitespace checks. Only these scoped text
  paths belong in the follow-up commit; existing staged Finder metadata remains
  excluded. Use the public GitHub noreply author identity because no local author
  name/email is configured.
- Pending Windows evidence: delivery distributions/tails under CPU/GPU pressure,
  endpoint/read age, burst/stall handling, sustained/transient drop and recovery
  response, per-window threshold delay and eventual policy decision delay.
  The dedicated [test protocol](./PHASE2_TESTING.md#delivery-age-and-drop-response-investigation)
  records the required timing components and rejection criteria. WGC and DXGI
  require independent trials with engine version/hash and full conditions.
  No native runtime, capture continuity, latency or improved-response claim is made.
- Next action: complete that Windows investigation, accept or reject the allowance
  and freshness defaults against measured response budgets, then select Phase 3
  windows and persistence semantics using event-time evidence. Review/integrate
  remote changes before any later publication of this local branch.

## Phase 3 pure policy: 2026-12-02

- Owner: local development agent. Starting commit: reviewed
  `789e254c5a269d0f39e8819710f5b0765c3f5888` on
  `fix/telemetry-measurement-age`; fetched origin and verified the reviewed remote
  head matches. Focused branch: `development/phase3-responsiveness-policy`.
  No PR, push or merge performed. The three pre-existing staged Finder metadata
  additions are outside this task and preserved.
- Scope: separate portable [policy](../policy/ResponsivenessPolicy.cs), executable
  [checks](../tests/policy-checks/Program.cs), shared documentation, and a validated
  integer ETW flush option at the existing adapter configuration boundary.
  Its one-second default and the reviewed read-time freshness validation are
  preserved. Native ABI/profile/STA owner, manifest and existing selector remain
  unchanged; no policy/native integration is introduced.
- Implemented: independent required maximum controller measurement age; validity
  versus decision suitability; conservative desired bypass; cap/target/floor;
  separate recovery bands, event-time persistence, native-activity evidence,
  maximum evidence gap and dwell; immediate protection; stop/pause precedence;
  identity/settings epoch resets; window selection and evidence-age diagnostics.
  Timing settings are configurable experiment inputs, not production defaults.
  D-026..D-028 record pure-policy choices; native actuation remains gated.
- Simulations: real aggregation plus simulated delayed/burst ETW callbacks,
  publication and repeated reads; sustained drop/recovery, old measurements,
  stalled publication, clock faults, quiet activity and late-event failure.
  A 1.25s delivery case remains unsuitable under a 500ms controller budget even
  when the collector accepts it. See [contract and results](./PHASE3_TESTING.md).
- Validation: .NET 10.0.404/runtime 10.0.15 on macOS ARM64, Release; portable
  policy/checks and telemetry/checks builds pass with zero warnings/errors.
  All 4449 deterministic policy assertions and 153 telemetry assertions (150
  existing, three flush-option validation cases) pass. The Windows application
  also builds with zero warnings/errors.
  All 132 relative links across root/shared docs resolve; whitespace and scoped
  source/hygiene review pass. Only policy, timing configuration, their checks and
  documentation belong to the local task commit; original staged Finder metadata
  is excluded.
- Environment: the system SDK is now .NET 11; reused the cached .NET 10 toolchain
  and empty package feeds without changing project targets/dependencies or
  installing an SDK. Sandboxed compilation stalled; an approved compiler run
  outside the sandbox succeeded. Stalled task-owned builds were terminated.
- Not run: Windows ETW/provider/QPC/process/lifecycle validation, native engine,
  WGC/DXGI capture, native value acceptance or capture-preserving bypass,
  end-to-end pacing/overhead/input latency. Simulated decision timings establish
  no production response budget. Phase 1/2 Windows acceptance remains pending.
- Next action: review this pure policy, then follow the Windows delivery-age/drop
  investigation to accept/reject allowance, window, freshness and controller
  timing. Do not wire desired requests to native calls until Phase 4 owns
  serialization, manual-stop invalidation and verified operation mapping. Fetch
  and inspect remote changes before publication; push only to origin.

## Telemetry response-time and publication audit: 2026-12-02

- Owner: local development agent. Starting local commit:
  `a21f3008a620f3134a122cd8d94bbf03804d3952` on
  `development/phase3-responsiveness-policy`. Scope: verify publication and
  distinguish actual response-time work from already-addressed stale-data safety;
  update this progress record. No production code or timing default changed.
- **Actual response-time improvements: none implemented or verified.** The
  production adapter still uses a one-second ETW flush request, experimental
  1.25s measurement-endpoint delay, 100ms publication cadence and five-second
  default long window. The existing selector still reads that long window.
  Neither rejecting stale data nor imposing a tighter policy age budget makes
  callbacks arrive earlier or replaces older events in the average sooner.
- Verified existing remote deliveries in lafiean/openls by fetching origin and
  checking live branch refs:
  - `origin/development/phase2-fps-telemetry`:
    [`2e2ef974ffb8637a1f9315efc1df4e94e1259e67`](https://github.com/lafiean/openls/commit/2e2ef974ffb8637a1f9315efc1df4e94e1259e67),
    the bounded event-time telemetry implementation and managed validation.
  - `origin/fix/telemetry-measurement-age`:
    [`789e254c5a269d0f39e8819710f5b0765c3f5888`](https://github.com/lafiean/openls/commit/789e254c5a269d0f39e8819710f5b0765c3f5888),
    the read-time endpoint/last-event freshness fix. This is stale-data safety,
    not reduced telemetry response time.
- The Phase 3 commit was local-only at audit start. Published the reviewed source
  through the authenticated GitHub connector because HTTPS Git push could not
  obtain a username. Remote branch:
  `origin/development/phase3-responsiveness-policy`; exact implementation commit:
  [`0db4a4729b37035f1abccd5b093e5f5e7b8af982`](https://github.com/lafiean/openls/commit/0db4a4729b37035f1abccd5b093e5f5e7b8af982).
  Its source tree is `1ac2dbaa1d463d1d6ae92083834fbeb1da12295f`, identical to
  local `a21f3008a620f3134a122cd8d94bbf03804d3952`; different commit IDs reflect
  connector publication, not code differences. Its parent is the verified
  measurement-age fix. No PR/main merge or shared-history rewrite is included.
- Phase 3 adds a portable, unintegrated policy, delayed/burst-delivery simulations
  and a validated `EtwFlushSeconds` option (1..60s, existing one-second default).
  That option cannot request a shorter interval than the existing default.
  Simulated 200/400/600ms low-FPS decisions use different configured delivery
  allowances and a short policy window; they are not measured Windows delivery
  improvements and do not change the existing selector. See the
  [simulation conditions and results](./PHASE3_TESTING.md#deterministic-verification).
- Checks rerun for this audit on macOS ARM64, SDK 10.0.404/runtime 10.0.15:
  Release telemetry/check build passed with zero warnings/errors using
  `--no-restore`; all **153 telemetry assertions passed**. Commands:
  `dotnet build tests/telemetry-checks -c Release --no-restore -p:UseSharedCompilation=false -nodeReuse:false`
  and `dotnet tests/telemetry-checks/bin/Release/net10.0/telemetry-checks.dll`.
  The Phase 3 handoff's 4449 policy assertions and application build are prior
  recorded results, not fresh results from this audit. A policy rebuild attempted
  here stalled without a result and was terminated; no new policy-build pass is
  claimed. Documentation link/content/whitespace and exact staged-scope review
  apply to this follow-up; the three pre-existing staged Finder files are excluded.
- Remaining limitations: no Windows event-to-callback distributions, drop/recovery
  response measurements, or demonstrated reduction in response time. The 1.25s
  allowance remains a hypothesis; the five-second default average still covers
  events roughly 1.25s..6.25s old at publication. Windows provider/QPC/lifecycle,
  WGC/DXGI, native capture continuity, pacing, overhead and input latency remain
  unverified. No engine version/hash or Windows test conditions are available
  because no native trial ran on this Mac.
- Next action for actual responsiveness: investigate and implement a separately
  scoped lower-delay collection path and/or a faster measurement window for the
  consumer, then compare against the unchanged baseline using timestamped FPS
  steps. Measure event-to-callback, callback-to-publication and window threshold
  delay separately under idle/load, with loss/late-event correctness retained.
  Validate WGC/DXGI independently and record engine hash/version and workload
  conditions. Establish measured budgets before claiming improvement or changing
  production timing; the existing
  [Windows response investigation](./PHASE2_TESTING.md#delivery-age-and-drop-response-investigation)
  specifies the evidence. Freshness rejection remains a separate completed fix.

## Handoff format

For each task, append or update a concise entry containing:

- Task, owner/agent role, date, and starting commit.
- Branch/PR and affected scope.
- Completed behavior and supporting commit links.
- Checks actually run and results; checks not run and why.
- Decisions resolved, blockers, and unresolved assumptions.
- Next action, including any capability gate still open.

Coordinate ownership when two agents touch the same files. Fetch and inspect
remote changes before integrating; preserve others' work and never force-push
shared history to resolve divergence. Commit related documentation updates with
the behavior they describe.
