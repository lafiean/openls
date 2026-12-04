# PHASE4-S2 shadow-log fixtures

These are synthetic, deterministic stand-ins for the `openls.exe` stdout produced
by `--no-auto-fg --fg-shadow`. They contain no machine paths, no engine data and
no real window handles. `HWND 1A2B3C40` is a fixed test identity.

The fixtures exercise the parser and evidence gate in
`scripts/ShadowHarnessCommon.ps1` and the deterministic checks in
`scripts/Test-ShadowHarness.ps1`:

| Fixture | Expected result |
|---|---|
| `stable45.log` | activation, two `Generate` decisions at requested 60.0, manual stop |
| `stable60.log` | activation, one `Bypass` decision with requested `none`, manual stop |
| `drop-recovery.log` | `Generate`, below-floor `Bypass`, recovered `Generate`, manual stop |
| `wrong-target.log` | rejected because the callback/target HWND differs from the workload |
| `adoption-claimed.log` | rejected because a decision claims `adoption=Observed` |
| `submission-claimed.log` | rejected because a decision claims `nativeSubmission=Submitted` and `nativeCapability=Supported` |
| `missing-activation.log` | rejected because no activation callback was logged |
| `truncated-final-line.log` | rejected because the final line has no timestamp |
| `startup-failure.log` | rejected because the core did not initialize |
| `evaluation-failed.log` | rejected because the shadow evaluation failed |
| `missing-manual-stop.log` | rejected when the manual-stop callback is required |

A fixture log is evidence only of parser behavior. It is not Windows runtime
evidence and does not establish engine adoption, output FPS or input latency.
