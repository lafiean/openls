# Telemetry/controller reconciliation review

> **Dated correction, 2026-12-02.** This review is preserved as historical
> evidence; its conclusions are not silently rewritten. R-2 is superseded:
> `MaximumDeliverySeconds` (provisional tolerance) and
> `MeasurementDelaySeconds` (confirmed holdback) serve independent purposes, so a
> 100 ms provisional tolerance can coexist with a 1.25 s confirmed holdback. Do
> not widen the provisional tolerance to match the holdback. The review's
> implication that provisional data cannot affect policy before confirmed data
> is also superseded: fresh provisional observations may protectively request
> bypass over older valid confirmed evidence. Recovery requires sufficiently new
> confirmed evidence following the protective event; provisional data never
> authorizes recovery, generation, or increased targets. See
> [D-036](./DECISIONS.md#reconciliation-corrections-2026-12-02) and
> [INTEGRATION](../subsystems/INTEGRATION.md#reconciliation-items-r-1r-7-r-2-corrected).


**Metadata** — Scope: independent Phase 3/low-latency reconciliation review, defects R-1..R-7, trial merge, measured latency. Status: historical review (2026-12-02), preserved as evidence; corrected by D-036
and implemented by D-037/INT-002. Load: provenance/integration context. Related: [BRANCH_AUDIT](./BRANCH_AUDIT.md), [INTEGRATION](../subsystems/INTEGRATION.md), [D-036](./DECISIONS.md#reconciliation-corrections-2026-12-02).

Review date: **2026-12-02**. Base: `origin/main` at
`e964920` (PR #2 merged `docs/multi-agent-onboarding`). Reviewer role: local
implementation agent performing the initial familiarization pass.

This review changes no production source and merges no feature branch. It
records what was independently re-executed, what a trial merge produced, and
which defects block a combined telemetry + responsiveness controller. It
supplements [PROJECT_STATE.md](../PROJECT_STATE.md) and
[BRANCH_AUDIT.md](./BRANCH_AUDIT.md); it does not replace their evidence.

## Evidence labels used here

| Label | Meaning in this document |
|---|---|
| Source-verified | Read at the exact commit cited; proves the code exists, not that it runs on Windows |
| Re-executed managed | This review rebuilt and ran the assertion runner on the host described below |
| Simulation | Deterministic managed clock/stream model; no Windows scheduler, ETW delivery or GPU work |
| User-reported field observation | Product context supplied by the project owner from real gameplay; not instrumented |
| Proposed | Requires separate authorization and acceptance evidence |

No label in this document establishes Windows delivery latency, native settings
adoption, capture continuity, or input latency.

## Verified remote state

All origin refs were fetched and compared before this review. Local backup and
`Agent host session …` checkpoint refs are not remote deliveries and are ignored
here.

| Ref | SHA | Relationship |
|---|---|---|
| `origin/main` | `e964920` | Shared baseline; Phase 1 diagnostic + onboarding docs only |
| `origin/docs/multi-agent-onboarding` | `22934ff` | Merged into main by PR #2 |
| `origin/investigation/phase1-native-capabilities` | `e9d0ebd` | Ancestor of main |
| `origin/development/phase2-fps-telemetry` | `2e2ef97` | Unmerged, 1 commit after main's application baseline |
| `origin/fix/telemetry-measurement-age` | `789e254` | Unmerged, 1 commit after Phase 2 |
| `origin/development/phase3-responsiveness-policy` | `728bd8b` | Unmerged, 2 commits after the age fix |
| `origin/development/low-latency-telemetry` | `bd7c4f4` | Unmerged, 1 commit after the age fix |

`git merge-base origin/development/phase3-responsiveness-policy origin/development/low-latency-telemetry`
is `789e254`. Phase 3 (P) and low-latency (L) share **only the age-fix ancestry**,
confirming the branch audit. `git merge-base --is-ancestor` confirms that only
`investigation/phase1-native-capabilities` is an ancestor of main.

## Re-executed managed verification

Host: macOS ARM64. Installed toolchain is **SDK 11.0.100** and runtime
**11.0.0**; the repository has no SDK pin. Runs used
`DOTNET_ROLL_FORWARD=LatestMajor` and the cached
`microsoft.netcore.app.ref/10.0.15` reference pack, because the target frameworks
are `net10.0`. This is not the SDK 10.0.404 environment recorded in earlier
handoffs, so the numbers below are a fresh managed rerun rather than a
reproduction of the original machine.

Each tree was checked out into a throwaway detached worktree; nothing was pushed.

| Tree | Command | Result |
|---|---|---|
| `789e254` (age fix) | `dotnet run --project tests/telemetry-checks -c Release` | `PASS: 150 telemetry checks` |
| `728bd8b` (Phase 3) | `dotnet run --project tests/telemetry-checks -c Release` | `PASS: 153 telemetry checks` |
| `728bd8b` (Phase 3) | `dotnet run --project tests/policy-checks -c Release` | **Build failure**, see [R-1](#blocking-defects). `PASS: 4449 policy checks` after adding one direct project reference |
| `bd7c4f4` (low-latency) | `dotnet run --project tests/telemetry-checks -c Release` | `PASS: 150 telemetry checks` + `PASS: 1358 delivery architecture checks` |

So the branch-reported counts are reproducible, with one correction: the Phase 3
policy suite does not currently build as committed.

`tests/telemetry-checks` on L also prints deterministic delivery simulations
(fast-path below-threshold detection at 150 ms, return-to-baseline at
225–300 ms, confirmed below-threshold at 1500 ms for simulated deliveries of
0/20/80 ms; `unavailable` for 250/1000 ms). These are simulated thresholds, not
Windows measurements.

## Trial merge result

Performed as an uncommitted trial in a detached worktree with L as the base
(`git merge --no-commit --no-ff origin/development/phase3-responsiveness-policy`).
No commit or ref was created, so there is no SHA to cite; this section is the
record.

**Textual conflicts (4):**

- `openls/EtwFps.cs`
- `docs/ARCHITECTURE.md`
- `docs/DECISIONS.md`
- `docs/PROGRESS.md`

**Auto-merged:** `README.md`, `docs/ROADMAP.md`, `telemetry/Telemetry.cs`,
`telemetry/TelemetryFreshness.cs`, `telemetry/PresentEventQueue.cs`,
`tests/telemetry-checks/Program.cs`, plus the new `policy/`, delivery and
diagnostic files.

The only source conflict is a single hunk — the `EVENT_TRACE_PROPERTIES`
initializer in `Properties()`:

| Branch | Buffer fields | `FlushTimer` |
|---|---|---|
| P | `BufferSize = 64`, `MaximumBuffers = 64` | `(uint)_frames.Options.EtwFlushSeconds` |
| L | `BufferSize = _delivery.BufferKilobytes`, `MaximumBuffers = clamp(2*ProcessorCount, 64, 1024)` | `1` (explicit 20 ms flush worker) |

Resolution used for the trial — keep L's buffer sizing, keep P's configurable
timer — produces a tree that:

- compiles the Windows frontend:
  `dotnet build openls -c Release -p:EnableWindowsTargeting=true` → succeeded
  (compile/packaging evidence only, not Windows execution);
- passes `PASS: 153 telemetry checks` + `PASS: 1358 delivery architecture checks`;
- passes `PASS: 4449 policy checks` after the [R-1](#blocking-defects) reference fix.

**Conclusion:** the merge is textually cheap and the union suites pass. The
blocking work is semantic, not conflicts.

## Blocking defects

### R-1 — Phase 3 policy checks do not build as committed

`tests/policy-checks/policy-checks.csproj` at `728bd8b` references only
`../../policy/OpenLs.Policy.csproj`, although `Program.cs` has
`using OpenLs.Telemetry;`. The transitive project reference is not propagated to
the compiler on the tested toolchain: the compiler reference list contains
`OpenLs.Policy.dll` only. Result: `CS0234` for `OpenLs.Telemetry` and `CS0246` for
`IMonotonicClock`.

Adding `<ProjectReference Include="../../telemetry/OpenLs.Telemetry.csproj" />`
makes it build and all 4449 checks pass. This must land with the integration;
until then the "4449 assertions" figure is an unverified branch report. Whether
SDK 10.0.404 masked the problem is unknown — the earlier audit's own rebuild
attempt stalled, so it never observed a pass.

### R-2 — Delivery allowance and confirmation holdback are mutually inconsistent

**Superseded 2026-12-02.** This section preserves the original review finding. R-2
is not a defect under [D-036](./DECISIONS.md#reconciliation-corrections-2026-12-02):
the provisional tolerance and confirmed holdback are independent contracts. Do not
widen the provisional tolerance to match the confirmed holdback.

- `DeliveryOptions.MaximumDeliverySeconds` is validated to `.025 .. 1`
  (`telemetry/TelemetryOptions` equivalents allow `MeasurementDelaySeconds`
  `0 .. 5`).
- `EtwFps`'s default `TelemetryOptions` sets `MeasurementDelaySeconds: 1.25`.

Nothing cross-validates the pair. Consequences:

- A delivery allowance capable of covering the default holdback cannot be
  expressed; constructing `DeliveryMeasurements` with a 1.25 s allowance throws
  `ArgumentOutOfRangeException`.
- At default settings the provisional view is permanently
  `DeliveryUncertain` (its gate is `age <= MaximumDeliverySeconds`).

### R-3 — The confirmed endpoint is a fixed holdback, not a measurement

`MeasurementDelaySeconds` is applied as `end = now - delay` in both the aggregator
and `DeliveryMeasurements`. Explicit 20 ms flushing may reduce *actual* delivery
lateness, but it cannot reduce the confirmed endpoint age. Confirmed evidence is
therefore ~1.25 s old by construction under the shipped defaults, and no amount of
delivery improvement shortens it.

This is the root cause of the response problem below, and it is why explicit
flushing alone does not make the confirmed path usable for protection.

### R-4 — Policy age budget is never related to the confirmation holdback

`PolicySettings.Validate` bounds `MaximumMeasurementAgeSeconds` to `.001 .. 60`
and requires `MaximumRecoveryGapSeconds >= Telemetry.SnapshotSeconds`, but never
relates the age budget to `Telemetry.MeasurementDelaySeconds`. A configuration
that is structurally incapable of ever leaving protective bypass therefore
validates successfully and looks legitimate in a status line.

### R-5 — Freshness gained a silent default for provisional age

L adds `AtRead(snapshot, clock, maximumAgeSeconds, maximumProvisionalAgeSeconds = .1)`.
Phase 3's existing three-argument call compiles unchanged and silently adopts
`0.1 s`. Today it is inert because the policy ignores `Provisional`, but it is an
implicit contract between two independently developed branches. The reconciled
policy must pass the value explicitly, or the policy must be handed a
confirmed-only view type.

### R-6 — Two overlapping flush controls

P exposes `TelemetryOptions.EtwFlushSeconds` (integer `1 .. 60`) for the automatic
`FlushTimer`; L hardcodes `1` and adds `DeliveryOptions.ExplicitFlushMilliseconds`
(`0` disabled, else `10 .. 1000`). With explicit flushing disabled, a 60 s
automatic timer plus a QUERY-only loss check leaves real delivery lateness
unbounded between flushes.

The reconciled rule should be explicit: explicit flushing is the primary path;
the automatic timer is the fallback used when explicit flushing is disabled, and
the two values must be validated together.

### R-7 — Loss/health reports publish confirmed snapshots as a side effect

`DeliveryMeasurements.SetHealth` and `ReportLoss` both call `Publish()`, which
advances the confirmed endpoint. Today this is safe because `Publish` drains
pending events up to the endpoint before publishing, but the ordering is a
non-obvious invariant with no dedicated regression test. Any future change that
reorders the drain would strand pending events and convert them into late events.

## Measured policy-over-collector behaviour

To quantify the reconciliation gap, the merged tree was driven by a scratch
harness (not committed; parameters below) that mirrors the real sample loop:
10 ms drain, 25 ms provisional publication, 100 ms confirmed publication, events
delivered with a fixed delay, 144 target, 60 → 30 native-FPS step at 3000 ms and
recovery at 5000 ms, short window, cap 2.

`MaximumDeliverySeconds` was clamped to `1.0` for the 1250 ms cases as a
harness limitation, not because the provisional tolerance must cover the confirmed
holdback ([R-2 superseded](#r-2--delivery-allowance-and-confirmation-holdback-are-mutually-inconsistent)).
The allowance does not affect confirmed results.

| Confirmed delay | Policy age budget | First generation | Protective bypass after drop | Recovery after step |
|---|---|---|---|---|
| 0 ms | 0.5 s | 1300 ms | 3200 ms (+200 ms) | 6200 ms (+1200 ms) |
| 150 ms | 0.5 s | 1400 ms | 3400 ms (+400 ms) | 6300 ms (+1300 ms) |
| 1250 ms | 0.5 s | never | never (never generated) | never |
| 1250 ms | 2.0 s | 2500 ms | 4500 ms (**+1500 ms**) | 7400 ms (+2400 ms) |

Reading of this table:

- A budget below the confirmation holdback leaves the policy permanently
  bypassed with reason `MeasurementTooOld` — safe, but the feature does nothing.
- Widening the budget buys eligibility and costs ~1.5 s protective latency, far
  outside the `<100 ms` delivery and `~250 ms` protective investigation targets.
- The policy has **no API that accepts provisional telemetry**, so the fast view
  can influence nothing today. The combined subsystem has no protective path
  faster than the confirmed holdback.

## Integration plan

> **Dated correction, 2026-12-02.** The plan below is retained as the original
> review record. Its R-2 clause is superseded by
> [D-036](./DECISIONS.md#reconciliation-corrections-2026-12-02): do not widen the
> provisional tolerance to cover the confirmed holdback. The current corrected
> sequence and protective precedence are in
> [INTEGRATION](../subsystems/INTEGRATION.md#recommended-integration-order).

Ordered, each step independently reviewable. Steps 1–2 are behavior-preserving;
step 3 changes policy contracts and needs its own review.

1. **Land the collector on a reviewed base.** Merge Phase 2, then the age fix, into
   `integration/telemetry-controller` branched from `789e254`'s ancestry; expect
   `PASS: 150`.
2. **Merge L** onto that base. Resolve `Properties()` as described (L buffers,
   P timer) and carry P's `EtwFlushSeconds` option + three bounds assertions.
   Acceptance: telemetry `153`, delivery `1358`, frontend cross-compiles.
3. **Reconcile the policy** (separately reviewed):
   - add the direct telemetry project reference ([R-1](#blocking-defects));
   - introduce an explicit **protective-only** accepted input derived from
     `ProvisionalMeasurement` that can only ever return `Bypass`, never
     `Generating`, and is ignored when confirmed evidence is suitable;
   - replace the silent provisional-age default with an explicit, validated
     parameter or a confirmed-only view type ([R-5](#blocking-defects));
   - cross-validate `MaximumMeasurementAgeSeconds` against
     `MeasurementDelaySeconds + SnapshotSeconds` ([R-4](#blocking-defects));
   - define the flush-control relationship ([R-6](#blocking-defects)) and reconcile
     the allowance/ holdback bounds ([R-2](#blocking-defects));
   - add regression tests for R-7, for "provisional may protect but never
     recover", and for "provisional ignored once confirmed is suitable".
   Acceptance: combined suites pass and the new cases fail on the unmerged trees.
4. **Reconcile the documents**, preserving D-026..D-028 and D-030..D-033 and their
   original run conditions; D-029 stays unused.
5. **Windows capability and delivery acceptance** (Q-001..Q-011, Q-024) before any
   timing default is treated as a budget.
6. **Phase 4** native actuation only after 1–5.

Nothing above authorizes native calls, a capture restart, or a main merge.

## Product operating region (field observation)

The project owner plays *Star Citizen* with Lossless Scaling frame generation
enabled and reports, from ordinary gameplay experience:

- generating a small additional number of frames — on the order of 10–15 — feels
  smooth and responsive;
- once the engine has to approach doubling the native rate, input latency becomes
  extremely noticeable.

Status: **user-reported field observation**. It is not an instrumented latency
measurement; engine version/hash, GPU, driver, display mode, VRR state, native
rate and 1% low behaviour are unrecorded. It must not be promoted to a validated
result. It is nonetheless the clearest available statement of the product's
operating region and is recorded as
[D-035](./DECISIONS.md#product-operating-region-direction-2026-12-02).

Two consequences worth evaluating before defaults are chosen:

- **Express the cap as additional frames, not only as a multiplier.** 10–15 extra
  frames per native frame is roughly `1.17×–1.25×` at 60 native FPS and
  `1.08×–1.13×` at 120. A multiplier-only cap of `2×` is far outside the region the
  owner describes. A candidate parameterization is
  `cap = 1 + maxAdditionalFramesPerNativeFrame`, which stays small across refresh
  rates and makes the intended feel explicit.
- **Treat the output target as a ceiling, not a goal.** Saturation bypass should
  prefer leaving the native rate alone; recovery should not chase the target.

Refines Q-013 (initial defaults) and Q-017 (saturation bypass). It does not
resolve Q-012 (instantaneous enforcement) or Q-024 (delivery feasibility), and it
does not by itself establish any native behaviour.

## Checks not run, and limitations

- No Windows execution: no native engine loading, no ETW attribution or delivery
  measurement, no WGC/DXGI continuity test, no input-latency measurement.
- No SDK 10.0.404 reproduction; `net10.0` targets were executed on the installed
  11.0.0 runtime via roll-forward.
- No native probe or telemetry acceptance runbook was executed.
- The trial merge was not committed and is not a deliverable branch.
- The bridge simulation harness is not committed; its parameters are above so it
  can be recreated, and step 3 of the plan turns it into deterministic tests.
- macOS checks establish neither Windows delivery latency nor GPU performance.

## Next owner and action

Next action: authorize steps 1–2 (behavior-preserving collector integration) as a
separate task, and separately authorize step 3's policy contract change. The
Windows operator path remains blocked on suitable hardware and on the timing
questions above.

Reviewer handoff, affected files and check results are recorded in
[the reconciliation handoff](../history/PROGRESS_ARCHIVE.md#telemetrycontroller-reconciliation-review-2026-12-02).
