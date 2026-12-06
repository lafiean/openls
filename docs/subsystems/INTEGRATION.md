# Integration and reconciliation

**Metadata** — Scope: merging telemetry/policy work and current branch topology.
Status: INT-001 collector, INT-002 policy contract reconciliation, the
independent-review corrections and the S2 observer/harness are integrated on
`development`; serialized native actuation is not started. Load:
integration/reconciliation tasks. Current heads are in
[PROJECT_STATE](../PROJECT_STATE.md#verified-repository-heads-2026-12-06). Related:
[BRANCH_AUDIT](../reference/BRANCH_AUDIT.md),
[reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md),
[DECISIONS](../reference/DECISIONS.md), [TELEMETRY](./TELEMETRY.md),
[POLICY](./POLICY.md), [VALIDATION](./VALIDATION.md).

## Branch shape

Current permanent branches (verified 2026-12-06):

```text
upstream/main a382695 (not integrated)
origin/main eadbc7c ── stable inherited baseline (local main 8be7bed is one docs commit behind)
origin/development 363c73a ── all integrated work
  └─ Phase 1 e9d0ebd, Phase 2 2e2ef97, age fix 789e254, low-latency bd7c4f4,
     Phase 3 728bd8b, INT-001 dfd912d, INT-002 302a82c/cb4b338, WIN-001 d61db95,
     first-fault diagnostics 9880fe6, S2 harness f9ad474
```

The historical shape recorded during the 2026-12-03 audit, before consolidation:

```text
upstream/main a382695
  └─ 887597c ─┬─ main be23501 ─┬─ integration/telemetry-controller
              │               │     ├─ dfd912d  INT-001 delivery record
              │               │     ├─ 7fe1593  docs: claim INT-002
              │               │     ├─ 1d5f220  merge Phase 3 728bd8b
              │               │     └─ 302a82c  feat: reconcile contracts (INT-002)
              │               ├─ Phase 2 2e2ef97 ─ age fix 789e254 ─┬─ Phase 3 728bd8b
              │               │                                      └─ low-latency bd7c4f4
              └─ Phase 1 e9d0ebd (ancestor of main, diagnostic merged)
```

The named development/integration/testing refs in that historical graph were
verified ancestors and retired from origin; their commits remain reachable from
`development`.

Phase 3 and low-latency share only `789e254`. INT-002 merged Phase 3 into the
collector branch and then changed the policy/telemetry contract; the merge alone
is not the reconciled result. Exact merge bases, ahead/behind counts, source
deltas, and path overlaps are in [BRANCH_AUDIT](../reference/BRANCH_AUDIT.md).

## INT-002 result (2026-12-03)

Base `dfd912d` (INT-001). Starting commit for implementation `7fe1593`; Phase 3
merged as `1d5f220`; reconciled implementation `302a82c`; documentation handoff
`2e4c564`; independent-review corrections `cb4b338` and review documentation
`8eb3997`; this record commit follows. Published on the (now retired)
`integration/telemetry-controller`; content is on `development`. See
[PROGRESS_ARCHIVE](../history/PROGRESS_ARCHIVE.md). **Not merged to main** and no PR was
opened.

Textual merge conflicts were limited to pre-refactor documentation paths and the
`EVENT_TRACE_PROPERTIES` initializer. Resolution kept the modular docs, the
low-latency buffer sizing/limits and Phase 3's configurable automatic flush timer
(`TelemetryOptions.EtwFlushSeconds`). The `docs/PHASE3_TESTING.md` runbook moved to
[reference/PHASE3_TESTING](../reference/PHASE3_TESTING.md) and is marked as the
pre-reconciliation contract.

Checks at INT-002 delivery: `PASS: 153` telemetry, `PASS: 1370` delivery,
`PASS: 4532` policy, `PASS: 34` combined telemetry/policy (post-review counts
below); frontend, probe,
policy-checks, integration-checks, telemetry-latency, telemetry-perf and the
simulation build; Windows x64 framework-dependent publish of `openls` succeeds.
Environment: macOS ARM64, .NET SDK 11.0.100 with `DOT_ROLL_FORWARD=Major` because
only runtime 11.0.0 is installed; the recorded SDK 10.0.404 is not reproduced.
These are managed simulations and packaging checks, not Windows ETW, GPU,
delivery or input-latency evidence.

## Independent review follow-up (2026-12-03)

An independent review of `302a82c`/`2e4c564` raised three findings, resolved under
[D-038](../reference/DECISIONS.md#int-002-review-corrections-2026-12-03):

1. **Automatic-only diagnostics were rejected.** The R-6 validation required the
   automatic flush period to fit inside the 100 ms provisional tolerance, which
   broke the documented `--flush-ms 0` Windows comparison. Automatic-only delivery
   is now an accepted confirmed-only mode: the provisional view publishes
   `ProvisionalStatus.AutomaticOnly` with no rate and `Unavailable` confidence, and
   the tolerance is neither met nor widened. Confirmed windows keep working.
2. **Policy/validity horizon incompatibility.** `PolicySettings` now requires
   `Telemetry.StaleSeconds >= MeasurementDelaySeconds + SnapshotSeconds` and
   `MaximumMeasurementAgeSeconds <= Telemetry.StaleSeconds`. The first rejects a
   configuration whose confirmed measurements are always stale before they can be
   read; the second prevents a decision budget that the collector will never accept.
   Explicit bypass-only settings and documented long-window diagnostics remain
   valid when the horizon covers the holdback.
3. **Protection anchor was evaluation-time based.** Repeated evaluation of one
   protective provisional publication advanced the anchor. The anchor is now the
   publication's evidence time; repeated reads cannot advance it, while a new
   protective publication advances it monotonically. Recovery tests now cover
   overlapping pre/post-protection windows, long averaging windows, zero
   persistence, brief single-publication drops, repeated identical protective
   snapshots and settings/target epochs during protection.

Follow-up checks: `PASS: 153` telemetry, `PASS: 1396` delivery, `PASS: 4563` policy,
`PASS: 43` combined; the simulation adds automatic-only rows. No production wiring,
native call, capture-lifecycle change or main merge.

## Reconciliation items (R-1..R-7; R-2 corrected)

| ID | Item | Status / resolution |
|---|---|---|
| R-1 | Phase 3 `tests/policy-checks` lacked a direct telemetry project reference and failed to build | **Resolved:** direct telemetry reference added; `4532` policy checks build and pass. |
| R-2 | Original review treated the ≤1 s provisional allowance and 1.25 s confirmed holdback as an inconsistent pair | **Corrected 2026-12-02:** independent contracts. A 100 ms provisional tolerance coexists with a 1.25 s confirmed holdback; do not widen the provisional tolerance. |
| R-3 | Confirmed endpoint is `now - MeasurementDelaySeconds`; flushing cannot shorten it | **Resolved:** treated and tested as a structural confirmed-latency budget, separate from the delivery tolerance. A legal age budget must cover it (R-4). |
| R-4 | Policy age budget was unrelated to the confirmation holdback; a valid config could never leave bypass | **Resolved:** `MaximumMeasurementAgeSeconds >= MeasurementDelaySeconds + SnapshotSeconds` is validated; a below-holdback budget throws instead of silently never generating. |
| R-5 | `AtRead` silently defaulted provisional age to 0.1 s | **Resolved:** the provisional budget parameter is required; `PolicySettings.MaximumProvisionalAgeSeconds` is explicit and validated; zero/non-finite budgets throw. |
| R-6 | Phase 3 integer `EtwFlushSeconds` and low-latency explicit millisecond flush overlapped | **Resolved and review-corrected:** explicit flushing is primary and the automatic timer is the fallback. Automatic-only (`--flush-ms 0`) is an accepted confirmed-only diagnostic condition whose provisional view reports `AutomaticOnly`; the tolerance is not widened (D-038). |
| R-7 | Health/loss publication advanced the confirmed endpoint as a side effect | **Resolved:** health/loss publications freeze one endpoint, drain eligible records while healthy, then latch and publish there. A regression test covers stranding, late conversion and clock-reversal cases. |

**Dated correction, 2026-12-02:** R-2 is not an established defect. The
provisional delivery tolerance and the confirmed holdback serve independent
purposes. See [D-036](../reference/DECISIONS.md#reconciliation-corrections-2026-12-02)
and [D-037](../reference/DECISIONS.md#int-002-reconciliation-implementation-2026-12-03).

## Protective precedence and recovery (implemented)

- A fresh provisional observation whose available native rate is below the
  minimum native FPS requests bypass and may override older confirmed evidence
  that is still valid and suitable. It never requests an output target.
- Provisional evidence never independently authorizes generation, recovery or an
  increased target; it cannot rescue an unavailable confirmed window or a
  confirmed floor breach.
- Each protective event records the read instant and the then-visible confirmed
  endpoint. Recovery requires an advancing confirmed endpoint and a last native
  present newer than the protection instant, plus the ordinary persistence, gap
  and dwell rules.
- Repeated snapshots, overlapping provisional windows and pre-event confirmed
  evidence cannot complete recovery. Manual stop/pause, settings changes and
  target replacement clear the latch through state epochs.
- Missing or failed telemetry stays `TelemetryUnavailable`/`MeasurementTooOld`;
  it is never reported as low FPS. Valid zero activity remains a numeric zero.

## Simulated response (not Windows evidence)

`experiments/policy-simulation` drives the real collector and pure policy with a
deterministic 5 ms tick, 25/100 ms publication, 0.3 s recovery persistence and a
60→20→60 native-FPS profile. Simulated protective response and recovery after the
native rate was restored:

| Confirmed holdback | Delivery delay | Provisional protection | Protection latency | Recovery latency |
|---|---|---|---|---|
| 0 ms | 0 ms | yes | 175 ms | 500 ms |
| 0 ms | ≥20 ms | no (failed closed) | none | none |
| 1250 ms | 0 ms | yes | 175 ms | 1800 ms |
| 1250 ms | 20 ms | yes | 150 ms | 1800 ms |
| 1250 ms | 50 ms | yes | 150 ms | 1800 ms |
| 1250 ms | 100 ms | yes | 50 ms | 1800 ms |
| 1250 ms | 250 ms | no | 1500 ms (confirmed only) | 1800 ms |
| 0 ms, `--flush-ms 0` | 0 ms | no (automatic-only) | 200 ms (confirmed) | 500 ms |
| 1250 ms, `--flush-ms 0` | 0 ms | no (automatic-only) | 1500 ms (confirmed) | 1800 ms |

Reading: with the confirmed holdback, fresh provisional data protects well inside
the ~250 ms investigation target, while confirmed-only detection costs the full
holdback plus a window. A delivery delay beyond the 100 ms provisional tolerance
suppresses the fast view; a delay beyond the confirmed holdback fails closed
rather than reporting low FPS. The 1.8 s simulated recovery is dominated by the
required post-event confirmed evidence and the 1.25 s holdback. None of these
numbers is a Windows budget; Q-024 and the response/pacing budgets remain open.

The historical review's measured table (2 s budget, confirmed-only policy) is
preserved in the [reconciliation review](../reference/TELEMETRY_RECONCILIATION_REVIEW.md).

## Recommended integration order

Each step is independently reviewable and requires separate authorization.

1. **Collector base — complete (INT-001).** Age fix and Phase 2 merged; `PASS: 150`.
2. **Low-latency collector — complete (INT-001).** `DeliveryOptions` contract and
   fixed automatic timer; `PASS: 150` telemetry and `PASS: 1358` delivery.
3. **Policy contract — complete (INT-002).** Phase 3 merged; R-1/R-3..R-7 resolved;
   protective-only provisional input; combined suites and deterministic timing
   simulation. `PASS: 153 + 1370 + 4532 + 34`.
4. **Documentation reconciliation — complete (INT-002).** D-026..D-028 and
   D-030..D-033 retain their original run conditions; D-037 records the
   reconciled contract; histories are preserved.
5. **Windows acceptance — pending (WIN-001).** Capability and delivery gates
   (Q-001..Q-011, Q-024) before any timing default becomes a budget.
6. **Phase 4 — observer only.** The S1/S2 shadow observer and harness are
   integrated; serialized native actuation is not started. Native application
   requires WIN-001 capability evidence, a healthy physical shadow result and a
   new authorized task; the controller is not wired into production.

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
- No production merge, native call, or capture restart is authorized by this
  integration task.
- After any merge, keep the branch runbooks in the Tier 1/2 layout and update
  links.
