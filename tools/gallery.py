"""Prepare reviewed public themes, then pin the runtime catalog to their committed tree."""
import argparse
import hashlib
import json
import re
import subprocess
import zipfile
from pathlib import Path

import yaml


def encode(data):
    return (json.dumps(data, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


def git(root, *args):
    return subprocess.check_output(["git", "-C", str(root), *args])


def check(ok, message):
    if not ok:
        raise ValueError(message)


def asset(folder, path):
    return {"path": path.relative_to(folder).as_posix(), "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}


def inspect(folder, prepare, used):
    check(re.fullmatch(r"[a-z0-9][a-z0-9_-]{0,63}", folder.name), f"Invalid theme id {folder}")
    manifest = folder / "theme.json"
    data = json.loads(manifest.read_text(encoding="utf-8-sig"))
    summary = {"id": folder.name}
    for key in ("title", "author", "version", "description", "license", "source"):
        value = data.get(key)
        check(isinstance(value, str) and value.strip(), f"{folder.name}: missing {key}")
        summary[key] = value
    check(summary["author"] != "未署名", f"Missing attribution in {manifest}")
    files, plugins, materials = [], [], []
    examples = {}
    for path in sorted(folder.rglob("*")):
        rel = path.relative_to(folder).as_posix()
        check(not path.is_symlink() and ".nova" not in path.parts, f"Private file or link {path}")
        if path.is_dir() or path == manifest:
            continue
        if rel == "examples/.gitkeep" and not path.stat().st_size:
            continue
        ext = path.suffix.lower()
        if rel.startswith("materials/") or (rel.startswith("references/") and rel != "references/README.md"):
            check(ext in (".png", ".gif", ".jpg", ".jpeg", ".webp"), f"Unexpected image type {path}")
            if rel.startswith("references/"):
                # Reviewed reference sheets may be visible on GitHub, but never auto-bundle original artwork.
                check((folder / "references/README.md").is_file(), f"Missing reference credits for {path}")
                continue
            materials.append(asset(folder, path))
        elif path.parent == folder / "examples":
            if ext == ".novaplugin":
                with zipfile.ZipFile(path) as z:
                    check(z.getinfo("manifest.yaml").file_size <= 256 * 1024, "Manifest too large")
                    meta = yaml.load(z.read("manifest.yaml"), Loader=yaml.BaseLoader)
                pid = meta["id"]
                check(meta["type"] == "theme" and pid not in used, f"Invalid or duplicate plugin {pid}")
                used.add(pid)
                examples[rel] = pid
                plugins.append({"id": pid, "title": meta["name"], "version": meta["version"],
                                "file": asset(folder, path), "preview": asset(folder, path.with_suffix(".png"))})
            else:
                check(ext == ".png" and path.with_suffix(".novaplugin").is_file(), f"Unpaired preview {path}")
        else:
            check(rel in ("README.md", "references/README.md"), f"Unexpected public file {path}")
        files.append(asset(folder, path))
    check(materials or plugins, f"Empty theme {folder}")
    data.update(id=folder.name, examples=examples, files=files)
    canonical = encode(data)
    if prepare:
        manifest.write_bytes(canonical)
    check(manifest.read_bytes() == canonical, f"Run prepare and commit {manifest} first")
    return dict(summary, materials=len(materials), plugins=plugins,
                cover=plugins[0]["preview"] if plugins else materials[0],
                manifestSha256=hashlib.sha256(canonical).hexdigest())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["prepare", "index", "check"])
    parser.add_argument("root", type=Path)
    args = parser.parse_args()
    root = args.root.resolve()
    check(git(root, "branch", "--show-current").strip() == b"gallery", "Use the gallery worktree")
    used = set()
    themes = [inspect(folder, args.action == "prepare", used) for folder in sorted((root / "skins").iterdir())]
    if args.action != "prepare":
        check(not git(root, "status", "--porcelain", "--untracked-files=all", "--", "skins"),
              "Commit the reviewed theme contents before generating the index")
        rev = git(root, "log", "-1", "--format=%H", "--", "skins").decode().strip()
        check(rev and themes, "Missing published themes")
        tracked = set(git(root, "ls-tree", "-rz", "--name-only", rev, "--", "skins").decode().split("\0"))
        for p in (root / "skins").rglob("*"):
            if p.is_file():
                check(p.relative_to(root).as_posix() in tracked, f"Not committed: {p}")
        payload = encode({"schema": 1, "revision": rev, "themes": themes})
        catalog = root / "catalog.json"
        if args.action == "index":
            catalog.write_bytes(payload)
        check(catalog.read_bytes() == payload, "Stale catalog")
    print(f"{len(themes)} themes, {len(used)} plugins, {sum(t['materials'] for t in themes)} materials")


if __name__ == "__main__":
    main()
