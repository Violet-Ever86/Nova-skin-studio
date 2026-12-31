"""Prepare one local, staged Nova theme PR per candidate. Never publish or use a GitHub credential."""

import argparse
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

# Review changes to the official tools before updating the accepted base.
BASE = "3b355f06283836aaa0b0e2696178487ee5fa2561"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    with path.open("rb") as stream:
        h = hashlib.sha256()
        for block in iter(lambda: stream.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def run(root, *command):
    # The intake script starts a second Python interpreter for the registry builder.
    env = dict(os.environ, PYTHONUTF8="1", PYTHONIOENCODING="utf-8", PYTHONDONTWRITEBYTECODE="1")
    result = subprocess.run(command, cwd=root, env=env, capture_output=True, encoding="utf-8", errors="replace")
    if result.returncode:
        raise ValueError((result.stdout + result.stderr)[-3000:])
    return result.stdout.strip()


def git(root, *args):
    return run(root, "git", "-c", "core.autocrlf=false", *args)


def read_json(path):
    require(path.is_file() and not path.is_symlink() and path.stat().st_size < 8 << 20, f"Invalid manifest {path}")
    return json.loads(path.read_text(encoding="utf-8-sig"))


# Permit registry/content updates while pinning the complete executable script tree.
SCRIPTS = "12485ffcc556222e0c05d5a1a9574cc7ed70fa64"


def prepare(base, folder, job, output, *, revision=BASE, update_from=None, relay=False):
    pid = job["id"]
    require(re.fullmatch(r"[a-z0-9_-]{1,64}", pid), "Invalid plugin ID")
    candidate = folder / (pid + ".novaplugin")
    require(not candidate.is_symlink() and candidate.is_file() and 0 < candidate.stat().st_size <= 12 << 20,
            f"Invalid candidate {pid}")
    require(not (output / pid).exists(), f"Output already exists for {pid}")
    with tempfile.TemporaryDirectory(dir=output) as tmp:
        scratch = Path(tmp)
        pkg = scratch / "theme.novaplugin"
        pkg.write_bytes(candidate.read_bytes())
        require(digest(pkg) == job["sha256"], f"Candidate changed: {pid}")

        # Neither the working files of the supplied clone nor the theme supply executable code.
        tree = scratch / "review"
        git(scratch, "clone", "--no-checkout", "--no-local", "--quiet", str(base), str(tree))
        git(tree, "remote", "remove", "origin")
        require(re.fullmatch("[a-f0-9]{40}", revision) and
                git(tree, "rev-parse", revision + ":scripts") == SCRIPTS, "Review upstream scripts before building")
        git(tree, "checkout", "--quiet", "-b", "studio/" + pid, revision)
        if relay:
            current = [p for p in read_json(tree / "registry.json")["plugins"] if p["id"] == pid]
            if current:
                require(len(current) == 1 and current[0]["type"] == "theme" and not current[0].get("download_url")
                        and update_from and current[0]["sha256"] == update_from,
                        "Existing ID: verify ownership and pass the current package hash with --update-from")
            else:
                require(not update_from and not (tree / "plugins" / pid).exists(), "Unexpected update target")
        python = (sys.executable, "-I", "-X", "utf8", "-B")
        ingest = (*python, "scripts/ingest_submission.py", "local", "--file", str(pkg),
                  "--report", str(scratch / "report.md"), "--meta", str(scratch / "meta.json"))
        run(tree, *ingest, "--dry-run")
        meta = read_json(scratch / "meta.json")
        require(meta["type"] == "theme" and meta["id"] == pid and meta["version"] == job["version"]
                and meta["sha256"] == job["sha256"], "Expected the reviewed theme, version and bytes")
        old = read_json(tree / "registry.json")["plugins"]
        require(all(p["type"] == "theme" for p in old if p["id"] == pid), "Existing ID belongs to another type")
        run(tree, *ingest)
        # Windows Python uses CRLF for these two generated text files. Match upstream Linux
        # byte-for-byte without changing the submitted payload (its file hashes must survive).
        source = tree / "plugins" / pid / "manifest.yaml"
        if b"\r\n" in source.read_bytes():
            source.write_bytes(source.read_bytes().replace(b"\r\n", b"\n"))
            run(tree, *python, "scripts/build_registry.py")
        registry = tree / "registry.json"
        registry.write_bytes(registry.read_bytes().replace(b"\r\n", b"\n"))
        run(tree, *python, "scripts/build_registry.py", "--check")
        new = read_json(tree / "registry.json")["plugins"]
        require([p for p in old if p["id"] != pid] == [p for p in new if p["id"] != pid], "Unexpected registry changes")
        dist = f"dist/{pid}.novaplugin"
        require(any(p["id"] == pid and p["version"] == job["version"] and p["sha256"] == digest(tree / dist)
                    and p["package"] == dist and not p.get("download_url")
                    for p in new), "Rebuilt plugin is missing from registry")
        git(tree, "add", "-A", "--", ".")
        changed = git(tree, "diff", "--cached", "--no-renames", "--name-only", "-z").strip("\0").split("\0")
        require({"registry.json", dist}.issubset(changed) and any(p.startswith(f"plugins/{pid}/") for p in changed)
                and all(p in ("registry.json", dist) or p.startswith(f"plugins/{pid}/") for p in changed),
                f"Unexpected staged files: {changed}")
        tree.rename(output / pid)
        print(f"{pid} {job['version']} - {len(changed)} files staged")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("repository", type=Path, help="Trusted local clone of nova-ime/nova-plugins")
    parser.add_argument("bundle", type=Path, help="Community ZIP with a sibling .official directory")
    parser.add_argument("output", type=Path, help="New local output directory")
    args = parser.parse_args()
    base, bundle, output = (p.resolve() for p in (args.repository, args.bundle, args.output))
    folder = bundle.with_suffix(".official")
    require(git(base, "rev-parse", "HEAD") == BASE, "Review and update the pinned official version before preparing PRs")
    require(not folder.is_symlink() and bundle.suffix.lower() == ".zip", "Expected a local community ZIP")
    manifest = read_json(folder / "submission.json")
    require(manifest["schema"] in (1, 2) and manifest["communitySha256"] == digest(bundle), "Community snapshot changed")
    jobs = manifest["plugins"]
    if manifest["schema"] == 2:
        require(manifest.get("authorized") is True and manifest.get("official") is True, "Missing official consent")
    require(jobs and len({j["id"] for j in jobs}) == len(jobs), "Missing or duplicate plugins")
    output.mkdir(parents=True, exist_ok=False)
    failures = 0
    for job in jobs:
        try:
            prepare(base, folder, job, output)
        except (OSError, KeyError, ValueError, TypeError) as exc:
            print(f"{job.get('id')}: {exc}", file=sys.stderr)
            failures += 1
    return int(failures != 0)


if __name__ == "__main__":
    sys.exit(main())
