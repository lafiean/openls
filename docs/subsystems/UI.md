# UI and future product surface

**Metadata** — Scope: user interface architecture. Status: proposed; no GUI
exists. Load: UI/product-surface tasks. Related: [ROADMAP](../reference/ROADMAP.md),
[DECISIONS](../reference/DECISIONS.md), [CONFIGURATION](./CONFIGURATION.md).

## Current surface

openls is a console CLI. It reports on stdout and uses a global hotkey and optional
`--fps-line` console output. There is no GUI, tray icon, hidden console, settings
window, network service, or configuration file. `--minimized` only affects the
console window; startup registration adds it automatically.

User-visible status today includes engine/export load, Windows build and refresh,
adapters/displays, ETW state, auto-FG mode, hotkey engine, default profile,
scaling status, and real/generated/effective FPS. Desired versus observed settings
are not distinguished; status callbacks cannot confirm adopted FG configuration.

## Proposed directions (not implemented)

From [ROADMAP](../reference/ROADMAP.md) and the README roadmap:

- Profile persistence and multiple profiles, with `Settings.xml` compatibility.
- Tray icon and a hidden rather than minimized console at sign-in.
- A small local runtime control surface with validated atomic snapshots.
- Status reporting for desired state, last submission, telemetry health,
  transition reason, and errors.
- No unsolicited network service and no large dependency without a recorded
  tradeoff.

Any UI that changes settings must respect the controller/native contracts:
serialized application, manual-stop precedence, no implicit capture restart, and
no claim of seamless bypass or confirmed adoption without evidence.

## Change rules

1. Do not add a GUI to satisfy the feature before the controller/native gates
   exist.
2. Keep the console interface scriptable and preserve existing flags and exit
   behavior unless a documented migration is approved.
3. Keep generated/displayed FPS distinct from synthetic-frame counts.
4. Treat UI state as a projection of desired/submitted/observed state, not as
   native acknowledgment.
