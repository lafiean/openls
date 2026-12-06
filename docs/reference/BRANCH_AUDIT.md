# Remote branch audit and integration boundaries

**Metadata** — Scope: ancestry, branch deltas, path overlaps, reconciliation
boundaries and the current branch inventory. Status: current audit, 2026-12-02,
plus INT-001/INT-002 integration updates and the 2026-12-03 consolidation. Load:
integration/reconciliation or branch review. Related: [PROJECT_STATE](../PROJECT_STATE.md), [reconciliation review](./TELEMETRY_RECONCILIATION_REVIEW.md).

Verified 2026-12-02 by `git fetch --all --no-prune`, local commit/source inspection,
and authenticated GitHub branch/PR reads. No branch merge, production edit or
runtime test was performed for the audit itself. [PROJECT_STATE.md](../PROJECT_STATE.md)
is the concise onboarding index; this document retains the detailed audit evidence.
The M/T/A/P/L SHAs below record the audit-start inventory; later heads, the
INT-001/INT-002 integration branch and the 2026-12-03 consolidation are recorded
separately.

**Current heads (verified 2026-12-06):** `origin/main` `eadbc7c`,
`origin/development` `363c73a`; local `main` is `8be7bed`, one documentation
commit behind `origin/main`. Historical SHAs below are audit evidence at their
stated dates, not current heads.

## Consolidation: 2026-12-03

The repository now keeps two permanent branches. `main` was not changed and
remains `be235018519bce401840839e157f52c114943048` (`be23501`).
`development` was created at the exact integrated tip
`d61db95ef98d569a1e1adc3771d768e6670de9bf` (tree
`15636f9cc18564735c57b743c14dc7d1e84ed29d`, previously
`testing/win001-toolkit`) and published on origin. Creation was a fast-forward of
existing ancestry: no implementation was recreated, rebased or cherry-picked, and
no commit was rewritten.

Ancestry verification before retirement (`git merge-base --is-ancestor <ref>
d61db95`, all true):

| Retired ref | Exact tip SHA | Contained |
|---|---|---|
| `development/phase2-fps-telemetry` | `2e2ef974ffb8637a1f9315efc1df4e94e1259e67` | yes |
| `fix/telemetry-measurement-age` | `789e254c5a269d0f39e8819710f5b0765c3f5888` | yes |
| `development/low-latency-telemetry` | `bd7c4f4cbb207cae02f8d623f85776f5740c2ee9` | yes |
| `development/phase3-responsiveness-policy` | `728bd8b46fc64731edaefda5919a28149e975831` | yes |
| `investigation/phase1-native-capabilities` | `e9d0ebd8699fe93c118cf28bb16f15ad3e8ba40c` | yes |
| `integration/telemetry-controller` | `d70a5aa43f8bb439aa2705822c968c3fc63ec2ee` | yes |
| `docs/context-efficient-docs` | `d0ace35cff7642d74eea7bba32ff295950864286` | yes |
| `docs/multi-agent-onboarding` | `22934ffabf1fe56799c396b4bd6b31cf0b99cd17` | yes |
| `docs/reconciliation-corrections` | `be235018519bce401840839e157f52c114943048` | yes |
| `docs/telemetry-reconciliation-review` | `e5f5a0cdab859d81b1e207d661e882e0646c93c3` | yes |
| `testing/win001-toolkit` | `d61db95ef98d569a1e1adc3771d768e6670de9bf` | yes (became `development`) |

The three `development/*` refs had to
be removed first because Git cannot hold both a branch named `development` and a
`development/` namespace directory; all three tips were verified ancestors before
deletion. Remaining refs were deleted only after `development` was published and
its content/tree verified. The commits remain reachable from `development` (or
`main` for the docs reconciliation tip) and are cited by full SHA.

Retained: `origin/main`, `origin/development`; read-only `upstream/main`
(`a382695`) and `upstream/openls-hdr` (`ecb34f5`). All four closed PRs
(#1–#4) were already merged to main before consolidation.

Local-only backup refs (`backup/*`) were inspected: each local-only commit's
content is equivalent to an already published commit (for example `784a443` ≡
`bd7c4f4`, `b925bb1` ≡ `2e2ef97`, `5783d0d` ≡ `789e254`, `a21f300` ≡ `0db4a47`,
`f0996d5` ≡ `728bd8b`, `dbc518d` ≡ `e9d0ebd`). They are retained locally as
provenance and were not published.

No unique or unfinished remote work was found outside `d61db95`. Windows
acceptance (WIN-001) remains outstanding and is unaffected by branch retirement.

## INT-001 integration update: 2026-12-02

`integration/telemetry-controller` was created from `origin/main` `be23501` and
merged `789e254` (T + A) then `bd7c4f4` (L). Merge commits are `74ac748` and
`82399a1`; documentation is `3423ea4`, published on origin. Phase 3 `728bd8b` is
not included.
Textual conflicts were documentation-only (pre-refactor `ARCHITECTURE`,
`DECISIONS`, `ROADMAP`, `PROGRESS`); source and tests merged cleanly. The branch
keeps the modular docs and moved the Phase 2/delivery runbooks to
`docs/reference/`. Managed checks: `150` telemetry, `1358` delivery, frontend,
probe, telemetry-latency and telemetry-perf builds, Windows x64 publish. Main
remains `be23501`; the integration branch is not merged.

## INT-002 reconciliation update: 2026-12-03

On `integration/telemetry-controller` (base `dfd912d`, INT-001), `7fe1593` claims
INT-002, `1d5f220` merges Phase 3 `728bd8b`, `302a82c` reconciles the
telemetry/policy contract and `cb4b338` applies the independent-review
corrections; corresponding documentation commits follow. Phase 3's old-path
docs (`docs/ARCHITECTURE.md`, `docs/DECISIONS.md`, `docs/ROADMAP.md`,
`docs/PROGRESS.md`) and `docs/PHASE3_TESTING.md` were merged into the modular
layout; the runbook now lives at [reference/PHASE3_TESTING](./PHASE3_TESTING.md).
R-1 and R-3..R-7 are resolved and the protective-only provisional input is
implemented (see [INTEGRATION](../subsystems/INTEGRATION.md)). Managed checks:
`153` telemetry, `1396` delivery, `4563` policy, `43` combined, Windows x64
publish. Main remains `be23501`; the branch is not merged. P and L are still not
ancestors of main.

## Ref identity and common ancestors

The six origin refs below are the complete origin branch inventory at audit
start. Keys abbreviate only the tables/graph here; exact SHAs are authoritative.

| Key | Ref | Exact SHA |
|---|---|---|
| M | origin/main | `6d3b4f503b1e87b99c6efcfc11897893481b2a18` |
| N | origin/investigation/phase1-native-capabilities | `e9d0ebd8699fe93c118cf28bb16f15ad3e8ba40c` |
| T | origin/development/phase2-fps-telemetry | `2e2ef974ffb8637a1f9315efc1df4e94e1259e67` |
| A | origin/fix/telemetry-measurement-age | `789e254c5a269d0f39e8819710f5b0765c3f5888` |
| P | origin/development/phase3-responsiveness-policy | `728bd8b46fc64731edaefda5919a28149e975831` |
| L | origin/development/low-latency-telemetry | `bd7c4f4cbb207cae02f8d623f85776f5740c2ee9` |
| U | upstream/main | `a382695fe853500479d8eba393653744b36f6ac2` |
| H | upstream/openls-hdr | `ecb34f506150c1d761e689f731674a69fc5489b9` |

```text
U -> 887597c ----------------> M -> T -> A -> 0db4a47 -> P
           \-> bab7983 -> N --/          \-----------> L
U -> bf00a41 -> H
```

M is a two-parent merge of `887597cffef0b1257968cec24549781cc6907f0a`
and N. Only [PR #1](https://github.com/lafiean/openls/pull/1) was returned by the
repository PR inventory (merged); no open feature PR was returned. Commit
`bab7983bdefdef6eb968233e3e2d66baee4b4a60` holds the initial Phase 1 build/probe
proposal. N delivers the diagnostic. T, A, P and L are **not ancestors of main**.

All pairwise origin comparisons (`git rev-list --left-right --count X...Y`):

| X | Y | Merge base | X-only commits | Y-only commits |
|---|---|---|---|---|
| M | N | N | 1 | 0 |
| M | T | M | 0 | 1 |
| M | A | M | 0 | 2 |
| M | P | M | 0 | 4 |
| M | L | M | 0 | 3 |
| N | T | N | 0 | 2 |
| N | A | N | 0 | 3 |
| N | P | N | 0 | 5 |
| N | L | N | 0 | 4 |
| T | A | T | 0 | 1 |
| T | P | T | 0 | 3 |
| T | L | T | 0 | 2 |
| A | P | A | 0 | 2 |
| A | L | A | 0 | 1 |
| P | L | A | 2 | 1 |

Every origin head descends from U. H descends from U with two unique commits;
M/H diverge by 4/2 commits at U. Upstream HDR adds CLI/profile HDR controls/default
changes in [upstream source](https://github.com/Jossec101/openls/tree/ecb34f506150c1d761e689f731674a69fc5489b9).
It overlaps frontend/profile areas but is outside this task's integration scope.
No audited origin branch contains those two commits.

## Implementation deltas and preserved history

| Delta | Source changes, excluding shared Markdown |
|---|---|
| M -> T | Replaces [EtwFps.cs](../../openls/EtwFps.cs); integrates target/snapshot health in [Program.cs](../../openls/Program.cs); adds telemetry project reference in [openls.csproj](../../openls/openls.csproj). Adds portable Telemetry/PresentFilter/PresentEventQueue, telemetry assertion runner and managed benchmark. [Exact diff](https://github.com/lafiean/openls/compare/6d3b4f503b1e87b99c6efcfc11897893481b2a18...2e2ef974ffb8637a1f9315efc1df4e94e1259e67) |
| T -> A | Adds portable TelemetryFreshness; changes adapter Snapshot/Rate read guards; adds 24 read-age assertions. [Exact diff](https://github.com/lafiean/openls/compare/2e2ef974ffb8637a1f9315efc1df4e94e1259e67...789e254c5a269d0f39e8819710f5b0765c3f5888) |
| A -> P | `0db4a4729b37035f1abccd5b093e5f5e7b8af982` implements policy library/checks, adds TelemetryOptions.EtwFlushSeconds, adapter use and 3 validation assertions. P adds documentation clarifying response-time limits/publication. [Exact diff](https://github.com/lafiean/openls/compare/789e254c5a269d0f39e8819710f5b0765c3f5888...728bd8b46fc64731edaefda5919a28149e975831) |
| A -> L | Adds DeliveryOptions/DeliveryMeasurements/PipelineDiagnostics/ResponseTrial, callback QPC records, aggregator fixed-endpoint support, provisional read guards, dedicated adapter workers, latency utility, delivery checks and benchmark extensions. [Exact diff](https://github.com/lafiean/openls/compare/789e254c5a269d0f39e8819710f5b0765c3f5888...bd7c4f4cbb207cae02f8d623f85776f5740c2ee9) |

The native ABI, profile, STA owner, hotkey, startup, manifest, legacy AutoFrameGen
and license match M on both P and L. The new pure policy is not referenced by
the frontend project. Neither branch changes native settings application.

Do not mistake local publication IDs for additional remote implementations:

- Local Phase 3 head `f0996d57aa949f4dc4a686cde9e4344500cc316f` and remote P
  have identical tree `54fc52596460a2d09d73ca7dace23b76fe15fb22`.
- Local low-latency backup `784a4432c623a2f5541434bf0ac86d9284ed4732` and L
  have identical tree `79750d34bd78d3f104600d62c5319c5ac3c2b0fb`.
- Prior Phase 1/2/age handoffs retain local build/publication IDs. They are
  provenance, not proof those commits were merged. Use the remote IDs above for
  shared work. The local branch named main was still at `887597c`, behind M;
  this documentation branch was created from **origin/main**, not that local ref.
- Three staged Finder metadata additions existed before the audit and remain
  excluded/preserved. Local backup/checkpoint refs are not remote deliveries.

Branch-specific historical handoffs remain at their immutable source commits:
[Phase 2](https://github.com/lafiean/openls/blob/2e2ef974ffb8637a1f9315efc1df4e94e1259e67/docs/PROGRESS.md),
[age fix](https://github.com/lafiean/openls/blob/789e254c5a269d0f39e8819710f5b0765c3f5888/docs/PROGRESS.md),
[Phase 3](https://github.com/lafiean/openls/blob/728bd8b46fc64731edaefda5919a28149e975831/docs/PROGRESS.md),
[low-latency](https://github.com/lafiean/openls/blob/bd7c4f4cbb207cae02f8d623f85776f5740c2ee9/docs/PROGRESS.md).
The shared summary supplements these; it does not replace or silently rewrite them.

## Reconciliation required before controller integration

P and L each change these eight paths relative to A:

- [README.md](../../README.md), [ARCHITECTURE.md](./ARCHITECTURE.md),
  [DECISIONS.md](./DECISIONS.md), [PROGRESS.md](../history/PROGRESS_ARCHIVE.md), [ROADMAP.md](./ROADMAP.md).
- [EtwFps.cs](../../openls/EtwFps.cs),
  [Telemetry.cs at P](https://github.com/lafiean/openls/blob/728bd8b46fc64731edaefda5919a28149e975831/telemetry/Telemetry.cs),
  [telemetry checks at P](https://github.com/lafiean/openls/blob/728bd8b46fc64731edaefda5919a28149e975831/tests/telemetry-checks/Program.cs).

These are verified path overlaps, not a claim that a merge/conflict-resolution
trial was performed. Semantic conflicts also cross files unique to each branch.

| Boundary | P implementation | L implementation | Required future resolution/tests |
|---|---|---|---|
| ETW flush settings | TelemetryOptions.EtwFlushSeconds, integer 1..60; adapter uses it for automatic FlushTimer | Adapter hardcodes automatic FlushTimer=1; DeliveryOptions.ExplicitFlushMilliseconds defaults 20 (0 disables explicit requests) | Preserve the distinction between seconds and milliseconds, automatic fallback and explicit flushing. Agree defaults/ownership; retain P's three bounds checks and L's delivery validation. Neither setting proves callback completion. |
| TelemetryOptions and snapshot | Adds constructor option used by policy/settings equality | Adds Provisional/PublishedTimestamp and explicit confirmed endpoint/retention support | Preserve both additions; check constructors, immutable equality/epoch reset, clock/frequency, warmup, and separate timestamps. Fast publication must not renew confirmed evidence. |
| Read freshness | Policy calls AtRead with a captured fixed read clock, then checks independent MaximumMeasurementAgeSeconds on confirmed windows | AtRead adds optional maximumProvisionalAgeSeconds; adapter supplies DeliveryOptions.MaximumDeliverySeconds | Existing three-argument call remains callable, but its default provisional guard is not an agreed policy contract. Specify per-path age/health and epoch rules; never overwrite confirmed validity with fast counts. |
| Protective input/recovery | Policy selects confirmed Short/Medium/Long only; recovery requires advancing endpoints AND new native activity, with bounded evidence gap | Separate Provisional with possible downward bias and delivery uncertainty; no policy path | Design an explicit protective-only input before consuming provisional data. Undercounts may conservatively request bypass; they cannot authorize recovery, generation, higher requested targets or confirmed zero claims. Test biased/delayed tails, loss, repeated endpoints/activity, stalls and session replacement. |
| Cadence and persistence | MaximumRecoveryGapSeconds must be at least confirmed SnapshotSeconds; explicit controller age budget | 25ms fast versus 100ms confirmed publication, 10ms owner wait, 20ms flush request | Choose which evidence advances each state; do not count multiple fast publications as independent recovery. Include lookback/delivery/persistence/dwell separately in response budgets. |
| Confirmation and ordering | Tests feed strict aggregator delayed/burst streams | Bounded reorder layer, equal-timestamp ambiguity, late-event fault and frozen drain endpoint | Keep strict aggregation behind reorder; retain advancing-clock, duplicate/ambiguity, generation, capacity and failure tests. No silent watermark shrinkage. |
| Test runners/results | 153 telemetry assertions plus 4449 policy assertions | 150 original telemetry assertions, then 1358 separate delivery assertions | Preserve both runner edits and all cases; build/run combined projects and record new counts/results. Prior passes do not prove combined compatibility. Keep simulation scenarios distinct. |
| Decision/document history | D-026..D-028 and Phase 3 handoffs | D-030..D-033; reserved D-026..D-029 text; stale Phase 3 “not started” status | Retain assigned IDs/history; D-029 is unused at audit. Replace stale summaries with scoped current status; preserve original run conditions and immutable branch links. |

**Dated resolution (INT-002, 2026-12-03):** the boundary rows above describe the
pre-merge state. Their resolutions are recorded in
[INTEGRATION](../subsystems/INTEGRATION.md#reconciliation-items-r-1r-7-r-2-corrected)
and [D-037](./DECISIONS.md#int-002-reconciliation-implementation-2026-12-03). The
table is retained as historical audit evidence, not current instruction.

Additional discrepancies: main's old telemetry defects are replaced only on T's
descendants; the age fix reduces no delivery delay; P's response-time audit
predates L and its “no improvements implemented” statement is branch/time scoped.
L's simulation/throughput results do not close Q-024 or validate the policy.
No branch establishes capture-preserving native bypass or an instantaneous cap.

## Repeat audit and review safely

Current inventory/ancestry:

```sh
git status --short
git remote -v
git fetch --all --prune
git for-each-ref --format='%(refname:short) %(objectname)' refs/remotes
git log --graph --oneline --decorate origin/main origin/development
git merge-base --is-ancestor origin/main origin/development   # expected: true
```

Historical branch comparisons can still be reproduced from pinned commits, e.g.
`git show 728bd8b:docs/PHASE3_TESTING.md` or `git show bd7c4f4:docs/TELEMETRY_LATENCY.md`
(the retired refs no longer resolve from origin). Remote URLs must be
credential-free before displaying/saving logs. Inspect
unrelated work before switching branches. Prefer exact remote commits as bases;
record new heads and re-review scope if remote state changes. Follow the
[branch model](../../AGENTS.md#permanent-branch-model) and
[current ownership](../ACTIVE_TASKS.md). This audit authorizes no feature merge,
promotion or code change.
