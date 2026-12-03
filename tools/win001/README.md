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

For a launcher-only correction that must preserve the already-verified binaries:

```sh
python3 tools/win001/package.py --reuse-tools artifacts/win001-toolkit \
  --output artifacts/win001-toolkit-win001c1 --force \
  --correction-zip artifacts/win001-toolkit-scripts-correction.zip
```

`--reuse-tools` copies the existing `tools/` folder and records its
`binarySourceCommit`; it refuses a package without `PROVENANCE.json`. The
correction ZIP contains all PowerShell scripts, its own manifest and a
`CORRECTION.md` apply procedure; it never contains or deletes `results/`.

The package is self-contained: all 13 tools plus the .NET runtime share one
`tools/` folder (~80 MiB uncompressed, ~35 MiB ZIP). Single-file packaging was
rejected because one self-contained runtime per executable would multiply the
download by roughly ten. There is no .NET runtime requirement on the gaming PC.

## Script design rules

- Windows PowerShell 5.1 compatible (no PS7-only syntax).
- Captured tools run through `Invoke-ToolProcess`: an owned `System.Diagnostics.Process`,
  separate stdout/stderr files, an explicit exit code, and a bounded timeout.
- Never pass an empty `-ArgumentList`; omit the parameter instead.
- Quote arguments with Windows `CommandLineToArgvW` rules (spaces, quotes, trailing
  backslashes, empty arguments).
- Launch only owned processes and stop only those PIDs (and their owned children).
- Refuse to overwrite evidence; one uniquely named directory per run.
- Require a successful native baseline before settings-change trials.
- Never modify the installed engine, engine files, system graphics settings or
  security configuration.
- Keep "desired policy decision" separate from "actual engine behavior".
- Preserve failed/interrupted/unavailable trials.

## Windows-pending validation

The package was built and its managed/Python checks were run on macOS. The first
physical Windows session verified the host and all 13 executables, but the
pre-correction launcher failed in `Invoke-ToolProcess` (empty `-ArgumentList` and a
blank `ExitCode`); direct executable runs returned 0. WIN-001-C1 corrects that
launcher, adds `Test-Launcher.ps1`, and is packaged for a Windows rerun. D3D
presentation, ETW delivery, native ABI/trials, adoption, capture continuity, GPU
cost and the corrected scripts' Windows execution remain pending. See
`docs/reference/WIN001_TOOLKIT.md` for the recorded evidence boundaries.
