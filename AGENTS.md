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
Tier 3 history only for provenance or a disputed claim. Current status lives only
in PROJECT_STATE; subsystem pages own contracts, runbooks own procedures and the
archive owns evidence. Ancillary docs never override this file, PROJECT_STATE,
ACTIVE_TASKS, or the authority assigned in the index.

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
  provisional measurements. That reconciliation is implemented on the unmerged
  `integration/telemetry-controller` branch (INT-002); main still has no controller.
  Provisional data may support conservative protection, never confirmed recovery or
  increased generation. Estimated caps are not instantaneous native guarantees.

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

## Permanent branch model

The repository keeps exactly two permanent branches:

- `main` — stable, reviewed, appropriately validated releases. Changes arrive only
  through an authorized promotion.
- `development` — the consolidated active implementation and experimental
  functionality. All integrated phase, integration, testing and documentation work
  lives here.

Rules:

1. `development` is the default base for new implementation tasks. Branch from
   its current head, not from a historical feature branch.
2. A single agent may work directly on `development` when no conflicting task is
   active. Claim the task in [ACTIVE_TASKS](./docs/ACTIVE_TASKS.md) first.
3. Concurrent agents use temporary `feature/*` or `fix/*` branches in separate
   worktrees. Never share a working tree between simultaneous editors.
4. Completed tasks undergo independent review before integration into
   `development`.
5. Delete temporary branches after successful integration and ancestry
   verification (`git merge-base --is-ancestor <branch> development`).
6. Promote reviewed and appropriately validated functionality from `development`
   to `main` only with explicit authorization. Consolidation, integration review
   and passing branch-local suites do not authorize promotion.
7. Preserve exact historical evidence — commits, SHAs, test conditions and
   observations — in the documentation rather than keeping obsolete branches
   alive. Retired branch names in historical records refer to commits that remain
   reachable from `development` or `main`; cite the pinned commit.
8. Agents inspect the two permanent branches and relevant task history. Do not
   reload every historical branch; use [BRANCH_AUDIT](./docs/reference/BRANCH_AUDIT.md)
   and the pinned commit references instead.

Branch retirement requires ancestry verification before every deletion, and never
uses force-push or history rewrite. `upstream` remains read-only.

## Progress checklist maintenance

`README.md` on `development` carries the user-facing, six-workstream milestone
checklist. Update it in the same task that changes a material milestone: a newly
integrated commit, a completed or failed Windows run, a package or qualification
change, a blocker resolved or introduced, or an isolated design/prototype accepted
or rejected. Keep each box supportable by evidence in
[PROJECT_STATE](./docs/PROJECT_STATE.md) or the owning subsystem/runbook, and link
the exact detailed state rather than restating it in the README. Never mark a box
complete on design work, an isolated prototype, managed-only checks, a plan, or a
partial run; label design, managed, physical, isolated and integrated scope
explicitly and keep crosses for failed or blocked work. Coordinate shared-doc
edits through [ACTIVE_TASKS](./docs/ACTIVE_TASKS.md). Keep `README.md` on `main`
consistent only through an authorized README-only documentation delivery.

## Documentation maintenance

Keep one authoritative location per fact and link to it instead of copying it.
Keep Tier 0 pages short: current status in PROJECT_STATE, ownership and next
actions in ACTIVE_TASKS, routing in INDEX. Put contracts in subsystem pages,
procedures in runbooks and acceptance criteria in ROADMAP.

When a task completes or a claim is superseded, **archive, do not delete**:
preserve exact commits, hashes, counts, conditions and limitations in
`docs/history/`, and leave a dated correction or link in the current page. Do not
create a second progress log, decision list or status page. Update the README
checklist only under the rule below and link its evidence. Update
[CONTEXT_BUDGET](./docs/reference/CONTEXT_BUDGET.md) when a Tier 0 page changes
materially. Verify every relative link and heading anchor, trailing whitespace,
staged scope and credential/path hygiene before publishing. Coordinate shared-doc
edits through ACTIVE_TASKS; docs-only work needs no native engine run.

## Checks and hygiene

[openls.csproj](./openls/openls.csproj) targets .NET 10 Windows x64 with no package
references. Use commands in [VALIDATION](./docs/subsystems/VALIDATION.md);
assertion runners use exit codes, not `dotnet test`. The Win32 probe and
synthetic-hotkey smoke test validate neither FG policy nor capture continuity.
Docs-only work needs link/content/whitespace/staged-scope review, not the native
engine. Never commit credentials, keys, auth caches, secret env files, machine
paths, proprietary DLLs/decompiled source, or raw private diagnostics. Keep the
engine external; preserve ignore rules. Review every tracked file and staged diff.
