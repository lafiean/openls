# Historical development progress

**Metadata** — Scope: completed handoffs and delivery records. Status: historical; not current instruction. Load: provenance, prior checks, or handoff context. Related: [PROJECT_STATE](../PROJECT_STATE.md), [history README](./README.md).

Last updated: 2026-12-04.

Repository: [lafiean/openls](https://github.com/lafiean/openls).
Analyzed application baseline: `a382695fe853500479d8eba393653744b36f6ac2`.

## Status at this record

The [cross-branch onboarding index](../PROJECT_STATE.md) and
[remote audit](../reference/BRANCH_AUDIT.md) now distinguish main from all unmerged work.
Verified main is `6d3b4f503b1e87b99c6efcfc11897893481b2a18`, with the Phase 1
diagnostic merged. Production telemetry replacement, measurement-age correction,
dual-path delivery and pure responsiveness policy exist on separate feature
branches. The new policy is not wired into the frontend. Phase 3 and low-latency
telemetry require reconciliation before a controller consumes provisional input.
Windows native capabilities, telemetry acceptance and release budgets remain open.

*Dated correction, 2026-12-02 (later same day):* PR #2 merged
`docs/multi-agent-onboarding`, so current verified main is `e964920`, not
`6d3b4f5`. The
[reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md#verified-remote-state)
re-records every origin head and re-executes the managed suites; the phase and
branch statements in this document remain accurate.

This main-based documentation delivery contains no feature merge or production
edit. Historical entries below retain their original branch/publication/test
scope; “not run” and “local-only” statements there describe those dated tasks.
Additional branch-specific handoffs are preserved through the
[audit's immutable links](../reference/BRANCH_AUDIT.md#implementation-deltas-and-preserved-history),
not replaced with the current summary.

The shared documents are intended for the local development agent and the
separate GitHub-connected agent. A plan item is not completed merely because it
is described in documentation. Git history and remote branch state establish
commit/publication status; this initial record does not claim a future commit SHA.

## Completed work

- [x] Reviewed the managed FG lifecycle, native interface, FPS monitoring,
  automatic selection, threading, configuration, and performance risks.
- [x] Distinguished source evidence, repository-reported native behavior, and
  unverified capabilities in [ARCHITECTURE.md](../reference/ARCHITECTURE.md).
- [x] Defined the phased implementation and acceptance gates in
  [ROADMAP.md](../reference/ROADMAP.md).
- [x] Recorded responsiveness priorities, constraints, and unresolved questions in
  [DECISIONS.md](../reference/DECISIONS.md).
- [x] Established project and handoff requirements in [AGENTS.md](../../AGENTS.md).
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
| 2. Trustworthy telemetry | Implemented/checks reported, unmerged; age and dual-path follow-ups also unmerged | Reconcile interfaces and validate Windows attribution, QPC, delivery, loss, lifecycle and cost |
| 3. Pure responsiveness policy | Portable implementation/checks reported, unmerged; no frontend wiring | Reconcile dual-path protective input while retaining confirmed-only recovery; Windows response budgets |
| 4. Serialized native application | Not started | Session ownership, cancellation, verified live changes |
| 5. Runtime configuration | Not started | Validated atomic settings and chosen runtime interface |
| 6. Validation and release | Not started | Reproducible pacing, continuity, overhead, and latency evidence |

## Important findings to carry forward

- Current automatic selection restarts capture; seamless switching is unproven.
- Low FPS selects fixed x2/x3 rather than bypassing FG.
- A multiplier parameter is not verified as an adaptive-mode cap.
- Initial target propagation is defective; no fix has been applied.
- ETW process rates are estimates. Main's health/history/session defects are
  replaced on Phase 2 descendants; broader attribution and Windows acceptance remain open.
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
tests, native settings experiments and input-latency benchmarks remain unperformed
in the recorded development tasks. Portable policy tests were subsequently
implemented/reported on the Phase 3 branch; see PROJECT_STATE for scoped counts.
The native binary and decompiled original application are absent. Existing CLI
smoke tests are not evidence for the planned feature.

## Next development action

Review existing Phase 2/age/dual-path/Phase 3 work in the
[recommended integration sequence](../PROJECT_STATE.md#current-status-at-a-glance),
claiming a specific task before edits. Have a Windows operator execute the
[native probe](../../experiments/native-fg-probe/README.md) and linked telemetry
runbooks. Resolve timing/native capability gates before Phase 4. Preserve desired
bypass versus actual capture state; never label capture restarts seamless.

## Phase 1 handoff: 2026-12-01

- Owner: local development agent; starting commit
  `887597cffef0b1257968cec24549781cc6907f0a`.
- Branch: `investigation/phase1-native-capabilities`. Scope: builds, dependencies,
  runtime-interface review, native capability test matrix, measurement protocol,
  and an isolated probe proposal; see [PHASE1.md](../reference/PHASE1.md).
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
- Scope: [standalone diagnostic](../../experiments/native-fg-probe/README.md), paired
  settings trials, watchdog/cancellation, full native-call/callback JSONL records,
  external raw-QPC present-gap analysis, and deterministic checks. The original
  twelve application/probe source/project/manifest files remain unchanged.
- Baseline: rebuilt the unchanged application before native testing; Release
  build and forced rebuild passed with zero warnings/errors and matching
  same-location DLL/PDB hashes. SDK 10.0.404; no application packages. Detailed
  evidence and limitations are in [PHASE1.md](../reference/PHASE1.md#8-implemented-diagnostic-utility).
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
  in progress; follow the [Windows runbook](../../experiments/native-fg-probe/README.md).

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
  Python 3.9.6, macOS ARM64. See [PHASE1.md](../reference/PHASE1.md#9-delivery-review-and-repeated-verification)
  for source identity, commands, package hashes, and limitations.
- Verified the original application and existing probe directories still match
  `887597c`. This follow-up updates documentation only; no production behavior or
  latency-aware controller was added. The [Windows runbook](../../experiments/native-fg-probe/README.md)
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

## Multi-agent onboarding handoff: 2026-12-02

- Owner: current documentation agent. Task: repository-wide onboarding and
  coordination only; no production functionality or feature merge authorized.
- Starting checkout: `development/low-latency-telemetry` at
  `bd7c4f4cbb207cae02f8d623f85776f5740c2ee9`. After fetching all origin/upstream
  branches, created `docs/multi-agent-onboarding` directly from verified
  `origin/main` at `6d3b4f503b1e87b99c6efcfc11897893481b2a18`.
- Owned files: [PROJECT_STATE.md](../PROJECT_STATE.md), [BRANCH_AUDIT.md](../reference/BRANCH_AUDIT.md),
  [AGENTS.md](../../AGENTS.md), [README.md](../../README.md),
  [ARCHITECTURE.md](../reference/ARCHITECTURE.md), [ROADMAP.md](../reference/ROADMAP.md),
  [DECISIONS.md](../reference/DECISIONS.md), and this progress record. No source/project,
  dependency, manifest, native binary, license or ignore change is included.
  Three pre-existing staged Finder metadata additions are preserved/excluded.
- Completed audit: all six origin branches and both upstream branches fetched;
  exact heads, all 15 origin merge-base/ahead-behind comparisons, divergent source,
  overlapping files, historical handoffs, checks and runbooks inspected. main
  includes Phase 1; Phase 2/age/policy/delivery remain unmerged. P/L share age-fix
  ancestry and need reconciliation. Local and remote Phase 3/latency trees match
  despite differing publication IDs. See BRANCH_AUDIT for exact identities.
- Decisions/limitations: D-034 establishes onboarding/ownership/evidence rules.
  Preserve D-019..D-033 branch scope; D-029 remains unused. Existing Phase 3
  implementation and low-latency telemetry must not be recreated from stale
  “not started” summaries. Provisional protection cannot establish recovery.
  Estimated caps, active settings adoption and capture-preserving bypass remain
  separate native gates. No engine hash/runtime evidence is supplied here.
- Environment discovery: IDE tools report system SDK 11.0.100 ARM64 and .NET
  runtimes 11.0.0. Prior branch results used SDK 10.0.404/runtime 10.0.15;
  those results are attributed to their committed handoffs, not rerun here.
- Validation: all 162 relative link occurrences, 33 pinned source/tree links and
  18 heading anchors across 10 Markdown files resolve; whitespace review passes.
  Documentation consistency/content and explicit Git scope review are included.
  No managed suite, Windows ETW, native engine, WGC/DXGI, GPU or latency test is
  run for this task. Exact publication identity is recorded below.
- Next action: review this documentation branch; assign an integration owner and
  separate authorized task for the recommended Phase 2 -> age -> reconciled
  low-latency/Phase 3 sequence. Assign a Windows operator for pending runbooks.
  No additional agent has an implementation assignment or editing lock inferred
  from this document. Feature branches remain unchanged and unmerged.

### Publication verification

- Documentation content delivery:
  [`b39db3d13c5c4daf69815e68abab0f0ed8690439`](https://github.com/lafiean/openls/commit/b39db3d13c5c4daf69815e68abab0f0ed8690439)
  on `origin/docs/multi-agent-onboarding`; sole parent is the exact main base
  `6d3b4f503b1e87b99c6efcfc11897893481b2a18`. Published tree:
  `cff22c78d1874984d4815db539417b1f1f7d9aca`.
- Published through the authenticated GitHub connector, fetched back and verified:
  all eight Markdown paths and blob hashes match the reviewed staged content;
  no production, project, manifest, license, ignore, binary or metadata changes.
  The local documentation branch was advanced to that exact remote commit without
  changing index/working files. Original three staged Finder metadata blobs match
  their starting hashes and remain excluded. No feature ref was changed.
- Re-fetch immediately before publication found all six audited origin and two
  upstream heads unchanged. Relative links (162), pinned source/tree links (33),
  anchors (18), whitespace and content/scope checks pass. Build/test/native
  results remain the historical branch reports; no Windows gate was closed.
- This publication-record follow-up is a documentation-only child of the content
  delivery, preserving its exact identity. Use the branch's final tip for review;
  the final delivery reply reports that tip SHA. Next task/Windows ownership
  remains unassigned as described above; no implementation or merge is inferred.

## Documentation merge handoff: 2026-12-02

- Owner: current Codex merge agent, explicitly authorized by the user to merge
  only `docs/multi-agent-onboarding` into `main` through the GitHub connector.
- Exact starting main: `6d3b4f503b1e87b99c6efcfc11897893481b2a18`;
  documentation tip: `efa47fb3d6f63cea2fed73e12a85341478d8b8d8`.
  GitHub comparison confirms two commits ahead, zero behind, eight Markdown paths.
- Scope: existing documentation delivery plus this progress handoff and a dated
  [project-state](../PROJECT_STATE.md) integration note. Preserve prior audit
  snapshots and feature-branch history. No production integration is authorized.
- Checks: all origin/upstream refs fetched; heads match the prior audit.
  Documentation-only scope and whitespace check pass. Relative-link review and
  GitHub mergeability/head verification are required before merging.
- Existing three staged Finder metadata additions remain local and excluded.
  No application/native tests are required for this documentation-only merge.
- Next action: merge the reviewed documentation PR, verify the published main
  head and record exact delivery in the PR merge history. Implementation and
  Windows validation owners remain unassigned; feature branches remain unmerged.

## Telemetry/controller reconciliation review: 2026-12-02

- Task: independent reconciliation review of
  `development/low-latency-telemetry` (L) and
  `development/phase3-responsiveness-policy` (P), per the initial familiarization
  assignment. Owner role: local implementation agent. Scope: review only — no
  production edit, no feature merge, no native call.
- Exact starting commit: `origin/main` at
  `e964920`; branch `docs/telemetry-reconciliation-review`.
- Affected files: this handoff, the new
  [reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md), a dated
  [project-state](./PROJECT_STATE_2026-12-02.md#reconciliation-review-2026-12-02) note and
  [decision D-035](../reference/DECISIONS.md#product-operating-region-direction-2026-12-02).
  A pre-existing unstaged `.gitignore` macOS-metadata addition was preserved and
  excluded.
- Verified heads at review: main `e964920`, Phase 2 `2e2ef97`, age fix `789e254`,
  Phase 3 `728bd8b`, low-latency `bd7c4f4`, Phase 1 `e9d0ebd`. Only Phase 1 is an
  ancestor of main. P and L share only the age-fix commit `789e254`.
- Checks actually run (macOS ARM64, SDK 11.0.100, runtime roll-forward to 11.0.0,
  cached net10.0 reference pack; not the recorded SDK 10.0.404 host):
  `PASS: 150` telemetry at `789e254`; `PASS: 153` telemetry and `PASS: 4449`
  policy at `728bd8b` (policy only after adding the missing project reference);
  `PASS: 150` telemetry + `PASS: 1358` delivery at `bd7c4f4`; a trial merge of P
  into L compiled the Windows frontend with `EnableWindowsTargeting=true` and
  passed `153 + 1358 + 4449`.
- Blockers recorded: the Phase 3 policy-check project does not build as committed;
  delivery-allowance and confirmation-holdback bounds are mutually inconsistent;
  the confirmed endpoint is a fixed 1.25 s holdback that flushing cannot shorten;
  the policy age budget is not cross-validated; provisional telemetry has no
  policy input. The review quantifies the resulting ~1.5 s protective latency.
- *Dated correction, 2026-12-02 (post-merge):* the R-2 blocker above is superseded
  by [D-036](../reference/DECISIONS.md#reconciliation-corrections-2026-12-02).
  Provisional tolerance and confirmed holdback are independent; do not widen the
  provisional tolerance. Fresh provisional protection may override older valid
  confirmed evidence for bypass only; recovery requires sufficiently new confirmed
  evidence after the protective event. The other recorded blockers/evidence remain
  as stated for that review.
- Checks not run: any Windows execution, native engine loading, ETW attribution or
  delivery measurement, WGC/DXGI continuity, dedicated input-latency measurement,
  and SDK 10.0.404 reproduction. No native probe or telemetry acceptance runbook
  was executed.
- Next action: authorize the behavior-preserving collector integration (Phase 2 →
  age fix → L) as a separate task, then separately authorize the policy contract
  reconciliation. Windows validation ownership remains unassigned.

## Handoff format

For each task, append or update a concise entry containing:

- Task, owner/agent role, date, exact base/starting commit and declared affected files.
- Branch/PR, delivery commit and next owner/action; distinguish local/remote IDs.
- Completed behavior and supporting commit links.
- Checks actually run and results; checks not run and why.
- Decisions resolved, blockers, and unresolved assumptions.
- Next action, including any capability gate still open.

Coordinate ownership when two agents touch the same files. Fetch and inspect
remote changes before integrating; preserve others' work and never force-push
shared history to resolve divergence. Commit related documentation updates with
the behavior they describe.


## Context-efficient documentation refactor: 2026-12-02

- Owner: documentation agent. Task: modularize documentation for progressive
  loading; documentation only, with no production source, feature merge, or native
  call.
- Starting base: `e5f5a0c` (`origin/docs/telemetry-reconciliation-review`, which is
  main `e964920` plus four documentation paths). Branch:
  `docs/context-efficient-docs`.
- Content delivery:
  `98a4d0d63c070286857195c2a1dc1a4c18016ae9` on `origin/docs/context-efficient-docs`.
  This handoff-record commit is a documentation-only child of that delivery.
- Scope: `AGENTS.md`, README start links, `docs/INDEX.md`, `docs/ACTIVE_TASKS.md`,
  Tier 1 subsystem summaries, Tier 2 reference moves, Tier 3 history archive and
  pre-refactor project-state snapshot, and `docs/reference/CONTEXT_BUDGET.md`.
  No source/project/manifest/license or feature behavior change.
- Checks run: 337 relative/anchor links across 23 Markdown files, whitespace
  (`git diff --check`), credential/private-path scan, line-count preservation for
  moved documents, and full staged-scope review. No application build, native,
  ETW, or Windows test was run; this was documentation-only.
- Measurement: baseline mandatory reading estimated at 36,019 tokens (UTF-8
  bytes ÷ 4); Tier 0 after refactor is 4,201 including AGENTS.md (2,765 excluding
  the instruction layer). Routed task loads fall by roughly 54–89%.
- Limitations: total documentation bytes grew because routing, ownership, and
  summaries were added; the 1–2k mandatory target was not met while retaining all
  safety, ABI, coordination, and evidence text. Branch-only runbooks remain
  commit-pinned on their unmerged branches. No PR or merge is included.
- Next action: independent review of the documentation branch; implementation and
  Windows owners remain as listed in [ACTIVE_TASKS](../ACTIVE_TASKS.md). Main
  remains `e964920`; no feature branch is merged.


## Reconciliation corrections: 2026-12-02

- Owner: documentation agent. Task: apply accepted corrections to the
  context-efficient documentation; no production source or feature merge.
- Starting base: `origin/main` `c4db6af`. Branch:
  `docs/reconciliation-corrections`.
- Content delivery:
  `c53ea31d5028f2a21a19c9d4785b1e73bd226f36`; merged to main by fast-forward
  (`c4db6af..c53ea31`). A documentation-only delivery-record follow-up is the
  final main tip; the content commit remains `c53ea31`.
- Changes: correct R-2 (provisional delivery tolerance and confirmed holdback are
  independent); define fresh-provisional protective precedence with confirmed
  recovery after the protective event and no provisional recovery/generation/
  increased targets; add D-036; preserve the original review with dated
  corrections; update PROJECT_STATE, ACTIVE_TASKS, INDEX, TELEMETRY, POLICY,
  INTEGRATION, VALIDATION, and the context budget.
- Ownership check: no `integration/*` remote branch and no open integration PR
  existed at 2026-12-02; INT-001/INT-002 remain unassigned. DOCS-002/DOCS-003 are
  complete.
- Checks: 348 relative/anchor links across 23 Markdown files; whitespace;
  credential/private-path scan; full diff docs-only. No application build,
  native, ETW, or Windows test was run.
- Remaining blockers: R-1 and R-3..R-7; Windows capability/delivery acceptance;
  native actuation. No feature branch is merged.
- Next action: claim INT-001/INT-002 under separate authorization and implement
  the corrected protective precedence with combined tests.


## INT-001 collector integration: 2026-12-02

- Owner: Copilot coding agent. Task: INT-001 collector integration, authorized
  2026-12-02. Delivery branch: `integration/telemetry-controller`.
- Starting base: `origin/main` `be23501` (main). Feature sources:
  `789e254` (`fix/telemetry-measurement-age`, containing Phase 2 `2e2ef97`) and
  `bd7c4f4` (`development/low-latency-telemetry`).
- Implementation commits: `8028864` (claim), `74ac748` (merge `789e254`),
  `82399a1` (merge `bd7c4f4`), `3423ea4` (documentation). Published on
  `origin/integration/telemetry-controller` at
  `3423ea49215ff2f959b4461286d348f726f0f765`; this delivery-record commit follows.
  The branch is not merged to main. Phase 3 `728bd8b` is not included.
- Scope: Phase 2 telemetry, measurement-age fix and low-latency collector;
  documentation reconciliation only. No controller, policy, native actuation,
  capture, profile or manifest change.
- Conflict resolution: source and tests merged without textual conflicts. The
  pre-refactor `ARCHITECTURE`, `DECISIONS`, `ROADMAP` and `PROGRESS` paths were
  resolved in favour of the modular main structure; branch evidence stays pinned
  to its commits. The Phase 2/delivery runbooks moved to `docs/reference/`.
- Configuration/interface result: one `DeliveryOptions` contract
  (`ExplicitFlushMilliseconds=20`, `DrainMilliseconds=10`,
  `ProvisionalPublishMilliseconds=25`, `MaximumDeliverySeconds=0.1`,
  `BufferKilobytes=64`, diagnostics off) validated together with
  `TelemetryOptions`. Automatic `FlushTimer` stays one second. The 1.25 s
  confirmed holdback and 100 ms provisional tolerance remain independent per
  D-036. No policy consumes provisional data.
- Checks run (macOS, SDK 11.0.100, `DOTNET_ROLL_FORWARD=Major` because only
  runtime 11.0.0 is installed): `PASS: 150 telemetry checks`; `PASS: 1358
  delivery architecture checks`; `dotnet build openls -c Release` (0 warnings,
  0 errors); `dotnet build probe -c Release` (pre-existing CS8632 warning);
  `dotnet build experiments/telemetry-latency -c Release` and
  `experiments/telemetry-perf -c Release` (0 warnings, 0 errors); `dotnet publish
  openls -c Release -r win-x64 --self-contained false -o openls/bin/win-x64`.
- Evidence limits: managed simulations, cross-compilation and packaging only. No
  Windows ETW, GPU, delivery-latency, settings-adoption or capture-continuity
  evidence. SDK 10.0.404 was not reproduced. `153` telemetry and `4449` policy
  counts do not apply because Phase 3 is not merged.
- Remaining issues: R-1 and R-3..R-7; Phase 3 policy merge; provisional protective
  precedence and recovery rules; Phase 3 `EtwFlushSeconds` versus explicit flush
  ownership; combined suites; Windows acceptance (WIN-001); native actuation
  (PHASE4-001).
- Next action: INT-002 on a branch based on INT-001, under separate
  authorization. INT-001 does not authorize native actuation or protective policy
  implementation.

## INT-002 policy contract reconciliation: 2026-12-03

- Owner/role: Copilot SDK agent (INT-002), single owner for this integration
  branch. Branch: `integration/telemetry-controller`.
- Starting base: `origin/integration/telemetry-controller` at `dfd912d`
  (INT-001 delivery record), itself based on main `be23501`.
- Implementation commits: `7fe1593` (claim), `1d5f220` (merge Phase 3
  `728bd8b`), `302a82c` (reconciled telemetry/policy contract), `2e4c564` (documentation
  handoff). Published on `origin/integration/telemetry-controller`; this record
  commit follows as the branch head. Not merged to main; no PR opened. Not merged to main; no PR
  opened.
- Scope: managed telemetry and policy integration only. R-1 and R-3..R-7;
  protective-only provisional input; post-protection confirmed recovery;
  combined deterministic checks; reproducible timing simulation; documentation
  reconciliation. No production wiring, capture lifecycle or `Lossless.dll`
  change. The controller is still absent from the frontend and publish output.
- Merge resolution: Phase 3's old-path docs were deleted in favour of the modular
  docs; `docs/PHASE3_TESTING.md` moved to `docs/reference/`; `EtwFps` kept the
  low-latency buffers/limits and added Phase 3's configurable automatic flush
  timer. Policy-check project gained the direct telemetry reference (R-1).
- Contract changes: `AtRead` requires an explicit provisional budget (R-5);
  `PolicySettings` requires `MaximumProvisionalAgeSeconds` and validates
  `MaximumMeasurementAgeSeconds >= MeasurementDelaySeconds + SnapshotSeconds`
  (R-4); fresh provisional below-floor evidence latches a protective bypass that
  can override valid confirmed generation but can never generate, recover or
  raise a target; recovery requires an advancing confirmed endpoint and a native
  present after the protection instant, plus persistence/gap/dwell; manual
  stop/pause, settings and target epochs clear the latch; explicit flushing is
  primary and the automatic timer is validated as fallback (R-6); health/loss
  publications drain to a frozen endpoint before latching/publishing (R-7).
- Checks run (macOS ARM64, SDK 11.0.100, `DOTNET_ROLL_FORWARD=Major` because only
  runtime 11.0.0 is installed): `PASS: 153` telemetry; `PASS: 1370` delivery;
  `PASS: 4532` policy; `PASS: 34` combined telemetry/policy; builds for
  `openls`, `probe`, `policy`, `tests/policy-checks`, `tests/integration-checks`,
  `experiments/telemetry-latency`, `experiments/telemetry-perf` and
  `experiments/policy-simulation`; `dotnet publish openls -c Release -r win-x64
  --self-contained false -o openls/bin/win-x64`.
- Simulation (not Windows evidence): 60→20→60 native FPS, 5 ms ticks, 25/100 ms
  publication, 0.3 s persistence. With a 1.25 s holdback and 0–100 ms delivery
  delay, provisional protection followed the drop by 50–175 ms and recovery by
  1800 ms. With 250 ms delivery the provisional view was suppressed and
  confirmed-only protection took ~1500 ms. With a 0 ms holdback any positive
  delivery delay failed closed instead of reporting low FPS.
- Evidence limits: managed simulations, cross-compilation and packaging only. No
  Windows ETW, GPU, delivery/latency, settings-adoption, capture-continuity or
  input-latency evidence. SDK 10.0.404 was not reproduced. Simulated response and
  recovery numbers are not budgets; Q-024 and Windows acceptance remain open.
- Remaining defects/limitations: no Windows validation of the new precedence or
  the 1.25 s holdback; no native actuation, strict cap enforcement or
  capture-preserving bypass; process-aggregate attribution and non-DXGI blind
  spots unchanged; the legacy selector and its state-ordering defects remain
  current application behavior; the branch is unmerged.
- Next action: independent review of `302a82c` and the documentation commit; then
  WIN-001 Windows capability/delivery acceptance. PHASE4-001 remains blocked on
  INT-002 review and WIN-001; it requires a new authorizing task.

## INT-002 independent review corrections: 2026-12-03

- Owner/role: Copilot SDK agent (INT-002 review follow-up), unmerged
  `integration/telemetry-controller`.
- Starting commit: `6fdda71` (published INT-002 delivery). Corrections:
  `cb4b338`; review documentation `8eb3997`; this record commit follows. No merge to main, no production
  wiring, no native call, no capture-lifecycle change.
- Finding 1 (automatic-only diagnostics rejected): `DeliveryOptions` no longer
  requires the automatic flush period to fit the 100 ms provisional tolerance.
  `--flush-ms 0` validates again as a confirmed-only condition; the provisional
  view reports `ProvisionalStatus.AutomaticOnly`, no rate and `Unavailable`
  confidence. The tolerance is unchanged. All documented flush (0/10/20/50/100),
  buffer (4/16/32/64) and confirmed-delay 1250 ms comparison configurations are
  accepted by tests.
- Finding 2 (policy/validity horizon): `PolicySettings.Validate` now requires
  `Telemetry.StaleSeconds >= MeasurementDelaySeconds + SnapshotSeconds` and
  `MaximumMeasurementAgeSeconds <= Telemetry.StaleSeconds`. Always-stale
  (structurally impossible generation) and unusable-budget configurations throw;
  explicit bypass-only settings (multiplier one) and long-window diagnostics with
  a covering horizon remain valid.
- Finding 3 (anchor and recovery): the protection anchor is the provisional
  publication's evidence time, not the evaluation time. Repeated reads/evaluations
  of one publication no longer advance it; a new protective publication advances
  it monotonically. Regressions added for overlapping pre/post-protection windows,
  long averaging windows, zero recovery persistence, brief single-publication
  drops, repeated identical protective snapshots, and settings/target epochs
  during protection.
- Checks (macOS ARM64, SDK 11.0.100, `DOTNET_ROLL_FORWARD=Major`): `PASS: 153`
  telemetry; `PASS: 1396` delivery; `PASS: 4563` policy; `PASS: 43` combined;
  builds for `openls`, `probe`, `policy`, both check runners, telemetry-latency,
  telemetry-perf and policy-simulation; Windows x64 publish with no policy
  assembly in the output. Simulation adds automatic-only rows: confirmed
  protection ~200 ms with no holdback, ~1500 ms with a 1.25 s holdback; a 0 ms
  holdback with 100 ms delivery fails closed.
- Evidence limits: managed simulations, cross-compilation and packaging only. No
  Windows ETW/GPU/delivery/input-latency evidence. The 1.25 s confirmed holdback
  still dominates confirmed-only response; Q-024 remains open. SDK 10.0.404 was
  not reproduced.
- Remaining defects: controller unwired; no native actuation, strict cap or
  capture-preserving bypass; process-aggregate attribution/non-DXGI blind spots;
  legacy selector defects; branch unmerged.
- Next action: WIN-001 Windows capability/delivery acceptance, including the
  documented `--flush-ms 0` confirmed-only comparison. PHASE4-001 remains blocked
  on WIN-001, native capability evidence and a new authorizing task.

## WIN-001 toolkit preparation: 2026-12-03

- Owner/role: Copilot SDK agent (VS Code), WIN-001 toolkit preparation. Branch
  `testing/win001-toolkit` from INT-002 head `d70a5aa`. No merge to main, no native
  call, no production policy wiring, no capture API change, no engine/DLL
  modification.
- Scope: a controlled Windows DXGI workload with QPC Present logging and
  `steps.csv` markers; an observational policy dry-run; PowerShell 5.1 launchers
  for environment, engine, workload, native baseline/capability, telemetry
  flush/buffer/drop-response, overhead, checks and result packaging; workload
  configs; a Python present-pacing summary; package builder with provenance and
  SHA-256 manifest; operator START-HERE/QUICK-START/RUNBOOK.
- Workload: D3D11 flip-model window, visible animated content, configurable FPS
  steps, short dips, complete presentation pauses, optional CPU/GPU pressure,
  monotonic pre-Present QPC ticks, actual transition markers, PID/HWND identity.
  Configs cover baseline, drop/recovery, rate ladder, pressure dips, long run and a
  one-hour native session. A segment with `fps: 0` submits no presents and is never
  a zero-FPS telemetry measurement.
- Observation boundary: `policy-observer` runs the reconciled policy against real
  ETW with no engine loaded and no settings submitted; output is explicitly
  **desired**, not engine behavior. The toolkit does not enable Phase 4 actuation.
- Safety/automation: scripts launch only owned processes, stop only those PIDs,
  refuse to overwrite evidence, create uniquely named run directories, require a
  native baseline gate before settings-change trials, and never modify the engine,
  system graphics settings or security configuration.
- Packaging: 13 tools published self-contained for Windows x64 into one shared
  runtime folder (no .NET runtime needed on the gaming PC). Excludes
  `Lossless.dll`, PDBs, credentials and binaries; writes `PROVENANCE.json`,
  `MANIFEST.sha256.json`/`.txt` and a sanitized result collector. Tradeoff: ~80 MiB
  uncompressed / ~35 MiB ZIP versus roughly ten times that for per-tool single-file
  runtimes, or a smaller framework-dependent package that requires .NET 10 x64.
- Checks (macOS ARM64, SDK 11.0.100, `DOTNET_ROLL_FORWARD=Major`; not a
  reproduction of SDK 10.0.404/runtime 10.0.15): `PASS: 153` telemetry, `PASS:
  1396` delivery, `PASS: 4563` policy, `PASS: 43` combined, `54` probe checks, `48`
  workload timeline/config checks, `9` `test_analyze.py` cases, `6` present-summary
  cases. All 15 scripts parse (PowerShell 7.7 parser; 5.1 compatibility by
  construction, not executed). All 13 apphosts are PE32+ x86-64; package manifest,
  ZIP integrity, no-engine-binary and no-PDB checks pass.
- Evidence limits: macOS builds/checks and packaging only. D3D presentation, ETW
  delivery, native ABI/trials, settings adoption, capture continuity, GPU cost,
  input latency and actual Windows PowerShell execution remain pending. No success
  claim for Windows validation.
- Remaining defects/risks: workload uses windowed `Present(0,0)` and depends on
  display/DWM behavior; `d3dcompiler_47.dll` is required; observer response includes
  delivery/averaging/evaluation and is not actuation latency; sanitization is
  best-effort and needs review; native capabilities remain undetermined.
- Next action: execute the package [toolkit README](../../tools/win001/README.md)
  on the Windows host: environment → engine → telemetry baseline → native baseline;
  then the capability/delivery matrices. Return sanitized evidence for review.
  PHASE4-001 remains blocked.
- Publication: package source commit `427f0ab` on `testing/win001-toolkit`
  (starting commit `d70a5aa`; initial toolkit `d78c20d`; sanitizer/host-provenance
  fix `a430f02`). Package folder
  `artifacts/win001-toolkit/`; archive
  `artifacts/win001-toolkit.zip` = 36,903,729 bytes (35.2 MiB), SHA-256
  `24609708fd5b828b42ff7f4feffa1299164670420d31ec1ee0a8bbaf16695124`; 272 files,
  79.8 MiB uncompressed. `PROVENANCE.json` records source commit `427f0ab`, branch
  `testing/win001-toolkit`, clean tree. Compiled artifacts and results are not
  committed. Not merged to main.

## WIN-001-C1 launcher correction: 2026-12-03

- Owner/role: Copilot SDK agent (VS Code), WIN-001 toolkit launcher correction.
  Branch `testing/win001-toolkit`; starting commit `d2fbf54`; implementation
  `ca3ae2f`. No merge to main, no native call, no production policy wiring, no
  capture API or engine change.
- Windows evidence (operator-executed, actual Windows, not simulation): build 26300,
  Radeon RX 6700 XT driver 32.0.21045.29003, ETW verified, 13 x64 executables and
  272 original manifest entries verified. At `427f0ab`, `Test-Environment.ps1`
  failed in `Invoke-ToolProcess` with the empty `-ArgumentList` validation error and
  blank exit codes for `presentation-workload.exe --validate-config` and
  `openls.exe --help`. Bypassing the launcher, those commands and
  `native-fg-probe-checks.exe`/`presentation-workload-checks.exe` returned 0
  (workload config valid, OpenLS startup, 54 probe checks, 48 workload checks).
- Root causes/fixes: empty `-ArgumentList` is now omitted; captured tools run
  through an owned `System.Diagnostics.Process` with async byte-stream capture and
  reliable `ExitCode`; Windows `CommandLineToArgvW` quoting replaces the old
  `\"`/trailing-backslash handling; timeouts kill only the owned process tree and
  drain both streams. The long-running workload keeps `Start-Process` but caches
  `.Handle`. `Test-NativeBaseline.ps1` `-Pid` became `-TargetPid` (alias `-Pid`) to
  avoid the read-only `$PID` automatic variable.
- Regression: `Test-Launcher.ps1` 30/30 checks on macOS ARM64 PowerShell 7.7
  (no/explicit-empty/null arguments, multiple/space/quote/backslash arguments,
  executable path with spaces, stdout/stderr separation, zero/nonzero exit,
  `Start-OwnedProcess` exit code, timeout and cleanup). PSScriptAnalyzer 1.25.0
  against the Windows PowerShell 5.1 syntax/command/type profiles: no findings;
  all 17 scripts parse.
- Package: binaries reused byte-for-byte from verified `427f0ab`
  (`publishPerformed: false`, `binarySourceCommit` recorded); 274 files, 79.8 MiB
  uncompressed; archive `artifacts/win001-toolkit.zip` 36,912,025 bytes, SHA-256
  `e1c0ffa6277750fbcb8974d4d1a431fc4fc57a333ae195b1974b89221d4497fe`; scripts-only
  correction `artifacts/win001-toolkit-scripts-correction.zip` 46,607 bytes,
  SHA-256 `1e6a07b37b7316ea20371c97b0ff57a32776574046ac2a403920852e3a13fc1c`;
  manifest (274 entries) and ZIP integrity verified.
- Evidence limits: macOS PowerShell 7 runtime plus static Windows PowerShell 5.1
  analysis. The corrected scripts have not executed on Windows; Windows PS 5.1
  argv parsing, `taskkill` tree cleanup, D3D/ETW/native behavior and the four smoke
  invocations through the corrected launcher remain pending. No Windows success is
  claimed.
- Dated correction (C2, 2026-12-03): the C1 package later ran on Windows with exit
  code 0 and zero warnings; 274 manifest entries, 30/30 launcher checks and 15
  Python tests passed. The workload then failed at `GetBuffer(1)` before telemetry;
  see the C2 handoff below. The launcher-specific Windows evidence is now positive;
  the C2 alias/Steam/unittest changes remain build-host verified.
- Next action: replace the toolkit while preserving `results`, then rerun
  `Test-Environment.ps1` on the physical Windows host; engine discovery and the
  telemetry baseline follow. WIN-001 remains open; PHASE4-001 stays blocked.
- Publication: implementation `ca3ae2f`; this delivery record and the package
  metadata are published on `testing/win001-toolkit` (no merge to main).

## Repository consolidation: 2026-12-03

- Task/owner: CONSOLIDATION-001, Copilot SDK agent. Authorized repository
  consolidation and branch cleanup; no new feature behavior, no production native
  actuation, no promotion to main.
- Starting commit: `d61db95ef98d569a1e1adc3771d768e6670de9bf`
  (`testing/win001-toolkit`, tree `15636f9cc18564735c57b743c14dc7d1e84ed29d`).
  Base for the branch: integrated history from `origin/main` `be23501`.
- Created: `development` at the exact starting commit (no rebase, cherry-pick or
  rewritten commit), published to origin. `main` was not changed and remains
  `be235018519bce401840839e157f52c114943048`.
- Scope: create the permanent development branch, document the two-branch workflow
  in AGENTS/ACTIVE_TASKS/PROJECT_STATE/INDEX/branch audit, retire redundant refs
  after ancestry verification. Documentation-only edits; no source or test change.
- Ancestry: all retired tips verified ancestors of `d61db95` with
  `git merge-base --is-ancestor` before deletion. The three `development/*` refs
  were deleted first because Git cannot hold both `development` and a `development/`
  namespace; all three tips were verified first. Remaining refs were deleted only
  after `development` was published and its tree verified.
- Removed (origin): `development/low-latency-telemetry` `bd7c4f4`,
  `development/phase2-fps-telemetry` `2e2ef97`, `development/phase3-responsiveness-policy`
  `728bd8b`, `fix/telemetry-measurement-age` `789e254`,
  `integration/telemetry-controller` `d70a5aa`, `investigation/phase1-native-capabilities`
  `e9d0ebd`, `docs/context-efficient-docs` `d0ace35`,
  `docs/multi-agent-onboarding` `22934ff`, `docs/reconciliation-corrections`
  `be23501`, `docs/telemetry-reconciliation-review` `e5f5a0c`,
  `testing/win001-toolkit` `d61db95` (became `development`).
- Retained: `origin/main` `be23501`, `origin/development` `d61db95` plus this
  documentation commit; read-only `upstream/main` `a382695` and
  `upstream/openls-hdr` `ecb34f5`. All four closed PRs (#1–#4) were already merged
  to main.
- Unique work: none outside `d61db95`. Local-only `backup/*` commits were
  content-equivalent to published commits (for example `784a443` ≡ `bd7c4f4`,
  `b925bb1` ≡ `2e2ef97`, `5783d0d` ≡ `789e254`, `a21f300` ≡ `0db4a47`,
  `f0996d5` ≡ `728bd8b`, `dbc518d` ≡ `e9d0ebd`) and were retained locally, not
  published.
- Branch-dependent links: existing references were already commit-pinned; docs
  now state that retired branch names resolve to pinned commits on `development`
  or `main`.
- Checks actually run (macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`
  because only runtime 11.0.0 is installed; not a reproduction of SDK 10.0.404):
  `PASS: 153` telemetry, `PASS: 1396` delivery, `PASS: 4563` policy, `PASS: 43`
  combined, `PASS: 54` probe configuration/scenario, `PASS: 48` workload; Python
  `6` toolkit and `9` probe cases. Release builds of `openls`, `probe`, `policy`,
  `telemetry`, `native-fg-probe`, `telemetry-latency`, `telemetry-perf`,
  `presentation-workload`, `policy-observer` and `policy-simulation` succeed.
- Documentation checks: 55 Markdown files scanned, 0 broken relative links;
  whitespace/line-ending check clean (`git diff --check` and a CRLF/trailing-space
  scan over changed files).
- Checks not run: no Windows execution, ETW/GPU/native behavior, PowerShell
  launcher tests (no `pwsh` in this session), or Windows x64 publish re-run.
  Correction scripts still have not executed on Windows.
- Limitations: managed simulations and macOS builds are not Windows runtime
  evidence. WIN-001 Windows acceptance remains the open gate; PHASE4-001 stays
  blocked. No native actuation or production wiring exists.
- Next action: on a Windows host, replace the toolkit while preserving `results`,
  rerun `Test-Environment.ps1`, then follow START-HERE → telemetry baseline →
  native baseline and the documented matrices. New implementation tasks base on
  `development`; promotion to `main` needs explicit authorization.
- Publication: `development` first published at `d61db95`; the coordination-doc
  updates were published as `87fe6501c2a7cac96fb8e25bb91884aa4bc426e7`
  (`87fe650`), followed by the docs-only final-head record `77f65de`. The
  integrated source tree is unchanged from `d61db95` by these documentation
  commits. `main` remains `be235018519bce401840839e157f52c114943048`. Branch
  retirement completed after the `87fe650` publication; the final origin branch
  list contains only `main` and `development`. Verify the live heads with
  `git ls-remote origin refs/heads/main refs/heads/development`.

## WIN-001-C2 workload runtime correction: 2026-12-03

- Owner/role: Copilot SDK agent (VS Code), WIN-001 Windows workload correction.
  Branch `development`; starting commit `606077e`; implementation
  `907032ae5fe4e7868681f407a684e29b8d9aea7c`. No merge to main, no native call,
  no telemetry-algorithm, policy or production-wiring change, no capture API or
  engine/DLL modification.
- Actual Windows evidence: after the C1 package passed environment verification
  (exit 0, zero warnings, 274 manifest entries, 30/30 launcher checks, 15 Python
  tests), both telemetry baselines failed before collection. The controlled
  workload exited with code 3: `IDXGISwapChain.GetBuffer(1) failed (0x887A0001)`.
  `0x887A0001` is `DXGI_ERROR_INVALID_CALL`. The failed runs were retained. No
  Windows telemetry or native evidence exists yet.
- Root cause: DXGI documents `DXGI_SWAP_EFFECT_FLIP_DISCARD`/`FLIP_SEQUENTIAL` as
  exposing only buffer 0 for read/write; the workload created render-target views
  for buffers 0..2 at initialization. In addition, the immediate-context vtable
  indices omitted the four `ID3D11DeviceChild` methods (every context call was four
  slots early), and the back-buffer query used slot 25
  (`IDXGISwapChain1::SetBackgroundColor`) instead of slot 36
  (`IDXGISwapChain3::GetCurrentBackBufferIndex`). Swap-chain `GetBuffer` (9) and
  `Present` (8) were already correct.
- Corrected strategy: two-buffer `FLIP_DISCARD` chain; create one render-target
  view from `GetBuffer(0)` and re-bind it after every Present; do not create views
  for buffers 1..N-1. Validate the actual `GetDesc1` result. Select 5_0 or 4_0
  shader profiles from the feature level. Preserve timestamped pre-Present QPC,
  paced rates, transitions/pauses, window/PID identity and continuous animation.
- Diagnostics: adapter description, feature level, requested/actual swap-chain
  descriptors, HWND/client size, optional current index; failures include the
  failing operation, symbolic and numeric HRESULT, and the collected D3D state.
  `D3DContract.cs` centralizes descriptor validation, HRESULT/feature-level names
  and verified vtable slots.
- Standalone gate: `presentation-workload.exe --graphics-smoke --seconds 3`
  initializes D3D11/DXGI, renders paced frames and prints diagnostics, then
  `GRAPHICS_SMOKE=PASS` (exit 0) or `GRAPHICS_SMOKE=FAIL` (exit 3). It requires no
  ETW, engine DLL or evidence directory. `Test-Environment.ps1 -RunGraphicsSmoke`
  runs the same gate.
- PowerShell corrections: `Get-PythonCommand` skips Microsoft WindowsApps aliases
  and falls back to `py.exe -3`; unittest runs through `Invoke-ToolProcess` with
  separate stdout/stderr and the real child exit code (stderr progress cannot
  terminate PowerShell); `Find-EnginePath` reads the Steam registry `SteamPath`,
  machine keys and `libraryfolders.vdf`, then searches the Lossless Scaling game
  folder. Launcher regression is now 37 checks.
- Packaging: package builder gained `--republish` (with `--reuse-tools`) and
  `--update-zip`/`--base-package`. Eleven tools are byte-identical to the verified
  `ca3ae2f` package; `presentation-workload` and `presentation-workload-checks` are
  republished from `907032a`; `PROVENANCE.json` records the per-project map.
  Full package: 274 files, 79.9 MiB uncompressed, 36,925,106-byte ZIP, SHA-256
  `af0d73569515af6251bf9ac4d7823cc563fa5c8cdea883335404d9820b8f9034`.
  Incremental update against `ca3ae2f`: 18 entries, 258,559 bytes, SHA-256
  `7309a69f37a0a8ab939c29715a208d357cab3b812f261aa6f088c296a4d3f9cd`; it contains
  no `results/` path and applying it to a package copy preserves results and yields
  a valid package-wide manifest.
- Checks (macOS ARM64, SDK 11.0.100, `DOTNET_ROLL_FORWARD=Major`; not a
  reproduction of SDK 10.0.404/runtime 10.0.15): `102` workload checks (48
  timeline/config + 54 contract assertions), `153` telemetry, `1396` delivery,
  `4563` policy, `43` combined; `37/37` launcher checks on PowerShell 7.7; all 17
  scripts parse; PSScriptAnalyzer 1.25.0 reports no Windows PowerShell 5.1
  compatibility findings and no analyzer errors; full/update ZIP integrity and all
  274 manifest hashes verified; all apphosts x86-64; no `Lossless.dll` or PDB.
- Evidence limits: these are build-host checks. The corrected workload, the
  graphics smoke gate and the updated scripts have not executed on Windows. The C1
  launcher success is the only Windows evidence for the PowerShell pipeline. D3D
  presentation, ETW delivery, native ABI/trials, adoption, capture continuity, GPU
  cost and input latency remain pending.
- Publication: implementation `907032a`; documentation/package record
  `7e020f1` on `origin/development`. Starting commit `606077e`. No main merge,
  force-push or history rewrite. Package content corresponds to `907032a` with a
  clean tree; the documentation record follows it.
- Next action: apply the incremental update or full package preserving `results`;
  run `presentation-workload.exe --graphics-smoke --seconds 3` requiring
  `GRAPHICS_SMOKE=PASS`, then `Test-Environment.ps1 -RunGraphicsSmoke`, then rerun
  the telemetry baselines and native gates. WIN-001 remains open; PHASE4-001 stays
  blocked.

## WIN-001-C3 native probe foreground validation: 2026-12-04

- Owner: Copilot SDK agent. Starting commit: `d857f42` on `development`.
  Implementation commit: `6aeb6901505b11f69e50f016a914d37e7009967f`; packaging
  metadata commits: `f27a71745b73efcf256765883ca8c77c2a2b5f4d` (label) and
  `0dac30176fd19f51b7c07fe1d49ed06d86737450` (option normalization). No
  `main` promotion, no production actuation, no force-push.
- Scope: diagnose the native probe's active focus-guard abort; keep the guard
  fail-closed; add a pure focus classifier, deterministic cases and structured
  evidence; expose an explicit provisional engine-output policy; incorporate the
  two Windows-verified local PowerShell patches; refresh launchers, docs and
  packages.
- Operator-reported Windows evidence supplied for C2: the graphics smoke passed
  on the RX 6700 XT (D3D11 `FLIP_DISCARD`, 180 frames/3 s, 60 FPS, engine DLL
  `3.2.2.0`). The first corrected WGC baseline
  (`20261204-001424-native-baseline-wgc-r1`) found all 11 exports, `Init` true in
  20.19 ms, `ApplySettings` void in 0.58 ms, `Activate` true in 28.60 ms, and a
  callback with `status=2 error=0` for target HWND `394726`/source PID `8752`.
  It then aborted in the active focus guard because Win32 foreground was no longer
  the target. `UnInit` was clean, probe/watchdog exit was 3, and the workload
  submitted 60.004 FPS over 661 presents. The engine-output-window explanation is
  suspected but **unconfirmed**.
- Probe changes: [FocusGuard.cs](../../experiments/native-fg-probe/FocusGuard.cs)
  is a platform-free classifier for `ownership-only`, `target-foreground` and
  `active-target` requirements. The probe records a structured `focus` entry on
  every policy transition/failure with requirement, policy, verdict/code, target/
  foreground/engine-foreground HWND/PID/class/visibility/root facts, callback
  status/error/HWND/age, probe PID and console HWND; titles are not collected.
  `--focus-policy strict` remains the default and accepts only the target HWND.
  The opt-in `engine-output` policy requires a visible, top-level window owned by
  the probe (engine host), not the console, confirmed by `GetForegroundWindowEx`
  on the native STA as either that HWND or the source target. Target closure,
  ownership changes, callback errors/non-active states, unrelated apps, target-PID
  siblings, cancellation and watchdog termination remain fatal. Engine queries use
  `CoreThread`'s re-entrant inline path on the STA and drain query error info.
- Launcher changes: `-FocusPolicy strict|engine-output` on the native baseline and
  capability scripts (default `strict`), with the baseline gate keyed by capture
  API, engine hash, policy and freshness. Package docs explain the diagnostic-first
  sequence.
- PowerShell patches: `LauncherChecks.ps1` now uses `Get-PythonCommand` and passes
  its `File`/`Prefix` to `Invoke-PythonUnittest`; the operator reported `37/37`
  checks on Windows with this patch. `Ensure-NativeHelpers` now uses
  `Add-Type -TypeDefinition` with an explicit `Win001` namespace instead of
  `-MemberDefinition`; the operator reported it compiled and enabled collection.
  `Get-PythonCommand` additionally resolves `python3`/`python` on non-Windows
  build hosts, preserving the cross-platform launcher regression.
- Windows delivery observations (operator-reported, not rerun here): 20 ms flush,
  64 KiB buffers, 1250 ms holdback, 50 s produced a confirmed median of 60 FPS,
  `1874` healthy / `1816` confirmed / `1865` provisional-available windows, and
  `2997` event-to-callback samples with median 32 ms, p95 42 ms, p99 45 ms and
  maximum 46.7958 ms, with zero ETW loss, buffers lost, queue drops or late
  deliveries. Automatic-only rejected one late event at 1250 ms (max 1991.7483 ms)
  and one at 2500 ms (max 2835.0625 ms), with zero ETW/queue losses. The 2500 ms
  holdback exceeds the default 2 s freshness horizon and is diagnostic only.
  Production tolerances were not changed; negative evidence is retained and Q-024
  remains open.
- Build-host checks (macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`,
  not a reproduction of SDK 10.0.404/runtime 10.0.15): `77` probe checks (23 new),
  `102` workload, `153` telemetry, `1396` delivery, `4563` policy, `43` combined,
  `37/37` launcher on PowerShell 7.7.0, all 17 scripts parsed, `9` `test_analyze.py`
  and `6` present-summary Python cases passed, and the `Win001.Native` helper
  compiled from `Add-Type -TypeDefinition`. The frontend, probe, policy/telemetry
  projects and Windows x64 publish of the changed tools succeeded. The C3 probe and
  new `-FocusPolicy` launcher wiring have not run on Windows.
- Packages, built from clean worktree package-source commit `0dac301` against
  exact base package `907032a`: complete `artifacts/win001-toolkit` (274 files,
  79.9 MiB) and ZIP
  `artifacts/win001-toolkit.zip` (36,943,228 bytes, SHA-256
  `147671f206b12607561595a7d3995216b3cf4ce6dba182df32dc67f9f4a5ac36`);
  incremental `artifacts/win001-toolkit-update-0dac301.zip` (18 entries, 285,424
  bytes, SHA-256
  `9f307bdb2aacb27c119847ee69081977774730c2d509a84bb6ac1edb9f8efb43`, no `results/`
  paths). Eleven tools were reused byte-for-byte from the C2 base; the probe and
  probe-checks were republished from `0dac301`. Extracting the update over a copy
  of the base reproduced every complete-package hash (0 differences). All 13
  apphosts are PE32+ x86-64; no `Lossless.dll` or PDB is packaged.
- Limitations: the engine output window identity is unconfirmed; the opt-in policy
  is provisional. Native settings adoption, capture continuity, GPU cost and input
  latency remain unverified. The Windows delivery observations are single-run
  operator reports.
- Next action: apply the update/complete package; run the strict WGC/DXGI baseline
  diagnostics and review the `focus` records; only then repeat the baseline with
  `-FocusPolicy engine-output`; run settings-change trials only after a passing
  baseline for that policy; rerun telemetry matrices and Q-024 measurements; publish
  sanitized engine-scoped evidence.

## WIN-001-C4 post-activation focus settlement: 2026-12-04

- Owner: Copilot SDK agent. Starting commit: `1aa260e` on `development`.
  Implementation/package-source commit:
  `f2a2d72f9e8ecbe747bf6d54cf7067293c04e9db`. No `main` promotion, no production
  actuation, no force-push.
- Scope: explain and bound the null Win32 foreground observed immediately after
  native activation; add a pure settlement classifier and deterministic cases;
  keep the strict default and the engine-output identity checks; do not add
  production wiring or actuation.
- Operator-supplied raw evidence is staged externally for the C3 package
  (`0dac301`). Environment run
  `20261204-010147` passed: 274 manifest entries, `37/37` launcher checks, 15
  Python tests, 77 probe checks, 102 workload checks and
  `GRAPHICS_SMOKE=PASS`. Strict WGC run
  `20261204-010200-native-baseline-wgc-r1` used engine `3.2.2.0` (SHA-256
  `626B196D799606CD4250B7B29E04228692AB70CF56A5D1BBB56D748C8219F0EB`) and
  recorded target HWND `1705782`/source PID `11856` valid and visible, active
  `status=2 error=0` callback (age 2 ms) for that target, and engine
  `GetForegroundWindowEx` resolving the exact target. About 4.5 ms after
  `Activate` returned true, Win32 `GetForegroundWindow()` was HWND `0` with no
  window. `UnInit` was clean, the probe/watchdog exited 3, and the workload
  submitted 593 presents at 60.0075 FPS over the 9.89 s baseline segment. This is
  not evidence of an engine-owned output window; the engine-output policy cannot
  repair a null foreground.
- Probe changes: [FocusSettlement.cs](../../experiments/native-fg-probe/FocusSettlement.cs)
  is a pure per-sample classifier; [Program.cs](../../experiments/native-fg-probe/Program.cs)
  owns the clock and journal. After the initial `Activate` returns true and the
  matching active callback is observed, settlement samples every 15 ms for at most
  250 ms and continues only while Win32 foreground is null, the target is a window
  owned by the expected PID, the callback is active/error-free for it, and the
  engine resolves the exact target. Any actual foreground is evaluated by the
  unchanged `FocusGuard`; a null foreground at the deadline aborts with
  `settlement-timeout`. Unrelated apps, target-PID siblings, the console,
  engine-output under strict, engine disagreement/query failure, target
  closure/ownership changes, callback errors/non-active states, cancellation and
  watchdog termination abort immediately. Settlement never submits settings, runs
  once per initial activation and never during an ordinary active phase. Restart is
  a separate control and does not reuse the grace. `focus_settlement_begin` and
  `focus_settlement` records log every transition/terminal outcome with
  elapsed/activation-age milliseconds and the same identity facts as `focus`.
- Docs: [WIN001_TOOLKIT](../reference/WIN001_TOOLKIT.md#win-001-c4-post-activation-focus-settlement-2026-12-04),
  [D-041](../reference/DECISIONS.md#post-activation-focus-settlement-2026-12-04),
  probe README, package RUNBOOK/START-HERE/QUICK-START troubleshooting, PROJECT_STATE,
  VALIDATION and INDEX. Package docs warn that `settlement-timeout`/null foreground
  must not be retried with `-FocusPolicy engine-output`.
- Build-host checks (macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`,
  not a reproduction of SDK 10.0.404/runtime 10.0.15): `99` probe checks (`22` new
  settlement cases), `102` workload, `153` telemetry, `1396` delivery, `4563`
  policy, `43` combined, `37/37` launcher on PowerShell 7.7.0, 17 scripts parsed
  with no errors, `9` `test_analyze.py` and `6` present-summary Python cases,
  frontend/probe/checks builds with 0 errors, and the probe's Windows x64 publish.
  The frontend and all unchanged tools were not modified. These are managed
  checks, not Windows settlement evidence.
- Packages built from clean worktree package-source commit `f2a2d72` on
  `development` (working tree clean, `dirty: false`). Complete package:
  `274` files, 79.9 MiB, 13 self-contained tools plus `createdump.exe`, ZIP
  `36,955,102` bytes, SHA-256
  `631f643c7b94ea5937db7f2073368df1732c59c6122a418ddd2e482adc185e89`.
  Incremental update against the exact C3 package `0dac301` (base ZIP SHA-256
  `147671f206b12607561595a7d3995216b3cf4ce6dba182df32dc67f9f4a5ac36`): `11`
  included files plus update metadata, 14 ZIP entries, `271,141` bytes, SHA-256
  `5c0fe1c2cca7c453d773d25efb8995718d0f7874eff41024aefa03a8a8de6394`, no
  `results/` paths. Eleven tools were reused byte-for-byte from the C3 package;
  `native-fg-probe` and `native-fg-probe-checks` were republished from
  `f2a2d72`. Extracting the update over a copy of the C3 base reproduced every
  one of the 274 complete-package hashes (0 differences); no `Lossless.dll`,
  PDB, user or SUO file is packaged; all 14 executables are PE32+ x86-64. Staged
  in the shared builds directory as `win001-toolkit-f2a2d72.zip` and
  `win001-toolkit-update-f2a2d72.zip`; the staging copies were verified
  byte-identical by SHA-256 and no existing file was overwritten.
- Limitations: C4 has not executed on Windows. Settlement is diagnostic: a timeout
  proves only that Win32 foreground did not return within 250 ms, not capture loss
  or engine failure; a settled run does not prove the foreground stays valid for
  the schedule. Native settings adoption, capture continuity, GPU cost and input
  latency remain unverified.
- Next action: apply the update/complete package, run the graphics gate and the
  strict WGC (then DXGI) baseline, review `focus` and `focus_settlement` records,
  and keep failures as negative evidence. Do not retry a null/settlement timeout
  with `-FocusPolicy engine-output`; settings-change trials remain gated per
  capture API, engine hash and policy.

## WIN-001-C5 telemetry marker file sharing correction: 2026-12-04

- Owner: Copilot SDK agent. Starting commit: `3e273c1` on `development`.
  Implementation/package-source commit:
  `c08e3cd92668ab9782d5d3d3117b369fc9ed3d7a`. No `main` promotion, no production
  actuation, no force-push.
- Scope: fix the Windows sharing violation that stopped telemetry/policy analysis
  while the workload still held its marker file open; handle incomplete trailing
  records; preserve fail-closed marker/eligibility semantics; add portable
  regression checks; refresh docs and packages. No telemetry policy, threshold,
  eligibility, native focus/settlement, ABI or capture change.
- Observed Windows state (C3 package `0dac301`, ignored operator staging area):
  two staged C3 20 ms telemetry baselines passed, giving three passing 20 ms
  baselines with the earlier C2 run; automatic-only remains unresolved. An
  operator-run official engine reference reported 60 native / 120 output FPS,
  26,501 foreground samples with zero nulls, and output-window creation and
  destruction; it did not independently measure displayed frames or input
  latency. All 15 completed telemetry-matrix jobs (flush 10/20/50/100 ms at
  64 KiB and 20 ms at 4 KiB, three repetitions) exited `2` in analysis while
  collection succeeded (the inspected run had `908` healthy rows and `803` valid
  confirmed rows). The interrupted remainder is not passing evidence.
- Root cause: `telemetry-latency` and `policy-observer` used `File.ReadAllLines`
  (read-only share mode) for the workload's live `steps.csv`, which the workload
  keeps open with `FileShare.Read`; Windows rejected the read as in use. Each
  consumer also re-read its own CSV while its writer handle was open. The launchers
  stop the workload only after the consumer exits, so documented ordering could not
  help.
- Correction: [StepMarkerFile.cs](../../experiments/shared/StepMarkerFile.cs) is a
  shared reader compiled into both consumers. It opens with `FileShare.ReadWrite`,
  parses only newline-terminated records, reports and ignores one partially written
  trailing record, and keeps header/1..4096/field/direction/finite-threshold/
  consumer-QPC-bounds/ascending validation. [EvidenceLines.cs](../../experiments/shared/EvidenceLines.cs)
  provides shared read access for each consumer's own flushed CSV. The workload
  already flushes each marker immediately. Eligibility and output schemas are
  unchanged.
- Checks (macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`, not a
  reproduction of SDK 10.0.404/runtime 10.0.15): `37` new marker/reader checks
  (complete/CRLF/BOM, missing/empty/header-only, malformed field/direction/
  threshold/QPC/order, both consumer bounds, 1 MiB/4096 limits, and concurrent
  writer/reader with a partial append), `153` telemetry, `1396` delivery, `4563`
  policy, `43` combined, `102` workload, `99` probe, `37/37` launcher on PowerShell
  7.7.0, 17 scripts parsed, `9` `test_analyze.py` and `6` present-summary Python
  cases. Builds: frontend, probe, telemetry-latency, policy-observer, checks
  projects and Windows x64 publish. PSScriptAnalyzer was not installed on the host;
  the two launcher-list edits were not analyzer-checked.
- Packaging: `step-marker-checks` is added to the packaged tools, the environment
  verifier and the required managed-check set, so the operator can run the
  simultaneous writer/reader regression on Windows directly.
- Evidence access: the ignored `artifacts/win001-evidence/0dac301` staging area was
  readable. `reference-summary.json` reported the 60/120 operator observation,
  26,501 samples, zero nulls and 284.7 s duration; the telemetry matrix result
  files and telemetry stderr were inspected. No raw evidence, hostnames, private
  paths, HWND/PID values or engine paths are committed.
- Packages: built from clean worktree package-source commit `c08e3cd` on
  `development` (`dirty: false`). All 14 tools were republished from this commit.
  Complete package: `278` files, 80.1 MiB, ZIP `37,040,463` bytes, SHA-256
  `4a4a847428aaf3dada6411be9b81348ae1ecfaf6667815a136a8e8c282b6c61d`.
  Incremental update against exact C4 base `f2a2d72`: `38` changed files plus
  metadata (`40` included files, 43 ZIP entries), `1,360,385` bytes, SHA-256
  `5f6740e7500308f4e7feda5f491d75775b5a1e184173e5d8560290f8e7e96f71`, no
  `results/` paths. Extracting the update over a copy of the C4 base reproduced
  all 278 complete-package hashes (0 differences); all 15 executables are PE32+
  x86-64; no `Lossless.dll` or PDB is packaged. Staged in the shared builds
  directory as `win001-toolkit-c08e3cd.zip` and
  `win001-toolkit-update-c08e3cd.zip`; staged copies were SHA-256 verified and no
  existing archive was overwritten.
- Limitations: macOS does not enforce Windows share modes, so the concurrent case
  validates snapshot/partial handling only. C5 has not run on Windows. A Windows
  rerun must produce exit `0` plus the analysis artifacts; automatic-only remains
  unresolved and is not repaired by C5.
- Next action: apply the C5 update/complete package on Windows, run the graphics
  gate, rerun the telemetry and policy matrices, and keep failures as negative
  evidence. Native adoption/capture/latency and Q-024 remain unverified.

## WIN-001-C6 native capability launcher journal correction: 2026-12-04

- Owner: Copilot SDK agent. Starting commit: `b52e318` on `development`.
  Implementation/package-source commit:
  `d914cca74199521ad7ce1b9bfab11489d24e3243`. No `main` promotion, no production
  actuation, no force-push.
- Scope: fix the native capability launcher's probe-journal analysis and gate
  validation: real JSONL schema mapping, terminal `session_end`/`journal_end`
  semantics, fail-closed malformed/truncated/duplicated/dropped/inconsistent
  evidence, PowerShell 5.1-safe collection, per-trial evidence retention, non-zero
  exit on error or zero executed trials, sanitized regression fixtures and package
  refresh. No probe, `FocusGuard`/`FocusSettlement`, policy, telemetry, ABI,
  capture API or production code change.
- Observed Windows state (C4 package `f2a2d72`, ignored operator evidence staging
  area): strict WGC baseline `20261204-012156` recorded a null Win32 foreground at
  3.4 ms, a verified probe-owned `LosslessScaling` foreground at 19.9 ms and failed
  strict closed; the opt-in engine-output baseline `20261204-012513` passed the
  probe/watchdog gate (30 s, `2699` workload presents, ~60.002 FPS, clean shutdown)
  with no independent output/content proof. Capability run
  `20261204-012751` failed pre-activation because an operator Windows menu took the
  foreground (not an acquisition bug); the repeat `20261204-013048` produced a
  healthy journal: exit 0, watchdog 0, two identical `ApplySettings` returns at
  0.0048 ms and 0.0128 ms, active callback then `off` on clean shutdown, and
  `journal_end` `droppedRecords` 0. Both launcher runs aborted after the probe had
  exited; the operator saw a missing-property error and then a collection error.
- Root causes (source and JSONL schema, verified against the ignored journals): the
  engine version was read from `data.version.FileVersion`, but the session record
  carries `data.FileVersion`, so `Set-StrictMode -Version 2.0` terminated with a
  missing-property error (reproduced deterministically on PowerShell 7.7.0);
  `Completed` compared the last record with `session_end`, although a healthy
  journal ends with the flat `journal_end` record (`{kind, droppedRecords}`, no
  envelope), so no clean run could pass; and the remaining records flowed through a
  generic `List[object]` piped into `Where-Object`/`Group-Object` and rebuilt with
  `@(...)`, the only collection path in the launcher that differed from the
  Windows-verified helpers. The exact Windows PowerShell 5.1 exception text was not
  reproduced on the build host (no 5.1 instance was run); the collection rewrite
  removes the path and the reader can no longer abort the launcher.
- Correction: `Get-ProbeJournalStats` is now total and never throws. Missing files,
  unparsable lines, missing/duplicated `session`, `session_end` or `journal_end`,
  records after `journal_end`, `droppedRecords > 0`, non-zero
  `session_end.exitCode`, false `uninitReturned`, `failure`/`cleanup_failure`/
  `cancelled` records, callback errors, call exceptions and calls without `call_end`
  become `Problems` with `Completed` false; `Truncated` is separate. The session
  engine SHA-256, trial, focus policy, source HWND and source PID are cross-checked
  against the launcher's resolved engine and workload. `Get-WatchdogStats` validates
  the sidecar structure (single start/exit, exit last, exit code present) and the
  launcher requires probe/watchdog exit agreement. `Test-NativeCapabilities.ps1`
  records a per-trial result even when the probe call or analysis throws, writes a
  session summary even when the baseline gate or workload startup fails, validates
  the recorded gate's `ok`/`capture`/engine hash/focus policy/absolute 24 h
  freshness, exits `2` for usage errors (no trials, `-Repeat` below 1) and non-zero
  for a failed session or zero executed trials. `Test-NativeBaseline.ps1` uses the
  same watchdog/journal validation, so the settings-change gate also requires a
  well-formed terminal journal, no dropped or failure records and matching exits.
- Regression fixtures: `tools/win001/fixtures/journal/` holds sanitized fixtures
  derived from the real probe schema with synthetic engine/probe hashes, HWND, PIDs
  and class names (no host paths or operator identifiers): well-formed success,
  pre-activation failure, truncation without `journal_end`, truncation with a
  partially written trailing record, dropped records, duplicated `session_end`, an
  unterminated call, a malformed line, an empty journal, a minimal journal with
  empty callback/call/phase collections, and watchdog sidecars (complete, truncated,
  duplicated exit). `Test-JournalReader.ps1`/`JournalReaderChecks.ps1` run `93`
  checks including expectation mismatches; `Test-Environment.ps1` runs them and
  writes `journal-reader-checks.json`. `package.py` ships `fixtures/` in both the
  complete and the correction ZIP.
- Checks (macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`, not a
  reproduction of SDK 10.0.404/runtime 10.0.15): `99` probe, `102` workload, `37`
  marker/reader, `153` telemetry, `1396` delivery, `4563` policy, `43` combined,
  `93` journal/watchdog, `37/37` launcher on PowerShell 7.7.0, `19` scripts parsed,
  `9` `test_analyze.py` and `6` present-summary Python cases. Builds: frontend,
  probe, native probe and all 14 Windows x64 publishes. PSScriptAnalyzer was not
  installed, so no 5.1 profile analysis was run. A temporary macOS stub harness
  exercised the launcher control flow: well-formed journal with probe/watchdog exit
  0 passes; failure, truncation, engine mismatch, dropped records, truncated
  watchdog and exit disagreement fail with per-trial evidence retained; matching
  gate reuse works and a capture mismatch, `ok: false` or 30 h-old gate forces a
  live baseline and a non-zero result; zero trials and `-Repeat 0` exit `2`. Control
  flow only, not native execution.
- Evidence access: the ignored `artifacts/win001-evidence/f2a2d72` staging area was
  readable. The real journal schema (`kind`/`qpc`/`utc`/`managedThread`/
  `nativeThread`/`data`, `session_end` carrying `data.FileVersion`, flat
  `journal_end`) came from `20261204-013048` and `20261204-012751`, and the two
  baselines plus their watchdog sidecars were inspected. No raw evidence,
  hostnames, private paths, HWND/PID values, engine paths or operator identifiers
  are committed.
- Packages: built from a detached, clean worktree at `d914cca` (`dirty: false`, no
  untracked workspace files); all 14 tools republished from this commit. Complete
  package: `293` files, 80.2 MiB, ZIP `37,067,650` bytes, SHA-256
  `ba0d89d9b580a181886805ac88c291083d24f81080f2592ca0e70e60c7daf2bc`.
  Incremental update against exact C5 base `c08e3cd`: `55` included files,
  `1,402,140` bytes, SHA-256
  `561a7e41838d78b95db86394119595aa646525eed77b9c26e2a05b37bcddb658`, no
  `results/` paths. All `293` manifest hashes verify; extracting the update over a
  copy of the C5 base reproduced every complete-package hash (0 missing, 0
  differences); no `Lossless.dll` or PDB is packaged; the packaged
  `Test-JournalReader.ps1` passes `93/93` from the package layout. Staged in the
  shared builds directory as `win001-toolkit-d914cca.zip` and
  `win001-toolkit-update-d914cca.zip` after a SHA-256 check of the staged copies;
  no existing archive was overwritten.
- Build-host note: `dotnet publish` from a worktree under `/tmp` silently dropped
  `ProjectReference` items (restore dependency groups came back empty) because
  `/tmp` is a symlink to `/private/tmp`, so `telemetry-latency` failed to resolve
  `OpenLs.Telemetry`. Build from a path without symlinked parents. Not a source
  defect and not changed in the repository.
- Limitations: the corrected analysis and gate have not executed on Windows.
  Windows PowerShell 5.1 method binding, share-mode behavior, every native result,
  adoption/content/capture continuity and Q-024 remain pending. Fixtures prove
  parsing and fail-closed policy only.
- Next action: apply the C6 update over the C5 installation (or use the complete
  package), run `Test-Environment.ps1` (now including the journal-reader checks) and
  the graphics gate, then the strict WGC/DXGI baselines and the capability matrix.
  A passing trial requires a well-formed journal, no dropped/failure records and
  matching probe/watchdog exits; a completed schedule is not adoption evidence.

## WIN-001-C6 follow-up/C7/C8 consolidated integration: 2026-12-04

- Owner: Copilot SDK agent. Start `bb5b4e2`; package base/verified binaries
  `d914cca`. Branch `development`; no promotion and no new branch. All previous
  agents were idle.
- Implementation commits: `d4e50a9` (C6 baseline watchdog path + launcher AST
  regression), `57e678c` (C7 telemetry matrix reporting), `598f3b9` (C8 overhead
  liveness/summary validation). Documentation commit follows separately.
- C6 follow-up: `Test-NativeBaseline.ps1` now initializes
  `$watchdogPath = $probeOutput + '.watchdog.jsonl'` before `Get-WatchdogStats`.
  The launcher suite adds a static AST check that both native launchers assign the
  variable passed to `Get-WatchdogStats`; `46/46` checks pass on PowerShell 7.7.0.
  Coordinator Windows PowerShell 5.1 local runs at `d914cca` with the fix:
  strict WGC baseline `20261204-022703-native-baseline-wgc-r1` (`ok=true`, probe 0,
  watchdog 0, complete journal), noop capability `20261204-022748-native-capabilities-wgc`
  and target capability `20261204-022920-native-capabilities-wgc` (one executed
  trial, zero failures each). Passing schedules do not verify adoption/content.
- C7: applied the reviewed patch and destination map (new
  `TelemetryMatrixReporting.ps1`, `TelemetryMatrixReportingChecks.ps1`,
  `Test-TelemetryMatrixReporting.ps1`, `fixtures/telemetry-matrix/`, and the
  `Test-TelemetryLatency.ps1` replacement). Flush and buffer groups are independent;
  collection exceptions and missing/unparsable/invalid responses stay in every
  denominator and fail closed (coordinator-approved D-043); eligibility,
  measurement and unobserved counts are preserved; medians/percentiles follow
  20/100/1000 samples; reporting failure writes an artifact and exits 1. Checks:
  `126/126`, `19/19` stubbed end-to-end, six mutants detected. No Windows
  PowerShell 5.1 or real Windows matrix run has occurred.
- C8: applied the reviewed `Test-Overhead.ps1` patch plus `OverheadSupport.ps1` and
  `Test-OverheadChecks.ps1` (D-044). Duration is bounded and covers setup, baseline,
  collectors and margin; the target must stay alive at settling and around each
  collector; collector exit code, summary readability, finite/in-range values and
  integer byte counts covering the requested duration are required; failures write
  `status: failed` and exit 1. `17/17` checks pass on macOS and the coordinator's
  Windows PowerShell 5.1. The reported physical 45 s + 45 s run exited 0: workload
  `15.093 s`/`15.32%` of one core, telemetry `45.003 s`/`16.28%`/`46.5 MiB`,
  observer `45.019 s`/`1.08%`/`39.8 MiB`. Diagnostic only, not a production budget.
- Build-host checks (macOS ARM64, SDK 11.0.100 with `DOTNET_ROLL_FORWARD=Major`):
  `openls` 0 warnings/0 errors; `probe` one pre-existing CS8632 warning; `99`
  probe, `102` workload, `37` marker, `1396` delivery, `4563` policy, `43` combined;
  `93` journal, `46/46` launcher, `126/126` reporting, `17/17` overhead, `24`
  scripts parsed; `9` `test_analyze.py` and `6` present-summary cases. No
  PSScriptAnalyzer profile analysis was run.
- Evidence (ignored, not tracked): `artifacts/win001-evidence/d914cca-watchdog-local`
  and `artifacts/win001-evidence/d914cca-c8-local`, copied from
  `/Volumes/Main-Data/OpenLS/results/`.
- Packages: built from a detached clean worktree at `598f3b9`
  (`workingTreeDirty: false`), reusing the `d914cca` binaries
  (`publishPerformed: false`). Complete: `301` files, 80.3 MiB, ZIP `37,091,409`
  bytes, SHA-256
  `49c033d9943f22fb1b271a06a65f9b42038efcc1ba474043d0b4bf66660f6b82`. Update
  against exact base `d914cca`: `19` changed files, `89,370` bytes, SHA-256
  `2f4af77b961cf35405c5c9834b51b7605c8170278d2d64e3893eda112ea6eba6`, no
  `results/` paths. All `301` manifest hashes verify; overlaying the update on a
  copy of the base reproduces every complete-package hash (0 differences); no
  `Lossless.dll` or PDB is packaged. Staged without overwrite as
  `win001-toolkit-598f3b9.zip` and `win001-toolkit-update-598f3b9.zip` in
  `/Volumes/Main-Data/OpenLS/builds`.
- Blockers/limitations: C7 Windows PowerShell 5.1 execution and the real Windows
  matrix are pending; C6 native settings adoption/content and capture continuity
  remain unverified; C8 values are not production overhead. The coordinator was
  running the multiplier on Windows during this integration, so no native
  actuation or production integration was performed.
- Next action: apply the `598f3b9` update over `d914cca`, run
  `Test-Environment.ps1`, the C7 checks and a real matrix under Windows PowerShell
  5.1, then the strict WGC/DXGI baseline/capability matrix. Reconcile the C7
  reporting output against the C5 evidence before accepting defaults.

## WIN-001-C10 diagnostic restart focus observation (2026-12-04)

Delivery owner: Copilot SDK agent, exclusive tracked writer until package
publication; ownership released after delivery. Starting commit
`cbfd05ac16f8bd1af2d7cb29a8c9403355a8424a` on `development`.

- Implementation/package-source commit:
  `48a19138e6608f7a30c62cb9b140adb2b43169b8`.
- Package delivery-record commit:
  `93849e30f851f9dfede316aaeaa345f9d5ec649d`, pushed to and verified on
  `origin/development`; no promotion.
- Checks: 201 deterministic probe checks, 170 journal-reader checks, 46 launcher
  checks, 9 analyzer tests; `openls`, `probe` and `native-fg-probe` Release builds
  passed. The probe build retains one pre-existing CS8632 warning. No native calls
  ran in deterministic checks.
- Complete toolkit: 316 manifest-listed files, 37,161,842 bytes, SHA-256
  `e8d40e612e2714771d8d08ec55fea7dec5f4cd87473a9a9c516f46d6d6257661`.
- Exact-`27d186d` update: 15 payload files, 329,245 bytes, SHA-256
  `60b13e98cc9be6ea9a155e11e2755cc3371863f54a1c028818ee373b2e0b1e4c`;
  applying the overlay reproduced all 316 manifest hashes with zero mismatches.
  Staged package paths, provenance and validation conditions are recorded in the
  [C10 toolkit delivery record](../reference/WIN001_TOOLKIT.md#win-001-c10-diagnostic-restart-focus-observation-2026-12-04).
- Limitations: no Windows command, native actuation or runtime validation was
  performed. A clean republish stopped at unchanged `telemetry-latency` with
  CS0234 (`OpenLs.Telemetry` missing); the established reuse-and-republish path
  produced the verified package. The initial partial directory
  `win001-toolkit-c10-48a1913/` on the shared mount could not be replaced because
  `package.py --force` returned `OSError [Errno 16] Resource busy: 'scripts'`;
  it was left untouched. The completed package is staged at fresh `-r2` paths.
- Next owner/action: Windows operator to apply the C10 update over the exact
  `27d186d` package and run the separately authorized Windows runtime gate.
  Package delivery does not establish native focus, settings adoption, or capture
  continuity. Telemetry matrix and PresentMon follow-up are recorded separately
  in the toolkit record and are not C10 evidence.

## PHASE4-S2 shadow-only S1/S2 integration: 2026-12-04

- Owner: Copilot SDK agent, sole tracked writer. Starting branch/head:
  `development` at `3bb243195c455cae6f480dead4e155e5966ee31e`.
- Prepared patch base: `cbfd05ac16f8bd1af2d7cb29a8c9403355a8424a`;
  patch SHA-256
  `8c97e2f705b798b151007ac1cea2463efa2d6d6fb95065f12cbc762a528ca23b`.
  `git apply --check` passed against the fetched `development` head before
  applying. Implementation commit: `4a920f7827f9d87473e2b7fa9f62c764d1107624`.
- Scope: add S1 portable controller contracts/tests and the independent S2
  `ShadowPolicyController` / `ShadowPolicyHost`. The host does not instantiate
  the S1 `FrameGenController`, dispatcher, actuator or pre-activation path.
  No S3-S5, active mode, native submission, profile application or capture
  lifecycle operation was added to shadow. `--fg-shadow` is additive;
  `AutoFrameGen` remains enabled by default. Controlled shadow observations use
  `--no-auto-fg --fg-shadow`; the manual hotkey is unchanged and remains capable
  of native calls.
- Callback safety: the host checks session epoch, target generation and HWND,
  rejects future/error observations, cancels in-flight evaluation on boundary,
  serializes evaluation and throttles changed decision lines. The callback
  provides no originating PID, timestamp or session token. Receipt-time tagging
  cannot distinguish delayed pre-boundary callbacks or same-HWND process reuse;
  logs explicitly disclose this and remain non-authoritative.
- Checks on macOS ARM64, .NET SDK 11.0.100: `250` deterministic controller
  checks; `4563` policy; `43` combined telemetry/policy; `153` telemetry;
  `1396` delivery checks. Clean Windows-target application build completed with
  zero warnings/errors. A clean archive of the implementation commit was restored
  and published for `win-x64` (`net10.0-windows`, framework-dependent), also with
  zero warnings/errors. `git diff --check` passed.
- Package: `OpenLS/builds/phase4-s2-shadow-4a920f7/` and
  `OpenLS/builds/phase4-s2-shadow-4a920f7.zip`; 11 files including the app, MIT
  license, README, provenance and manifest. No engine DLL or PDBs. ZIP SHA-256
  `fa90801413a48c676f3b7d851e6f7fae9c3c0a37634367fe6c3af30b5079344b`;
  manifest SHA-256
  `569d5abb28390173d386b9be29704b592e14eeed2d64b5fee5840b280fb595a9`.
- Limits: no Windows execution, native engine load/actuation, ETW runtime
  validation, settings adoption or capture-continuity claim. This did not modify
  the unrelated C10 `telemetry-latency` issue; only `openls` was built/published.
  The pre-existing untracked `openls.code-workspace` was preserved.
- Published delivery record: `f84e809c7b6024fb4d76cd595f19bba0a810229d`, pushed
  to `origin/development`; no promotion.
- Tracked ownership released after delivery. No active-control/S3-S5 work is
  authorized by this task; future work requires separate authorization and
  native identity/capability evidence.
- Next owner/action: no active implementation owner. Windows/runtime validation
  remains an operator gate under separate authorization.

## README-001 front-page differentiation and vibe-coded identity: 2026-12-04

- Owner: Copilot SDK agent, sole tracked writer. Starting branch/head:
  `development` at `a6d1c78`. The isolated packaging agent's ignored artifacts and
  the pre-existing untracked `openls.code-workspace` were preserved.
- Scope: documentation only on both permanent branches. `README.md` was rewritten
  on `development` (commit `8c09271`) and on the stable `main` line (commit
  `0ab1538`, `be23501..0ab1538`, `README.md` only). `AGENTS.md` gained the
  permanent philosophy rule on `development`. No source, controller, telemetry,
  policy, capture, manifest or native behavior changed; nothing was promoted, no
  branches were merged, and `upstream` received no write.
- Content: both front pages now state the latency-first objective and the second
  project objective, an experiment in fully AI-driven development; credit
  `Jossec101/openls` and preserve MIT; require a separately purchased Lossless
  Scaling install; explain why responsiveness matters more than maximum output
  FPS; list maximum effective multiplier, native-FPS floor and bypass, hysteresis,
  rolling averaging and capture-preserving switching as objectives rather than
  shipped control; separate the inherited `AutoFrameGen` selector from the
  development-only, observe-only `--fg-shadow`; label telemetry validation as
  deterministic/simulated with no Windows acceptance run; state that
  self-contained deployment is pending with no guessed download links; and keep
  the existing installation, options, capture, ABI and troubleshooting detail.
  A permanent "Development philosophy: 100% vibe-coded" section states that the
  maintainer directs vision, requirements, priorities, testing and engineering
  decisions while AI agents implement, architect, debug, document and review; it
  applies to this fork only, makes no reliability claim, and rules out a return to
  manual development as an eventual goal.
- Checks: relative-link, anchor and trailing-whitespace validation scripted for
  both READMEs; `git diff --check`; staged-diff scope review. Documentation-only,
  so no build, probe or engine run was performed, and no Windows runtime,
  latency, adoption or output-validation claim is made. Branch protection did not
  block the authorized `main` push.
- Published: `db10d6c` (task claim) and `8c09271` on `origin/development`;
  `0ab1538` on `origin/main`. Remote diff for `main` re-verified as `README.md`
  only, and the published README blob matched the authored worktree blob
  (SHA-256 `038e396bd4d331c8f1220924ce0883b7fa954e5d45a86d8b6f5356ed2cc394d0`).
- Limits: `main`'s `AGENTS.md` was intentionally left unchanged because the main
  authorization covered `README.md` only; future work starts from `development`,
  where the philosophy rule is recorded. This task added no Windows validation and
  no release artifact.
- Next owner/action: none; documentation-only. A later authorized task may mirror
  the philosophy rule into `main`'s `AGENTS.md` if that line needs it directly.
- Follow-up (same day, user-authorized): `8be7bed` adds the same permanent
  "Development philosophy — 100% vibe-coded" section to `main`'s `AGENTS.md`
  (`0ab1538..8be7bed`, `AGENTS.md` only, no code). This supersedes the earlier
  limitation note; both permanent branches now record the rule. The published
  blob matched the authored worktree blob (SHA-256
  `b8e77e8810cb53d6879a7ef1229adadbb1578a06f2b5ba8f97dc4907fb8b0f25`).

## First-fault diagnostic qualification and engine-free startup evidence (2026-12-05/06)

- **Owner:** isolated Copilot SDK qualification task; coordinator/operator ran the
  Windows stages. No tracked source change was made by this record.
- **Package:** `phase4-s2-first-fault-harness-9880fe6-r3`, combining the reviewed
  `9880fe6` application with the byte-preserved `f9ad474` harness. Payload
  manifest `571/571` (SHA-256
  `781b563aecec636aadc856d40adb6b60efeab710f5cddfe686e5af0fe3282d4e`); release
  ZIP SHA-256
  `77119b05d36e70877222f0d6055f8b4ad26a82bc082f87c4eed6f89e02738c34`; app archive
  `e0e518d7c5cbc89649a1cd51bb0b570014e1491461da421f3cbcc7a4a4fb0e73`.
- **Deterministic checks:** build host `42/42`
  (`Test-ShadowHarness.ps1`), `71/71` (`Test-ShadowHarnessRobustness.ps1`) and
  `124/124` (`Test-ShadowDiagnostic.ps1`). Reported Windows PowerShell 5.1 run at
  `053049`: the same `42 + 71 + 124` suites, exit `0`. Reported, not rerun here.
- **Physical pair:** stable-45 Disabled/Enabled diagnostic pair is `0/2`
  acceptance; pair comparability `1/1`; 23 files preserved under shared results
  `phase4-s2-first-fault-9880fe6-r3`. The shared volume is unavailable on the
  current build host, so the raw directory cannot be reopened here.
- **Enabled first fault:** epoch `0`, request generation `0`, window `0`, no bound
  target; `EventsLost=8`, `LogBuffersLost=0`, `RealTimeBuffersLost=0`, queue drops
  `0`. First reservation QPC `1066914729690`; a later observed callback QPC is
  `1066919952932` (~`522 ms` later). A fault reserved before the callback is not
  proof of the root cause; the lost event is not identified.
- **Engine-free startup observation:** preserved
  `preactivation-stable45-20261205T044615` exited `4` after a `30.6742 ms`
  post-`Start` window; the first `ControlTrace(QUERY)` already reported
  `EventsLost=32`, buffers/queue/flush/diagnostic/late at `0`, `7` buffers written,
  effective `64 KiB`/minimum/allocated `24`/maximum `64`, CPU `152.8%` of one core.
  The same production order produced `21/21` zero-loss matrix runs at `27d186d`,
  so a startup-order cause is not established. A bounded comparison is implemented
  under ignored `artifacts/etw-startup-experiment/` but not executed on Windows.
- **Acquisition/ABI handoff:** the source-level DXGI/D3D11 ABI blocker is resolved
  from official headers plus an MSVC-ABI layout derivation; `80` deterministic
  checks, `196`-file self-contained publish, `238`-file package manifest, `239`
  archive entries, `5/5` CPU parity. The earlier handoff records `95` checks, `215`
  payload hashes and the acquisition prototype's `34/34` managed checks. Capture
  is absent; no Windows native run; physical calibration and rate eligibility are
  false. A prior pin discrepancy was a transcription error, not corruption.
- **Capability manifest v2 review:** accepted as design validation with four
  corrections and twelve gates; `118/118` hashes, `838` cases, `25/25` mutants,
  `47` C# vectors; production authority closed; not integrated.
- **Preactivation review:** five defects and two boundary observations; `295` +
  `49` = `348` corrected assertions; rebased observer-only package at
  `9880fe6`/`7bfb42a`; no production edit, no Windows acceptance run.
- **Limitations:** deterministic suites and reported Windows runs are not a
  physical shadow-policy pass, adoption, capture continuity, output FPS or input
  latency. The ETW loss cause is inferred, not established.

## Documentation consolidation (2026-12-06)

- **Owner:** Copilot SDK agent, sole tracked documentation writer, `development`
  from `363c73a`. No `main` edit, no source/native/Windows/security/display change.
- **Scope:** consolidated stale and duplicate current status into one
  [PROJECT_STATE](../PROJECT_STATE.md); moved superseded detail verbatim to
  [STATE_DETAIL_2026-12-05](./STATE_DETAIL_2026-12-05.md) and
  [TASK_BOARD_2026-12-05](./TASK_BOARD_2026-12-05.md); shortened Tier 0 onboarding;
  reconciled ROADMAP status pointers and README checkbox semantics; recorded the
  2026-12-05/06 results above; corrected stale `main`/`development` head references
  (`origin/main` `eadbc7c`, `origin/development` `363c73a`, local `main` one docs
  commit behind).
- **Checks:** relative link and heading-anchor validation, trailing-whitespace and
  `git diff --check`, staged-scope review. Docs-only, so no build, probe or engine
  run. Shared-drive raw evidence was not reopened and nothing was deleted.
- **Published:** `0d52dd9` on `origin/development` (from `363c73a`); no `main`
  edit and no source/native/Windows/security/display change.
- **Limits:** the second isolated reviewer's findings are pending; the Windows
  physical gate and the ETW loss cause remain open; internal packages are not
  public releases.
