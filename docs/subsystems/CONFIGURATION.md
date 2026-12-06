# Configuration and profile subsystem

**Metadata** — Scope: CLI, profile mapping, settings validation, runtime control.
Status: current main + proposed Phase 5. Load: configuration/profile tasks.
Related: [ARCHITECTURE §6](../reference/ARCHITECTURE.md#6-runtime-configuration),
[README options](../../README.md#options), [ROADMAP Phase 5](../reference/ROADMAP.md),
[NATIVE_ENGINE](./NATIVE_ENGINE.md).

## Current behavior

CLI arguments are parsed once at startup. There is no live command channel,
settings watcher, persisted profile store, IPC, or reload. Controller options are
immutable after construction; automatic changes mutate the profile. Startup
registration persists only the executable command line in the per-user Run key.

The applied profile is the application's stock default with one change, the
capture API: x1.5 scale, fullscreen fit, scaling type off, LSFG3 adaptive to 144
with x2 fixed fallback, sync default, G-Sync on, WGC capture, FPS counter on,
GPU/display 0, `MaxFrameLatency = 3`, `QueueTarget = 1`. The last two are
configuration inputs; their native meaning and latency effect are unverified.

Relevant flags: `--dll`, `--hotkey`, `--capture`, `--install-startup`,
`--uninstall-startup`, `--minimized`, `--probe`, `--toggle-once`, `--self-test`,
`--diagnose`, `--fps-line`, `--fps-dump`, `--fps-window`, `--auto-fg`/
`--no-auto-fg`, `--fg-target`, `--fg-threshold`, `--fg-fixed`,
`--no-fg-auto-fixed`, `--fg-band`, `--fg-dwell`. Semantics and defaults:
[README options](../../README.md#options).

Source-verified defects and gaps:

- Parsed `--fg-target` is not applied to the initial profile; it reaches the
  profile only on a later transition back to adaptive. It can remain unapplied,
  including when automation is disabled.
- Fixed x2/x3 is not recalculated while the controller stays fixed.
- `--no-auto-fg` disables automatic selection, not frame generation.
- Target, band, dwell, and FPS window lack comprehensive finite/range checks; some
  integer options truncate floats before validation; there is no coherent
  cross-setting validation. The integrated collector on `development` validates
  `--fps-window` as finite `0.1..30` at startup; the other options remain
  unguarded.
- `--fps-window` is retained for the long telemetry window, but there is no
  runtime interface for the newer policy/telemetry options. `DeliveryOptions`
  (flush, drain, provisional cadence, delivery tolerance, buffers, diagnostics)
  is programmatic only; no CLI flag or settings file is added.

## Proposed Phase 5 contract

- Consolidate defaults and fix initial target propagation.
- Reject nonfinite, out-of-range, fractional-integer, and contradictory inputs.
- Publish complete immutable settings snapshots atomically.
- Choose a small runtime mechanism in a recorded decision; no unsolicited network
  service or large dependency.
- Apply policy changes without restarting capture; classify backend/GPU/display
  changes separately from verified capabilities.
- Preserve launch compatibility or document migration.
- Report desired state, last submission, telemetry health, transition reasons, and
  errors; keep output FPS distinct from synthetic-frame count.
- Validate startup settings before first activation; invalid changes leave the
  last valid settings intact.

Phase 3's `PolicySettings`/`TelemetryOptions` are programmatic experiment inputs,
not a shipped runtime interface. Fractional caps and timing values are managed
safety bounds, not accepted native ranges. No CLI flag or settings file is added
by the unmerged policy.

## Change rules

1. Validate a complete snapshot, including relationships and units, before apply.
2. Publish atomically and evaluate on the serialized controller context.
3. Never restart capture implicitly for a policy-only change.
4. Keep user intent, desired settings, last submission, and observed status
   separate.
5. Update user-facing help and README when shipped behavior changes.
