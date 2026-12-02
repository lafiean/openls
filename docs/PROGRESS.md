# Development progress

Last updated: 2026-12-01.

Repository: [lafiean/openls](https://github.com/lafiean/openls).
Analyzed application baseline: `a382695fe853500479d8eba393653744b36f6ac2`.

## Current status

Architecture and implementation planning are complete. Phase 1 investigation is
in progress: unmodified-source builds and Windows x64 packaging passed; the
Windows/GPU capability tests remain pending. Latency-aware adaptive frame
generation and the proposed isolated probe have not been implemented. Production
application sources, project definitions, and the manifest remain unchanged.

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

Remote configuration is local Git metadata and is not transferred by committing
these documents. Each clone must configure its own origin/upstream appropriately.

## Implementation phases

| Phase | Status | Next evidence or deliverable |
|---|---|---|
| 1. Native capabilities | In progress | Build/dependency investigation complete; Windows native trials and isolated probe implementation pending |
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

Implement the smallest isolated native-settings probe proposed in
[PHASE1.md](./PHASE1.md) in a subsequent scoped task, then run it on a suitable
Windows/GPU system with a legitimately installed engine. Phase 2 measurement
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
