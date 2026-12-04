# Agent instructions

**Metadata** — Scope: repository-wide rules. Status: current. Load: always
(Tier 0). Related: [index](./docs/INDEX.md), [state](./docs/PROJECT_STATE.md),
[active tasks](./docs/ACTIVE_TASKS.md).

## Start here — progressive loading

Read [docs/INDEX.md](./docs/INDEX.md) (routing/ownership), then
[docs/PROJECT_STATE.md](./docs/PROJECT_STATE.md), then
[docs/ACTIVE_TASKS.md](./docs/ACTIVE_TASKS.md) (claim/update before edits). Load
**only** the Tier 1/2 documents the index names for your task, plus source, tests,
and runbooks at your base commit. Do not read the whole tree by default; load
history only for provenance. Ancillary docs never override this file,
PROJECT_STATE, ACTIVE_TASKS, or the authority assigned in the index.

## Objective

Develop openls in [lafiean/openls](https://github.com/lafiean/openls), preserving
attribution and the MIT license. First feature: latency-aware adaptive frame
generation. Prioritize input responsiveness, native pacing, stable capture, and
user control over output FPS. Include a configurable maximum effective multiplier,
minimum native-FPS threshold, automatic FG bypass, configurable hysteresis,
rolling FPS averaging, and capture-preserving runtime switching. Objectives do not
establish native support. The initial documentation delivery does not authorize
production implementation; begin production changes only under an authorizing task.

## Development philosophy — permanent

This fork is intentionally and permanently **100% vibe-coded**. The human
maintainer owns the vision, requirements, priorities, testing strategy and
engineering decisions; AI agents own implementation, architecture, debugging,
documentation and review. Never conceal, downplay or remove this identity from
user-facing documentation, never present AI-generated work as the maintainer's
handwritten code, and never propose a transition to conventional manual
development as an improvement or eventual goal. The designation applies to this
fork only: upstream attribution and the MIT license remain intact. Vibe-coded
never means unverified — keep the evidence standards below and distinguish
generated code from tested behavior.

## Non-negotiable constraints

- Preserve the STA/OLE/message-pump owner in
  [CoreThread.cs](./openls/CoreThread.cs); dispatch through it and recover
  thread-local native errors on the calling thread.
- Preserve ABI order, Cdecl signatures, and boolean marshaling unless verified
  contract evidence requires change. Do not assume undocumented exports,
  parameter meanings, ranges, acknowledgments, threading, or DLL behavior.
- Keep measurement, pure policy, and native application separate. Serialize
  controller state/settings; avoid overlapping timer work and shared mutable
  profiles across threads.
- Manual stop and shutdown override automation; invalidate pending work on target
  replacement and session changes.
- Keep FG bypass separate from capture off; never call stop/start seamless. Do not
  assume multiplier one equals bypass, the adaptive multiplier is a cap, or
  nonzero status confirms adoption.
- Validate complete settings snapshots (finiteness, bounds, units, integers,
  relationships); publish immutable snapshots atomically.
- Preserve behavior outside authorized scope; avoid unrelated rewrites,
  dependencies, capture API changes, and manifest changes.
- Phase 3 and dual-path telemetry require reconciliation before a controller uses
  provisional measurements. Provisional data may support conservative protection,
  never confirmed recovery or increased generation. Estimated caps are not
  instantaneous native guarantees.

## Evidence standards

Source-verified = code/contract at the cited commit, not native execution.
Reported managed result = committed handoff, not rerun. Simulation = deterministic
model, not Windows scheduling/ETW/GPU. Native runtime evidence requires engine
version/hash plus Windows/GPU/workload conditions. Historical report = original
README/comments or earlier handoff; preserve provenance. Proposed = needs separate
authorization and acceptance evidence.

Never mark a feature or test complete without supporting evidence. Do not replace
current-state analysis with planned behavior. macOS simulations, throughput
benchmarks, and Windows packaging do not verify Windows delivery latency, GPU
performance, settings adoption, or seamless bypass. Native/output FPS are
present-rate estimates; output FPS includes all presentations. Track health,
freshness, attribution, and warmup; trace failure is not zero game FPS. Higher
output FPS is not evidence of lower input latency.

## Workflow

1. Verify tree, branch, and credential-free remotes; fetch and inspect all remote
   branches and heads. Do not assume one branch's docs represent the project.
2. Identify base and starting commit. Review related implementations; missing code
   may exist on an unmerged branch. Do not duplicate work.
3. Declare owner, branch/PR, scope, affected files, checks, dependencies, blockers,
   and next handoff in ACTIVE_TASKS. Coordinate shared-subsystem/doc edits. An old
   handoff is not a current lock.
4. Preserve others' staged, unstaged, untracked, and committed work. Stage explicit
   paths and inspect the full diff. Never reset others' work, force-push, rewrite
   shared history, or merge unrelated branches without authorization.
5. Record starting/implementation/published commits, actual checks/results,
   limitations, blockers, and next action. Use verified remote IDs for handoffs.
6. Re-fetch before publication, inspect changed heads, and reconcile within scope.
   Unmerged code and separate passing suites do not prove a combined baseline.
7. Push to `origin` (lafiean/openls), not `upstream` (Jossec101/openls). Use focused
   branches/PRs and scoped commits; never put tokens in remote URLs.

## Checks and hygiene

[openls.csproj](./openls/openls.csproj) targets .NET 10 Windows x64 with no package
references. Use commands in [VALIDATION](./docs/subsystems/VALIDATION.md);
assertion runners use exit codes, not `dotnet test`. The Win32 probe and
synthetic-hotkey smoke test validate neither FG policy nor capture continuity.
Docs-only work needs link/content/whitespace/staged-scope review, not the native
engine. Never commit credentials, keys, auth caches, secret env files, machine
paths, proprietary DLLs/decompiled source, or raw private diagnostics. Keep the
engine external; preserve ignore rules. Review every tracked file and staged diff.
