# Project objectives and development workflow

These instructions apply throughout the repository. Direct user instructions
control the current task scope. Read the shared documents before implementing or
changing architectural behavior.

## Objective

Develop openls in [lafiean/openls](https://github.com/lafiean/openls), preserving
the original project's attribution and license. The first feature is
latency-aware adaptive frame generation. Prioritize input responsiveness, native
frame pacing, stable capture, and reliable user control over increased output FPS.

The feature objective includes a configurable maximum effective multiplier,
minimum native-FPS threshold, automatic FG bypass, configurable hysteresis,
rolling FPS averaging, and capture-preserving runtime switching. Native
capabilities must be verified; listing an objective does not establish support.

The initial documentation delivery does not authorize production implementation.
Begin production changes only in a subsequent task that authorizes them.

## Required reading and documentation

- [ARCHITECTURE.md](./docs/ARCHITECTURE.md): existing design, evidence, source map,
  constraints, and known defects.
- [ROADMAP.md](./docs/ROADMAP.md): phases, dependencies, acceptance criteria.
- [DECISIONS.md](./docs/DECISIONS.md): accepted directions and unresolved questions.
- [PROGRESS.md](./docs/PROGRESS.md): completed work, validation, blockers, handoffs.
- [README.md](./README.md): current user-facing behavior and existing commands.

Update architecture when design changes. Record significant choices and resolved
unknowns in decisions. Update roadmap status and progress with implementation
work. Change user documentation/help when shipped behavior changes. Use relative
links inside repository Markdown; keep documentation portable between clones.

Distinguish source-verified behavior, repository-reported historical observations,
runtime-verified behavior, and proposals. Record the engine version/hash and test
conditions for native findings. Never mark a feature or test complete without
supporting evidence. Do not replace current-state analysis with planned behavior
before it exists.

## Native and control constraints

- Do not assume undocumented exports, parameter meanings, numeric ranges,
  acknowledgments, threading guarantees, or DLL functionality.
- Preserve ABI argument order, Cdecl signatures, and boolean marshaling unless
  verified contract evidence requires a change.
- Preserve the STA/OLE/message-pump native owner in
  [CoreThread.cs](./openls/CoreThread.cs). Recover thread-local native errors on
  the calling thread.
- Keep measurement, pure policy, and native application separate.
- Serialize controller state and settings application. Avoid overlapping timer
  evaluations and shared mutable profiles across threads.
- Manual stop and shutdown override automation. Invalidate pending work on target
  replacement and session changes.
- Keep FG bypass separate from capture off. Do not call a stop/start cycle seamless.
- Do not assume multiplier one equals bypass, the adaptive multiplier is a cap, or
  nonzero status confirms profile adoption.
- Validate complete settings snapshots, including finiteness, bounds, units,
  integer requirements, and relationships.
- Preserve existing behavior outside the authorized scope. Avoid unrelated
  rewrites, dependencies, capture API changes, and manifest changes.

## Measurement and testing

Native FPS and output FPS are present-rate estimates. Output FPS includes all
output presentations, not only synthetic frames. Track health, freshness,
attribution, and warmup; trace failure must not be treated as zero game FPS.
Higher output FPS is not evidence of lower input latency.

Use deterministic tests for policy, timing boundaries, configuration, and state
ordering. Use controlled Windows workloads for ETW attribution and native runtime
behavior. Validate WGC and DXGI independently. Preserve unsupported cases as
explicit limitations. Establish measured budgets for response, pacing, overhead,
and latency before claiming improvements.

[openls.csproj](./openls/openls.csproj) targets .NET 10 for Windows and x64 with
no package references. [justfile](./justfile) contains existing recipes. Typical
checks on a suitable Windows system are `dotnet build openls -c Release` and
`dotnet build probe -c Release`; use feature-specific tests as they are added.
The Win32 probe and synthetic-hotkey smoke test do not validate FG policy or
capture continuity. Record checks not run and their actual limitations.

Documentation-only work requires link/content/whitespace and staged-scope review;
it does not require launching the native engine.

## Git and shared-agent coordination

- Verify the working tree, branch, and remotes before edits or publication.
- `origin` should point to lafiean/openls; preserve Jossec101/openls as `upstream`
  when appropriate. Local remotes are not propagated by commits.
- Push this project's work to origin, not upstream. Preserve attribution and the
  existing license. Never commit tokens in remote URLs.
- Use focused branches/PRs for subsequent implementation unless the user specifies
  another delivery path. Inspect and integrate remote changes before pushing.
- Keep commits scoped; stage explicit paths and inspect the complete staged diff.
  Do not discard unrelated or another agent's work, rewrite shared history, or
  force-push to resolve divergence.
- Coordinate with the separate GitHub agent through commits and the shared docs.
  Record starting commit, task ownership, branch/PR, checks, blockers, and next
  action in progress. Avoid concurrent edits to the same files without agreement.
- A plan in a document is not completed implementation. Unmerged work is not a
  completed shared baseline.

## Repository hygiene

Never commit credentials, access tokens, private keys, authentication caches,
environment files with secrets, machine-specific secrets/paths, proprietary
DLLs, proprietary decompiled source, or raw private diagnostics. Keep the native
engine externally installed. Preserve the existing ignore rules; do not force-add
excluded binaries. Review new tracked files and the staged diff before every
commit. Use authenticated tooling without printing, copying, or persisting its
credentials. Prefer a public GitHub noreply identity when no author identity is
configured rather than adding a private email address.
