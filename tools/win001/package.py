#!/usr/bin/env python3
"""Build the private WIN-001 Windows x64 testing package from this source tree.

Run from any directory:  python3 tools/win001/package.py [--output DIR] [--zip/--no-zip]
                          [--validation checks.json] [--force]

Compiled output and packages stay outside Git (artifacts/ is ignored).
"""
import argparse
import hashlib
import json
import os
import platform
import shutil
import subprocess
import sys
import tempfile
import tempfile
import time
import zipfile
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TOOLKIT = ROOT / "tools" / "win001"
PROJECTS = [
    ("openls", "openls"),
    ("probe", "probe"),
    ("native-fg-probe", "experiments/native-fg-probe"),
    ("native-fg-probe-checks", "experiments/native-fg-probe-checks"),
    ("telemetry-latency", "experiments/telemetry-latency"),
    ("telemetry-perf", "experiments/telemetry-perf"),
    ("policy-simulation", "experiments/policy-simulation"),
    ("policy-observer", "experiments/policy-observer"),
    ("presentation-workload", "experiments/presentation-workload"),
    ("presentation-workload-checks", "experiments/presentation-workload-checks"),
    ("step-marker-checks", "experiments/step-marker-checks"),
    ("telemetry-checks", "tests/telemetry-checks"),
    ("policy-checks", "tests/policy-checks"),
    ("integration-checks", "tests/integration-checks"),
]


def run(command, cwd=None, check=True):
    print("+", " ".join(str(part) for part in command))
    environment = dict(os.environ)
    environment.setdefault("DOTNET_ROLL_FORWARD", "Major")
    completed = subprocess.run(command, cwd=cwd or ROOT, env=environment, text=True,
                               stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if completed.stdout:
        print(completed.stdout.rstrip())
    if check and completed.returncode != 0:
        raise SystemExit(f"command failed ({completed.returncode}): {' '.join(command)}")
    return completed


def git(*arguments):
    return run(["git", *arguments], check=False).stdout.strip()


def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def copy_tree(source, destination, patterns=None):
    source = Path(source)
    destination = Path(destination)
    destination.mkdir(parents=True, exist_ok=True)
    for item in sorted(source.iterdir()):
        if item.is_dir():
            continue
        if patterns and item.name not in patterns:
            continue
        shutil.copy2(item, destination / item.name)


def write_manifest(root, exclude):
    files = []
    for path in sorted(root.rglob("*")):
        if not path.is_file():
            continue
        relative = path.relative_to(root).as_posix()
        if relative in exclude or relative == "MANIFEST.sha256.json" or relative == "MANIFEST.sha256.txt":
            continue
        files.append({"path": relative, "sha256": sha256(path), "bytes": path.stat().st_size})
    manifest = {
        "schema": 1,
        "algorithm": "sha256",
        "generatedUtc": datetime.now(timezone.utc).isoformat(),
        "files": files,
    }
    (root / "MANIFEST.sha256.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    lines = [f"{entry['sha256']}  {entry['path']}" for entry in files]
    (root / "MANIFEST.sha256.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    return manifest


def write_correction_package(archive, commit, binary_commit, version, checks):
    """Write a scripts-only correction ZIP that can be extracted over a package root."""
    staging = Path(tempfile.mkdtemp(prefix="win001-correction-"))
    try:
        scripts = staging / "scripts"
        scripts.mkdir(parents=True)
        for path in sorted((TOOLKIT / "scripts").glob("*.ps1")):
            shutil.copy2(path, scripts / path.name)
        fixtures_source = TOOLKIT / "fixtures"
        if fixtures_source.is_dir():
            shutil.copytree(fixtures_source, staging / "fixtures", dirs_exist_ok=True)
        readme = f"""# WIN-001 script correction {version}

This package contains only the PowerShell launchers. It is for operators who
already have the verified WIN-001 toolkit and do not want to re-download the
~35 MiB binary package. The compiled tools are unchanged.

- Script source commit: `{commit}`
- Binary package source commit: `{binary_commit or "unknown"}`
- Correction checks: {checks}

## Apply

1. Close every running WIN-001 script, probe and workload.
2. Back up the package's `scripts` folder.
3. Extract this ZIP into the package root, replacing `scripts\\*.ps1`.
4. Keep the package's `results` folder. This ZIP never contains or deletes results.
5. Run `Test-Launcher.ps1`, then `Test-Environment.ps1`.

The root `MANIFEST.sha256.json` of an older package will no longer match the
corrected scripts. This correction ZIP has its own `MANIFEST.sha256.json`. For a
clean package-wide manifest, use the complete updated toolkit ZIP instead.

Windows execution of this correction remains required before claiming Windows
compatibility; the checks recorded at build time are macOS/PowerShell 7 evidence.
"""
        (staging / "CORRECTION.md").write_text(readme, encoding="utf-8")
        write_manifest(staging, exclude=set())
        archive = Path(archive)
        if archive.exists():
            archive.unlink()
        with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as bundle:
            for path in sorted(staging.rglob("*")):
                if path.is_file():
                    bundle.write(path, path.relative_to(staging).as_posix())
        print(f"Correction: {archive} ({archive.stat().st_size / 1024:.1f} KiB)")
    finally:
        shutil.rmtree(staging, ignore_errors=True)


def load_manifest(package):
    path = Path(package) / "MANIFEST.sha256.json"
    if not path.is_file():
        raise SystemExit(f"base package has no MANIFEST.sha256.json: {package}")
    data = json.loads(path.read_text(encoding="utf-8"))
    return {entry["path"]: entry for entry in data.get("files", [])}


def write_update_package(archive, package, base_package, commit, binary_commit, checks):
    """Write a ZIP with only files changed relative to a delivered package.

    The ZIP mirrors the package root so it can be extracted over an installation.
    It never contains the results/ tree, so existing diagnostic evidence survives.
    """
    package = Path(package)
    base = load_manifest(base_package)
    current = load_manifest(package)
    changed = []
    for relative, entry in sorted(current.items()):
        if relative.startswith("results/"):
            continue
        previous = base.get(relative)
        if previous is None or previous.get("sha256") != entry.get("sha256"):
            changed.append(relative)
    metadata = ["MANIFEST.sha256.json", "MANIFEST.sha256.txt", "PROVENANCE.json",
                "VALIDATION-BUILD-HOST.json"]
    included = sorted(set(changed) | {name for name in metadata if (package / name).is_file()})
    included = [name for name in included if not name.startswith("results/")]
    if not included:
        raise SystemExit("no package files changed; refusing to write an empty update")

    base_provenance = {}
    base_provenance_path = Path(base_package) / "PROVENANCE.json"
    if base_provenance_path.is_file():
        try:
            base_provenance = json.loads(base_provenance_path.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            base_provenance = {}

    staging = Path(tempfile.mkdtemp(prefix="win001-update-"))
    try:
        for relative in included:
            source = package / relative
            destination = staging / relative
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source, destination)

        readme = f"""# WIN-001 incremental update {checks}

Extract this ZIP over an existing WIN-001 toolkit root. It contains only files
that changed relative to the base package, plus updated manifest and provenance
metadata. The `results\\` folder is never included or deleted.

- Base package source commit: `{base_provenance.get('sourceCommit', 'unknown')}`
- Update source commit: `{commit}`
- Binary source commit: `{binary_commit or 'unknown'}`
- Changed files: {len(changed)}
- Included files (changed + metadata): {len(included)}

## Apply

1. Close every running WIN-001 script, probe, collector and workload.
2. Back up the package folder (or at least `scripts\\` and `tools\\`).
3. Extract this ZIP into the package root, replacing the listed files.
4. Keep `results\\` exactly as it is; this ZIP contains no results paths.
5. Run `scripts\\Test-Launcher.ps1`, then `scripts\\Test-Environment.ps1 -RunGraphicsSmoke`.
6. Run `tools\\presentation-workload.exe --graphics-smoke --seconds 3` and require
   `GRAPHICS_SMOKE=PASS` before starting telemetry or native baselines.

After extraction the package-wide `MANIFEST.sha256.json` matches the updated
toolkit. `UPDATE-MANIFEST.sha256.json` lists only the files in this ZIP.

These are build-host package checks. Windows execution is still required before
claiming runtime compatibility.
"""
        (staging / "UPDATE.md").write_text(readme, encoding="utf-8")
        update_files = []
        for path in sorted(staging.rglob("*")):
            if not path.is_file():
                continue
            relative = path.relative_to(staging).as_posix()
            if relative.startswith("UPDATE-MANIFEST."):
                continue
            update_files.append({"path": relative, "sha256": sha256(path), "bytes": path.stat().st_size})
        update_manifest = {
            "schema": 1,
            "algorithm": "sha256",
            "generatedUtc": datetime.now(timezone.utc).isoformat(),
            "baseSourceCommit": base_provenance.get("sourceCommit"),
            "updateSourceCommit": commit,
            "files": update_files,
        }
        (staging / "UPDATE-MANIFEST.sha256.json").write_text(
            json.dumps(update_manifest, indent=2) + "\n", encoding="utf-8")
        (staging / "UPDATE-MANIFEST.sha256.txt").write_text(
            "\n".join(f"{entry['sha256']}  {entry['path']}" for entry in update_files) + "\n",
            encoding="utf-8")

        archive = Path(archive)
        if archive.exists():
            archive.unlink()
        with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as bundle:
            for path in sorted(staging.rglob("*")):
                if path.is_file():
                    bundle.write(path, path.relative_to(staging).as_posix())
        with zipfile.ZipFile(archive) as bundle:
            names = bundle.namelist()
            if any(name.startswith("results/") for name in names):
                raise SystemExit("refusing to publish an update ZIP containing results/")
        print(f"Update: {archive} ({archive.stat().st_size / 1024:.1f} KiB, {len(included)} files)")
    finally:
        shutil.rmtree(staging, ignore_errors=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT / "artifacts" / "win001-toolkit")
    parser.add_argument("--no-zip", action="store_true")
    parser.add_argument("--validation", type=Path, default=None,
                        help="optional JSON file with checks performed on the build host")
    parser.add_argument("--reuse-tools", type=Path, default=None,
                        help="reuse the verified tools/ folder and PROVENANCE.json from an existing package "
                             "instead of running dotnet publish (for script-only corrections)")
    parser.add_argument("--republish", default="",
                        help="comma-separated project names to rebuild when --reuse-tools is used; "
                             "reused binaries keep their original identity")
    parser.add_argument("--correction-zip", type=Path, default=None,
                        help="also write a scripts-only correction ZIP for an existing package")
    parser.add_argument("--update-zip", type=Path, default=None,
                        help="also write an incremental ZIP containing only files changed since --base-package")
    parser.add_argument("--base-package", type=Path, default=None,
                        help="previously delivered package directory used to compute --update-zip changes")
    parser.add_argument("--force", action="store_true", help="replace an existing package directory")
    parser.add_argument("--label", default="WIN-001",
                        help="human-readable label used in correction/update documentation")
    args = parser.parse_args()

    output = args.output.resolve()
    reuse_root = args.reuse_tools.resolve() if args.reuse_tools else None
    republish_names = [name.strip() for name in (args.republish or "").split(",") if name.strip()]
    if republish_names and not reuse_root:
        raise SystemExit("--republish requires --reuse-tools")
    project_lookup = dict(PROJECTS)
    unknown = [name for name in republish_names if name not in project_lookup]
    if unknown:
        raise SystemExit("unknown --republish project(s): " + ", ".join(unknown))
    if reuse_root and reuse_root == output:
        raise SystemExit("--reuse-tools must point to a different package than --output")
    if output.exists():
        if not args.force:
            raise SystemExit(f"refusing to replace existing package: {output} (use --force)")
        shutil.rmtree(output)
    output.mkdir(parents=True)
    tools = output / "tools"
    tools.mkdir()

    commit = git("rev-parse", "HEAD")
    branch = git("rev-parse", "--abbrev-ref", "HEAD")
    status = git("status", "--porcelain")
    dotnet_info = ("not queried (verified binaries reused)" if reuse_root and not republish_names
                   else run(["dotnet", "--info"]).stdout)

    binary_build = None
    if reuse_root:
        source_tools = reuse_root / "tools"
        if not source_tools.is_dir():
            raise SystemExit(f"reused tools folder not found: {source_tools}")
        provenance_path = reuse_root / "PROVENANCE.json"
        if not provenance_path.is_file():
            raise SystemExit(f"reused package has no PROVENANCE.json: {provenance_path}")
        binary_build = json.loads(provenance_path.read_text(encoding="utf-8"))
        if not binary_build.get("sourceCommit"):
            raise SystemExit("reused package provenance has no sourceCommit; refusing to lose binary identity")
        shutil.copytree(source_tools, tools, dirs_exist_ok=True)
        missing = [name for name, _ in PROJECTS if not (tools / f"{name}.exe").is_file()]
        if missing:
            raise SystemExit(f"reused tools folder is incomplete; missing: {', '.join(missing)}")
        print(f"Reused verified tools from {source_tools}")
        for name in republish_names:
            print(f"\n=== republishing {name}")
            run(["dotnet", "publish", project_lookup[name], "-c", "Release", "-r", "win-x64",
                 "--self-contained", "true", "-p:DebugType=None", "-p:DebugSymbols=false",
                 "--nologo", "-o", str(tools)])
    else:
        for name, project in PROJECTS:
            print(f"\n=== publishing {name}")
            run(["dotnet", "publish", project, "-c", "Release", "-r", "win-x64", "--self-contained", "true",
                 "-p:DebugType=None", "-p:DebugSymbols=false", "--nologo", "-o", str(tools)])

    if any(path.name.lower() == "lossless.dll" for path in tools.rglob("*")):
        raise SystemExit("refusing to package: Lossless.dll was found in the tools folder")
    for pattern in ("*.pdb", "*.user", "*.suo"):
        for path in tools.rglob(pattern):
            path.unlink()

    (output / "scripts").mkdir()
    copy_tree(TOOLKIT / "scripts", output / "scripts")
    fixtures_source = TOOLKIT / "fixtures"
    if fixtures_source.is_dir():
        shutil.copytree(fixtures_source, output / "fixtures", dirs_exist_ok=True)
    (output / "configs").mkdir()
    copy_tree(TOOLKIT / "configs", output / "configs")
    python_dir = output / "python"
    python_dir.mkdir()
    for name in ("analyze.py", "test_analyze.py"):
        shutil.copy2(ROOT / "experiments" / "native-fg-probe" / name, python_dir / name)
    copy_tree(TOOLKIT / "python", python_dir)
    (output / "results").mkdir()
    (output / "results" / "README.txt").write_text(
        "Private WIN-001 evidence lives here. Each script creates a uniquely named run directory.\n"
        "Do not commit or publish raw results without review and sanitization.\n", encoding="utf-8")

    built_at = datetime.now(timezone.utc).isoformat()
    for document in ("START-HERE.md", "QUICK-START.md", "RUNBOOK.md"):
        text = (TOOLKIT / "package-docs" / document).read_text(encoding="utf-8")
        text = text.replace("{{SOURCE_COMMIT}}", commit).replace("{{BUILT_AT}}", built_at)
        (output / document).write_text(text, encoding="utf-8")

    validation = None
    if args.validation and args.validation.exists():
        validation = json.loads(args.validation.read_text(encoding="utf-8"))
        shutil.copy2(args.validation, output / "VALIDATION-BUILD-HOST.json")

    provenance = {
        "schema": 1,
        "kind": "win001-windows-testing-package",
        "sourceRepository": "lafiean/openls",
        "sourceCommit": commit,
        "sourceBranch": branch,
        "workingTreeDirty": bool(status),
        "workingTreeStatus": status.splitlines() if status else [],
        "builtUtc": built_at,
        "publishPerformed": binary_build is None or bool(republish_names),
        "binarySourceCommit": (commit if republish_names else (binary_build or {}).get("sourceCommit", commit)),
        "binaryBuiltUtc": (built_at if republish_names or binary_build is None
                           else (binary_build or {}).get("builtUtc")),
        "binaryProvenance": binary_build,
        "reusedBinarySourceCommit": (binary_build or {}).get("sourceCommit"),
        "republishedProjects": republish_names,
        "republishedBinaryCommit": commit if republish_names else None,
        "binarySourceCommits": {
            name: (commit if binary_build is None or name in republish_names
                   else binary_build.get("sourceCommit"))
            for name, _ in PROJECTS
        },
        "buildHost": {
            "platform": platform.platform(),
            "machine": platform.machine(),
            "python": platform.python_version(),
        },
        "dotnetInfo": dotnet_info,
        "projects": [{"name": name, "project": project} for name, project in PROJECTS],
        "runtime": "self-contained Windows x64 .NET 10; no .NET runtime installation is required",
        "excluded": ["Lossless.dll", "proprietary binaries", "credentials", "raw private diagnostics"],
        "validationOnBuildHost": validation,
        "note": "macOS publishing validates packaging and managed checks only; it does not prove Windows runtime behavior.",
    }
    (output / "PROVENANCE.json").write_text(json.dumps(provenance, indent=2) + "\n", encoding="utf-8")

    manifest = write_manifest(output, exclude=set())
    if args.no_zip:
        print(f"\nPackage: {output}")
    else:
        archive = output.parent / (output.name + ".zip")
        if archive.exists():
            archive.unlink()
        with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as bundle:
            for path in sorted(output.rglob("*")):
                if path.is_file():
                    bundle.write(path, path.relative_to(output.parent).as_posix())
        print(f"\nPackage: {output}")
        print(f"Archive: {archive} ({archive.stat().st_size / (1024 * 1024):.1f} MiB)")

    if args.correction_zip:
        write_correction_package(
            archive=args.correction_zip.resolve(),
            commit=commit,
            binary_commit=(binary_build or {}).get("sourceCommit", commit),
            version=args.label,
            checks="PowerShell 5.1 syntax/command/type analysis, launcher self-test on the build host, "
                   "manifest verification and ZIP integrity",
        )

    if args.update_zip:
        if not args.base_package:
            raise SystemExit("--update-zip requires --base-package")
        reused_commit = (binary_build or {}).get("sourceCommit", commit)
        binary_identity = (f"mixed; republished {', '.join(republish_names)} at {commit}; "
                           f"reused base {reused_commit}") if republish_names else reused_commit
        write_update_package(
            archive=args.update_zip.resolve(),
            package=output,
            base_package=args.base_package.resolve(),
            commit=commit,
            binary_commit=binary_identity,
            checks=args.label,
        )

    total = sum(entry["bytes"] for entry in manifest["files"])
    print(f"Files: {len(manifest['files'])}  uncompressed: {total / (1024 * 1024):.1f} MiB")
    print(f"Source commit: {commit}  branch: {branch}  dirty: {bool(status)}")


if __name__ == "__main__":
    main()
