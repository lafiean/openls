# Integration and reconciliation

**Metadata** — Scope: merging unmerged telemetry/policy work. Status: INT-001
collector integration complete on `integration/telemetry-controller`; policy
reconciliation and merge to main not authorized. Load: integration/reconciliation
tasks. Related: [BRANCH_AUDIT](../reference/BRANCH_AUDIT.md),
[reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md),
[DECISIONS](../reference/DECISIONS.md), [TELEMETRY](./TELEMETRY.md),
[POLICY](./POLICY.md).

## Branch shape

Verified 2026-12-02:

```text
upstream/main a382695
  └─ 887597c ─┬─ main be23501 ─┬─ integration/telemetry-controller (INT-001)
              │               │     ├─ 74ac748  merge age fix 789e254
              │               │     └─ 82399a1  merge low-latency bd7c4f4
              │               ├─ Phase 2 2e2ef97 ─ age fix 789e254 ─┬─ Phase 3 728bd8b
              │               │                                      └─ low-latency bd7c4f4
              └─ Phase 1 e9d0ebd (ancestor of main, diagnostic merged)
```

Phase 3 and low-latency share only `789e254`. The integration branch contains the
Phase 2, age-fix and low-latency collector trees, not Phase 3. Exact merge bases,
ahead/behind counts, source deltas, and path overlaps are in
[BRANCH_AUDIT](../reference/BRANCH_AUDIT.md).

## INT-001 result (2026-12-02)

Base `be23501` (main). Merges `74ac748` (age fix `789e254`) and `82399a1`
(low-latency `bd7c4f4`), with documentation `3423ea4`; published on
`origin/integration/telemetry-controller`. Textual conflicts were
limited to pre-refactor documentation paths; modular docs were kept and source
merged without conflicts. The branch is **not merged to main** and no PR was
opened.

Checks on the integration branch: `PASS: 150` telemetry, `PASS: 1358` delivery,
frontend/probe/telemetry-latency/telemetry-perf builds, and a Windows x64
framework-dependent publish of `openls`. Environment: macOS, .NET SDK 11.0.100
with runtime roll-forward (the recorded SDK 10.0.404 is not reproduced). These are
managed simulations and packaging checks, not Windows ETW, GPU, or delivery
evidence.

Resolved for the collector: one `DeliveryOptions` record owns explicit flush
(20 ms), drain wait (10 ms), provisional cadence (25 ms), provisional delivery
tolerance (100 ms), buffers and diagnostics; the automatic ETW timer stays at one
second. Validation covers both `DeliveryOptions` and `TelemetryOptions` together.
The 1.25 s confirmed holdback and the 100 ms provisional tolerance remain
independent per D-036. No controller behavior was added.

Remaining for INT-002: R-1, R-3..R-7, Phase 3 policy merge, provisional protective
precedence, Phase 3 `EtwFlushSeconds` versus explicit millisecond flush ownership,
and the combined suites. The earlier trial merge result (Phase 3 into low-latency)
remains historical evidence, not the delivered branch.

## Historical trial merge (pre-INT-001)

The reconciliation review merged Phase 3 into low-latency with `--no-commit` in a
disposable worktree. Textual conflicts were limited to
`openls/EtwFps.cs`, `docs/ARCHITECTURE.md`, `docs/DECISIONS.md`, and
`docs/PROGRESS.md`; most source/tests auto-merged. The only source conflict was the
`EVENT_TRACE_PROPERTIES` initializer. Keeping low-latency buffer sizing plus Phase
3's configurable flush timer compiled the Windows frontend and passed
`153 + 1358 + 4449` after adding the missing policy-check reference.

Conclusion: the Phase 3 merge is textually cheap; the blocking work is semantic.
INT-001 delivered only the collector without Phase 3.

## Reconciliation items (R-1..R-7; R-2 corrected)

| ID | Item | Status / required resolution |
|---|---|---|
| R-1 | Phase 3 `tests/policy-checks` lacks a direct telemetry project reference and fails to build | Add the reference with integration; re-run 4449 |
| R-2 | Original review treated the ≤1 s provisional allowance and 1.25 s confirmed holdback as an inconsistent pair | **Corrected 2026-12-02:** independent contracts. A 100 ms provisional tolerance can coexist with a 1.25 s confirmed holdback; do not widen the provisional tolerance to match the holdback. |
| R-3 | Confirmed endpoint is `now - MeasurementDelaySeconds`; flushing cannot shorten it | Treat as a structural confirmed-latency budget, separate from provisional delivery tolerance |
| R-4 | Policy age budget is not related to the confirmation holdback; a valid config can never leave bypass | Cross-validate age budget against delay + window |
| R-5 | `AtRead` silently defaults provisional age to 0.1 s | Pass explicitly or use a confirmed-only view type |
| R-6 | Phase 3 integer `EtwFlushSeconds` and low-latency explicit millisecond flush overlap | Define primary/fallback and validate together |
| R-7 | Health/loss publication advances the confirmed endpoint as a side effect | Add a regression test for drain-before-publish ordering |

**Dated correction, 2026-12-02:** R-2 is not an established defect. The
provisional delivery tolerance and the confirmed holdback serve independent
purposes, so a 100 ms provisional tolerance can coexist with a 1.25 s confirmed
holdback. Do not widen the provisional tolerance to match the holdback. The
remaining blocking items are R-1 and R-3..R-7. See [D-036](../reference/DECISIONS.md#reconciliation-corrections-2026-12-02).

Measured response: with a 2 s age budget and 1.25 s confirmed delay, protective
bypass followed a drop by ~1.5 s; a 0.5 s budget stayed permanently bypassed.
Neither meets the `<100 ms` delivery / ~250 ms protective investigation targets.
The review's harness clamped the provisional allowance to 1.0 s for its 1250 ms
cases; that was a harness limitation, not evidence that the provisional tolerance
must cover the confirmed holdback. Provisional telemetry still has no policy API.

## Recommended integration order

Each step is independently reviewable and requires separate authorization.

1. **Collector base — complete (INT-001).** Branched from main; the age-fix
   branch supplied Phase 2 plus the measurement-age fix. Reproduced `PASS: 150`.
2. **Low-latency collector — complete (INT-001).** Merged low-latency with the
   single `DeliveryOptions` contract and the fixed one-second automatic timer.
   Reproduced `PASS: 150` telemetry and `PASS: 1358` delivery, frontend
   cross-compile, and Windows x64 publish. The Phase 3 flush-bound `153` count
   does not apply until INT-002.
3. **Policy contract (separate review, INT-002).** Fix R-1 and R-3..R-7. Add a
   protective-only input from fresh provisional observations that can request
   bypass and must take precedence over older confirmed observations even when
   those confirmed observations remain valid. Recovery must require sufficiently
   new confirmed evidence following the protective event. Provisional
   observations must never independently authorize recovery, generation, or
   increased output targets. Tests must cover: fresh provisional protection over
   older valid confirmed evidence; provisional data never recovering, generating,
   or increasing a target; and recovery only from sufficiently new confirmed
   evidence after the protective event. Acceptance: combined suites pass and new
   cases fail on the unmerged trees.
4. **Documentation reconciliation.** Carry D-026..D-028 and D-030..D-033 with their
   original run conditions; D-029 stays unused. Do not collapse branch histories.
5. **Windows acceptance.** Capability and delivery gates (Q-001..Q-011, Q-024)
   before any timing default becomes a budget.
6. **Phase 4.** Native actuation only after 1–5.

## Rules

- Fresh provisional protection may override older valid confirmed evidence for
  bypass only. Recovery requires sufficiently new confirmed evidence following the
  protective event. Provisional data never independently authorizes recovery,
  generation, increased targets, or confirmed zero claims.
- Preserve both test suites and both decision-ID ranges; a clean merge does not
  prove compatible semantics.
- Keep estimated caps separate from instantaneous native guarantees.
- Do not silently replace branch-specific evidence or run conditions with the
  current summary.
- No production merge, native call, or capture restart is authorized by a
  documentation or review task.
- After any merge, move branch runbooks into the Tier 1/2 layout and update links.
