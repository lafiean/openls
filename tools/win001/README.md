# WIN-001 toolkit source

Maintainer and review entry point for the Windows testing package. Operator
instructions ship inside the package (`package-docs/START-HERE.md`), not here.

## Contents

| Path | Purpose |
|---|---|
| `scripts/` | PowerShell 5.1-compatible launchers (environment, workload, native, telemetry, policy, overhead, results) |
| `configs/` | Controlled workload timelines |
| `python/` | Workload present-summary utility and tests |
| `package-docs/` | START-HERE / QUICK-START / RUNBOOK templates rendered into the package |
| `package.py` | Cross-platform package builder (publish + copy + provenance + manifest + ZIP) |
| `../../experiments/presentation-workload/` | Controlled DXGI workload source |
| `../../experiments/policy-observer/` | Observational policy dry-run source |
| `../../experiments/presentation-workload-checks/` | Portable timeline/config checks |

## Build the package

The build host does not need Windows; the publish target is Windows x64. Output
(`artifacts/`) and `tools/win001/results/` are ignored by Git.

```sh
python3 tools/win001/package.py --force
# optional provenance of the validation actually performed on this host:
python3 tools/win001/package.py --force --validation artifacts/win001-build-validation.json
```

The package is self-contained: all 13 tools plus the .NET runtime share one
`tools/` folder (~80 MiB uncompressed, ~35 MiB ZIP). Single-file packaging was
rejected because one self-contained runtime per executable would multiply the
download by roughly ten. There is no .NET runtime requirement on the gaming PC.

## Script design rules

- Windows PowerShell 5.1 compatible (no PS7-only syntax).
- Launch only owned processes and stop only those PIDs.
- Refuse to overwrite evidence; one uniquely named directory per run.
- Require a successful native baseline before settings-change trials.
- Never modify the installed engine, engine files, system graphics settings or
  security configuration.
- Keep "desired policy decision" separate from "actual engine behavior".
- Preserve failed/interrupted/unavailable trials.

## Windows-pending validation

The package was built and its managed/Python checks were run on macOS. D3D11
presentation, ETW delivery, native ABI/trials, adoption, capture continuity, GPU
cost and every PowerShell script's Windows execution remain pending. See
`docs/reference/WIN001_TOOLKIT.md` for the recorded evidence boundaries.
