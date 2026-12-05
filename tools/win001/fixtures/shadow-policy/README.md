# PHASE4-S2 shadow-log fixtures

These are synthetic, deterministic stand-ins for the `openls.exe` stdout produced
by `--no-auto-fg --fg-shadow --fps-line 1000`. They contain no machine paths, no
engine data and no real window handles. `HWND 1A2B3C40` is a fixed test identity.
The field layout follows `ShadowPolicyHost.EvaluateOnce`: `epoch`, `target`,
`intent`, `policy=<mode>/<reason>`, `requestedOutputFps`, `suitable`,
`provisionalFresh`, `callbackIdentity`, `nativeCapability`, `nativeSubmission`
and `adoption`. Decision lines before activation are expected and are not
accepted as post-activation evidence.

The fixtures exercise the parser and evidence gate in
`scripts/ShadowHarnessCommon.ps1` and the deterministic checks in
`scripts/Test-ShadowHarness.ps1`:

| Fixture | Expected result |
|---|---|
| `stable45.log` | pre-activation Stopped; RecoveryPending, MinimumDwell, then a terminal `Generating/Generating` request of 60.0 after 20s; manual stop |
| `stable60.log` | terminal `Bypassed/NativeSufficient` with requested `none`; manual stop |
| `drop-recovery.log` | baseline `NativeSufficient`, `BelowNativeFloor`, recovered `NativeSufficient`; manual stop |
| `wrong-target.log` | rejected because the activation callback HWND differs from the workload |
| `wrong-decision-target.log` | rejected because a Running decision targets another HWND |
| `adoption-claimed.log` | rejected because a decision claims `adoption=Observed` |
| `submission-claimed.log` | rejected because a decision claims `nativeSubmission=Submitted` and `nativeCapability=Supported` |
| `legacy-enabled.log` | rejected because the startup marker says legacy AutoFrameGen remains enabled |
| `missing-legacy-disabled.log` | rejected because the legacy AutoFrameGen-disabled marker is absent |
| `missing-activation.log` | rejected because no activation callback was logged |
| `truncated-final-line.log` | rejected because the final line has no timestamp |
| `startup-failure.log` | rejected because the core did not initialize |
| `evaluation-failed.log` | rejected because the shadow evaluation failed |
| `missing-manual-stop.log` | rejected when the manual-stop callback is required |
| `preactivation-stop.log` | rejected because a status=0 callback before activation is not manual-stop evidence |
| `stale-epoch-stop.log` | rejected because the post-stop Stopped decision keeps the activation epoch |
| `post-stop-running.log` | rejected because a Running decision follows Stopped |
| `incorrect-policy.log` | rejected because stable45 evidence claims NativeSufficient instead of the 60.0 request |
| `early-generation.log` | rejected because Generating appears before the 20s dwell |
| `terminal-regression.log` | rejected because a `Bypassed/ProvisionalProtection` Running decision follows the terminal `Generating` state inside the monitored hold |
| `telemetry-unavailable.log` | rejected because every post-activation reading logs `native n/a` with `Stopped`/`TraceFailure`/`TargetExited` telemetry; unavailable telemetry is not zero FPS |
| `telemetry-stale.log` | rejected because `Running/Stale/Stale` readings are not healthy, even though numeric rates are present |
| `foreign-process-attribution.log` | rejected because the reading PID matches but the logged process name is not the workload process |
| `initial-warmup-then-valid.log` | accepted because a bounded `Running/Warmup/Warmup` prefix precedes the first `Running/Valid/Valid` sample and every post-readiness reading stays healthy |
| `post-readiness-loss.log` | rejected because a `Running/Stale/Stale` reading appears after the first valid sample |
| `warmup-never-valid.log` | rejected because the warm-up never becomes valid and exceeds the reading allowance |

The four robustness fixtures back the harness-hardening checks: terminal
persistence is monitored across the whole post-terminal hold (a late regression
fails), and FPS evidence must be available, healthy and attributed to the
workload process. `ShadowHarnessCommon.ps1` treats an unavailable or stale
reading as a failed measurement condition, never as zero measured FPS. A
contiguous `Running/Warmup/Warmup` prefix before the first valid sample is
allowed only within bounded reading and elapsed-time allowances; any
post-readiness loss, never-valid run or allowance overrun still fails, and the
allowance never suppresses identity or attribution checks.

A fixture log is evidence only of parser behavior. It is not Windows runtime
evidence and does not establish engine adoption, output FPS or input latency.
