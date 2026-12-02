# Development progress

Last updated: 2026-12-01.

Repository: [lafiean/openls](https://github.com/lafiean/openls).
Analyzed application baseline: `a382695fe853500479d8eba393653744b36f6ac2`.

## Current status

Architecture and implementation planning are complete. Phase 1 investigation is
in progress: unmodified-source builds and Windows x64 packaging passed; the
Windows/GPU capability tests remain pending. The isolated diagnostic probe is now
implemented; latency-aware adaptive frame generation remains unimplemented.
Production application sources, project definitions, and the manifest remain unchanged.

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
| 2. Trustworthy telemetry | Not started | Measurement contract, health model, deterministic and Windows validation |
| 3. Pure responsiveness policy | Not started | Resolved policy semantics and deterministic tests |
| 4. Serialized native application | Not started | Session ownership, cancellation, verified live changes |
| 5. Runtime configuration | Not started | Validated atomic settings and chosen runtime interface |
| 6. Validation and release | Not started | Reproducible pacing, continuity, overhead, and latency evidence |

## Important findings to carry forward

- Current automatic selection restarts capture; seamless switching is unproven.
- Low FPS selects fixed x2/x3 rather than bypassing FG.
- A multiplier parameter is not verified as an adaptive-mode cap.
- Initial target propagation is defective; no fix has been applied.
- ETW process rates are estimates with attribution/health gaps.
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
