# Native engine and control boundary

**Metadata** — Scope: Lossless Scaling ABI, STA/OLE ownership, capability gates.
Status: current; integrated diagnostic work is on `development`, not on `main`.
Load: native, controller, or settings tasks. Related:
[ARCHITECTURE §2/§5](../reference/ARCHITECTURE.md#2-native-integration-and-capability-boundary),
[PHASE1](../reference/PHASE1.md), [probe runbook](../../experiments/native-fg-probe/README.md),
[README ABI](../../README.md#the-cores-abi), [VALIDATION](./VALIDATION.md).

## What exists

The frontend is a CLI. The native engine owns capture, scaling, interpolation, and
presentation; there is no managed frame loop, texture access, or shader path. The
control path is CLI/hotkey/policy → STA dispatcher/message pump → native settings
and activation → opaque capture/FG/presentation → native status callbacks. ETW is
a separate observation path.

[Native.cs](../../openls/Native.cs) declares eleven Cdecl exports:
`Init`, `UnInit`, `Activate`, `ApplySettings`, `GetForegroundWindowEx`,
`GetAdapterNames`, `GetDisplayNames`, `GetDwmRefreshRate`,
`IsWindowsBuildAtLeast`, `SetDriverSettings`, `SetWindowsSettings`.
`ApplySettings` submits a complete 33-argument profile and returns void. Argument
order, widths, and boolean marshaling are ABI. FG inputs are type, size, mode,
multiplier, target, and flow scale; the profile also carries capture API, sync,
frame latency, queue target, GPU/display, cropping, and `setupPhase`.

The status callback carries status, target HWND, input/output dimensions, resizing,
spatial scale, and an error code. Statuses are off, paused, and active; known
errors are resize failure, large offset, and capture failure. Spatial scale is not
an FG multiplier.

[CoreThread.cs](../../openls/CoreThread.cs) owns one STA thread, OLE
initialization, a Win32 message queue, and serialized native dispatch. Preserve
this owner. Recover thread-local native errors on the thread that made the failing
call.

## Verified limits

- Export verification checks names, not signatures, engine version, ranges, or
  runtime behavior.
- No FPS, applied-settings, GPU-time, queue, or input-latency readback is declared.
- `ApplySettings` returning normally does not acknowledge adoption.
- The multiplier is not verified as an adaptive-mode cap; a float parameter does
  not prove arbitrary fractional support.
- Multiplier one is not proven equivalent to bypass.
- No per-frame bypass, capture-preserving FG toggle, interpolation flush, or
  capture-session identifier is declared.
- `setupPhase` is used as zero; other values are undocumented and must not be
  guessed.
- Native DLL dependencies and callback/worker-thread lifetimes are not inspectable
  from this checkout. `Invoke` can wait indefinitely; shutdown must bound or
  supervise it.
- `GetAdapterNames`, `GetDisplayNames`, and `IsWindowsBuildAtLeast` read state that
  `Init` populates.
- Live target, multiplier, mode, and FG-type adoption plus capture continuity
  remain open (Q-001..Q-011, Q-023 in [DECISIONS](../reference/DECISIONS.md)).

## Diagnostic probe

[experiments/native-fg-probe](../../experiments/native-fg-probe/README.md) links
the ABI, profile, STA owner, hotkey dependency, and manifest unchanged and runs
fresh-session paired trials (target, multiplier, mode, FG off/on, multiplier one)
with no activation between live changes. Baseline, no-op, and explicit-restart
controls are separate. The C9 restart control classifies the intentional
toggle-off from an ordered `status=0 error=0 hwnd=0` callback with an on-STA
pre-stop guard/sequence check instead of rejecting `false` generically; it
rejects every incomplete or contradictory transition, reuses no settlement
grace, and requires the exact target foreground before reactivation. The later C11
three-sample stability observation (C11F label correction) supersedes C10's
single-sample classifier but leaves the original rejection and exit 3 unchanged.
A watchdog bounds native/dispatcher hangs; callback records are queued off the
callback thread and written as JSONL; external raw-QPC present traces are analyzed
separately. It is diagnostic, not production control, and Windows execution of the
C9/C11 corrections is still pending. No accepted capability matrix, settings
adoption, bypass or capture-continuity evidence exists.

## Rules for changes

1. Do not add native calls, arguments, or semantics without engine-scoped evidence.
2. Keep all native work on the STA/OLE/message-pump owner; do not block callbacks.
3. Separate desired settings, last submission, and observed status; do not invent
   readback or acknowledgment.
4. Never substitute a capture restart for FG bypass or call it seamless.
5. Validate complete profiles (finiteness, bounds, integer/enum values, and
   relationships) before submission.
6. Serialize settings/application and invalidate pending work on manual stop,
   target replacement, and shutdown.
7. Record engine version/hash, Windows/GPU/driver/display, capture API, workload,
   and QPC conditions for every native finding.
