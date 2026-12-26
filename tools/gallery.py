"""Prepare reviewed public themes, then pin the runtime catalog to their committed tree."""
import argparse
import hashlib
import html
import json
import re
import subprocess
import zipfile
from pathlib import Path
from urllib.parse import quote

import yaml


RAW = "https://raw.githubusercontent.com/Violet-Ever86/Nova-skin-studio"


def label(text):
    # Titles are user-supplied. Keep them inside a single Markdown cell.
    value = html.escape(" ".join(text.split()))
    return re.sub(r"([\\|*`_\[\]~])", r"\\\1", value)


def counts(themes):
    return len(themes), sum(len(t["plugins"]) for t in themes), sum(t["materials"] for t in themes)


def homepage(themes):
    total, plugins, images = counts(themes)
    lines = ["# 星语皮肤工坊 · 社区作品", "",
             f"**{total} 套主题**　·　**{plugins} 款皮肤**　·　**{images} 件素材**", "",
             "点击主题查看预览和下载皮肤。完整素材包可在[工坊](https://github.com/Violet-Ever86/Nova-skin-studio)的「作品库 → 社区作品」获取。", "",
             "| 主题 | 作者 | 皮肤 | 素材 | 版本 |", "| --- | --- | ---: | ---: | --- |"]
    for theme in themes:
        folder = f"skins/{theme['id']}"
        title = label(theme["title"])
        author = label(theme["author"])
        version = label(theme["version"])
        entries = len(theme["plugins"]) or "仅素材"
        lines.append(f"| [{title}]({folder}/) | {author} | {entries} | {theme['materials']} | {version} |")
    lines.extend(["", "使用或改编前，请查看各主题的来源与授权。", ""])
    return "\n".join(lines).encode("utf-8")


def counter(themes):
    # Both app branches reference this generated text, without editing their READMEs on every submission.
    total, plugins, images = counts(themes)
    text = f"{total} 套主题　·　{plugins} 款皮肤　·　{images} 件素材"
    width = 292 + 9 * sum(len(str(v)) - 1 for v in (total, plugins, images))
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="32" role="img" aria-label="{text}">'
            f'<rect width="100%" height="32" rx="6" fill="#E4F4F0"/>'
            f'<text x="50%" y="21" text-anchor="middle" font-family="sans-serif" font-size="14" fill="#065F56">{text}</text>'
            '</svg>\n').encode("utf-8")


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
    check(not folder.is_symlink() and not manifest.is_symlink(), f"Link in {folder}")
    data = json.loads(manifest.read_text(encoding="utf-8-sig"))
    summary = {"id": folder.name}
    for key in ("title", "author", "version", "description", "license", "source"):
        value = data.get(key)
        check(isinstance(value, str) and value.strip(), f"{folder.name}: missing {key}")
        summary[key] = value
    check(summary["author"] != "未署名", f"Missing attribution in {manifest}")
    readme = folder / "README.md"
    check(not readme.is_symlink(), f"Link in {readme}")
    if readme.exists():
        text = readme.read_text(encoding="utf-8")
        # Human-facing download buttons follow the current gallery. The client uses the pinned index.
        for plugin in (folder / "examples").glob("*.novaplugin"):
            rel = plugin.relative_to(folder).as_posix()
            target = f"{RAW}/gallery/skins/{folder.name}/{quote(rel)}"
            pattern = r"\]\((?:https://[^)\s]*/)?(?:" + re.escape(rel) + "|" + re.escape(quote(rel)) + r")\)"
            text = re.sub(pattern, lambda _: f"]({target})", text)
        if prepare:
            readme.write_text(text, encoding="utf-8", newline="\n")
        check(text == readme.read_text(encoding="utf-8"), f"Refresh plugin links in {readme}")
    files, plugins, materials = [], [], []
    examples = {}
    for path in sorted(folder.rglob("*"), key=lambda p: (p.as_posix().casefold(), p.as_posix())):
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
    check(not (root / "skins").is_symlink(), "Linked skins directory")
    used = set()
    themes = [inspect(folder, args.action == "prepare", used) for folder in sorted((root / "skins").iterdir(), key=lambda p: p.name)]
    if args.action != "prepare":
        check(not git(root, "status", "--porcelain", "--untracked-files=all", "--", "skins"),
              "Commit the reviewed theme contents before generating the index")
        rev = git(root, "log", "-1", "--format=%H", "--", "skins").decode().strip()
        check(rev and themes, "Missing published themes")
        tracked = set(git(root, "ls-tree", "-rz", "--name-only", rev, "--", "skins").decode().split("\0"))
        for p in (root / "skins").rglob("*"):
            if p.is_file():
                check(p.relative_to(root).as_posix() in tracked, f"Not committed: {p}")
        files = {"README.md": homepage(themes), "summary.svg": counter(themes),
                 "catalog.json": encode({"schema": 1, "revision": rev, "themes": themes})}
        for name, payload in files.items():
            output = root / name
            check(not output.is_symlink(), f"Link in {output}")
            if args.action == "index":
                output.write_bytes(payload)
            check(output.read_bytes() == payload, f"Stale {name}")
    print(f"{len(themes)} themes, {len(used)} plugins, {sum(t['materials'] for t in themes)} materials")


if __name__ == "__main__":
    main()
