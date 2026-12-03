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


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT / "artifacts" / "win001-toolkit")
    parser.add_argument("--no-zip", action="store_true")
    parser.add_argument("--validation", type=Path, default=None,
                        help="optional JSON file with checks performed on the build host")
    parser.add_argument("--force", action="store_true", help="replace an existing package directory")
    args = parser.parse_args()

    output = args.output.resolve()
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
    dotnet_info = run(["dotnet", "--info"]).stdout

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

    total = sum(entry["bytes"] for entry in manifest["files"])
    print(f"Files: {len(manifest['files'])}  uncompressed: {total / (1024 * 1024):.1f} MiB")
    print(f"Source commit: {commit}  branch: {branch}  dirty: {bool(status)}")


if __name__ == "__main__":
    main()
