"""Prepare reviewed public themes, then pin the runtime catalog to their committed tree."""
import argparse
import hashlib
import html
import json
import re
import struct
import subprocess
from pathlib import Path


EFFECT_PATH = re.compile(r"examples/[^/]+/effects/(motion|focus|stage)\.novafx")
EFFECT_LIMITS = {"motion": 4 << 20, "focus": 4 << 20, "stage": 16 << 10}
COMPONENT_SLOTS = {"preedit_skin", "candidates_skin", "chip_skin", "chip_blue_skin",
                   "chip_purple_skin", "chip_orange_skin", "chip_green_skin", "chip_focus_skin"}
PANEL_OPTIONS = {"mode": ("segmented", "classic", "horizontal", "input_box"),
                 "candidateDirection": ("vertical", "horizontal"), "candidateContainer": ("pills", "card"),
                 "highlight": ("fill", "indicator", "border", "text"), "labelFormat": ("plain", "dot", "none"),
                 "chipFill": ("solid", "none", "tint")}


def label(text):
    # Titles are user-supplied. Keep them inside a single Markdown cell.
    value = html.escape(" ".join(text.split()))
    return re.sub(r"([\\|*`_\[\]~])", r"\\\1", value)


def counts(themes):
    return len(themes), sum(len(t["examples"]) for t in themes), sum(t["materials"] for t in themes)


def homepage(themes):
    total, examples, images = counts(themes)
    lines = ["# 星语皮肤工坊 · 社区作品", "",
             f"**{total} 套主题**　·　**{examples} 个案例**　·　**{images} 件素材**", "",
             "在工坊创造，在社区分享，在星语相遇。", "",
             "在[工坊](https://github.com/Violet-Ever86/Nova-skin-studio)获取创作素材，在 [Nova 官方插件市场](https://github.com/nova-ime/nova-plugins)安装已上架的皮肤。", "",
             "| 主题 | 作者 | 案例 | 素材 | 版本 |", "| --- | --- | ---: | ---: | --- |"]
    for theme in themes:
        folder = f"skins/{theme['id']}"
        title = label(theme["title"])
        author = label(theme["author"])
        version = label(theme["version"])
        entries = len(theme["examples"]) or "仅素材"
        lines.append(f"| [{title}]({folder}/) | {author} | {entries} | {theme['materials']} | {version} |")
    lines.extend(["", "使用或改编前，请查看各主题的来源与授权。", ""])
    return "\n".join(lines).encode("utf-8")


def counter(themes):
    # Both app branches reference this generated text, without editing their READMEs on every submission.
    total, examples, images = counts(themes)
    text = f"{total} 套主题　·　{examples} 个案例　·　{images} 件素材"
    width = 292 + 9 * sum(len(str(v)) - 1 for v in (total, examples, images))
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


def unique_fields(pairs):
    check(len({k.casefold() for k, _ in pairs}) == len(pairs), "JSON 有重复字段")
    return dict(pairs)


def asset(folder, path):
    return {"path": path.relative_to(folder).as_posix(), "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}


def check_image(path):
    with path.open("rb") as f:
        head = f.read(12)
    ext = path.suffix.lower()
    valid = {
        ".png": head.startswith(b"\x89PNG\r\n\x1a\n"),
        ".jpg": head.startswith(b"\xff\xd8\xff"),
        ".jpeg": head.startswith(b"\xff\xd8\xff"),
        ".gif": head.startswith((b"GIF87a", b"GIF89a")),
        ".webp": head[:4] == b"RIFF" and head[8:12] == b"WEBP",
    }
    check(valid.get(ext) and path.stat().st_size <= 64 << 20, f"Invalid image {path}")


def png_size(header, edge, where):
    check(len(header) >= 33 and header.startswith(b"\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR"), f"Invalid PNG {where}")
    w, h = struct.unpack_from(">II", header, 16)
    check(0 < w <= edge and 0 < h <= edge and w * h <= 4194304, f"Oversized or empty PNG {where}")
    return w, h


def check_effect(path, role):
    """Bound the public file before decoding. The editor also runs the native semantic checks."""
    check(0 < path.stat().st_size <= EFFECT_LIMITS[role], f"Invalid effect size {path}")
    data = path.read_bytes()

    def positive(token):
        # Native readers accept leading zeroes. Bound significant digits before Python's int conversion.
        digits = token.lstrip(b"0")
        check(1 <= len(digits) <= 7 and digits.isdigit(), f"Invalid positive effect value {path}")
        return int(digits)

    if role == "stage":
        lines = data.replace(b"\r\n", b"\n").removesuffix(b"\n").split(b"\n")
        check(3 <= len(lines) <= 34 and lines[0] == b"NOVASTAGE 1" and
              re.fullmatch(rb"height +[0-9]+", lines[1]) and positive(lines[1].split()[1]) <= 512,
              f"Invalid stage header {path}")
        for line in lines[2:]:
            check(re.fullmatch(rb"(image|blink|gather|pulse|halo|meter|wake|wave|emit|sparkle|ripple)"
                               rb"( +-?[0-9]+){1,9}", line), f"Invalid stage instruction {path}")
        return None

    split = data.find(b"\n\n", 0, 16 << 10)
    check(split > 0 and data.startswith(b"NOVAFX 1\n"), f"Invalid NOVAFX header {path}")
    fields = {}
    for line in data[:split].split(b"\n")[1:]:
        key, _, value = line.partition(b"=")
        check(key not in fields and key in (b"anchor", b"columns", b"durations", b"width", b"plays",
              b"idle_from", b"idle_ms", b"cover", b"travel_ms", b"band_height", b"viewport", b"target") and
              re.fullmatch(rb"[a-z_]+|[0-9]+(?:,[0-9]+)*", value), f"Invalid NOVAFX field {path}")
        fields[key] = value
    anchors = (b"background", b"left", b"right") if role == "motion" else (b"stamp", b"glide", b"flight")
    check(fields.get(b"anchor") in anchors, f"Wrong effect anchor {path}")
    if b"target" in fields:
        check(fields[b"target"] == b"current" if role == "focus" else
              fields[b"anchor"] == b"background" and fields[b"target"] in (b"main_row", b"candidate_list"),
              f"Wrong effect target {path}")
    durations = fields.get(b"durations", b"").split(b",")
    cols = positive(fields.get(b"columns", b""))
    check(cols <= len(durations) <= 2048 and sum(map(positive, durations)) <= 3600000,
          f"Invalid effect timeline {path}")
    atlas = data[split+2:]
    w, h = png_size(atlas, 4096, path)
    rows = (len(durations) + cols - 1) // cols
    check(w % cols == h % rows == 0 and atlas[24:29] in (b"\x08\x02\0\0\0", b"\x08\x06\0\0\0"),
          f"Invalid atlas layout {path}")
    # Match nova-ui's single RGB/RGBA PNG envelope. Reject extra frames, profiles and trailing bytes.
    offset, pixels = 33, False
    while offset + 12 <= len(atlas):
        size, chunk = struct.unpack_from(">I4s", atlas, offset)
        offset += 12 + size
        if chunk == b"IEND":
            if pixels and size == 0 and offset == len(atlas):
                return atlas
            break
        if chunk == b"IDAT":
            pixels |= size != 0
        else:
            check(chunk in (b"sRGB", b"gAMA", b"cHRM", b"pHYs") and size <= 32, f"Invalid PNG chunk {path}")
    raise ValueError(f"Invalid effect atlas {path}")


def check_panel(panel):
    check(isinstance(panel, dict) and panel.keys() <= PANEL_OPTIONS.keys() | {"itemGap", "chipBorder", "cardBorder"},
          "Invalid panel fields")
    for key, options in PANEL_OPTIONS.items():
        check(key not in panel or panel[key] in options, f"Invalid panel option {key}")
    gap = panel.get("itemGap")
    check(gap is None or type(gap) is int and 0 <= gap <= 24, "Invalid panel item gap")
    for key in ("chipBorder", "cardBorder"):
        value = panel.get(key, 0)
        check(type(value) in (float, int) and 0 <= value <= 4 and (2 * value) % 1 == 0, f"Invalid panel {key}")


def check_components(folder, doc, images):
    parts = doc.get("components", {})
    check(isinstance(parts, dict) and parts.keys() <= COMPONENT_SLOTS, "Invalid component slots")
    check(type(doc.get("skinVersion", 1)) is int and doc.get("skinVersion", 1) in (1, 2), "Invalid skin version")
    if "frameless" in doc:
        frame = doc["frameless"]
        check(not doc.get("frame") and parts and isinstance(frame, dict) and not frame.get("asset")
              and not frame.get("slice") and not any(frame.get("corner", [])), "Invalid frameless geometry")
    for slot, part in parts.items():
        check(isinstance(part, dict) and set(part) == {"asset", "slice", "padding", "opacity"}
              and isinstance(part["asset"], str) and part["asset"] in images and
              type(part["opacity"]) is int and 0 <= part["opacity"] <= 100, f"Invalid component {slot}")
        for key, limit in (("slice", 2048), ("padding", 256)):
            box = part[key]
            check(isinstance(box, list) and len(box) == 4 and all(type(v) is int and 0 <= v <= limit for v in box),
                  f"Invalid component {key} {slot}")
        with (folder / images[part["asset"]]).open("rb") as f:
            w, h = png_size(f.read(33), 2048, slot)
        left, top, right, bottom = part["slice"]
        check(left + right < w and top + bottom < h, f"Invalid component cuts {slot}")


def check_submission(data, entries, community_only=frozenset()):
    if "submission" not in data:
        return
    receipt = data["submission"]
    check(set(receipt) == {"schema", "communitySha256", "githubUserId", "authorized", "official", "plugins"}
          and receipt["schema"] == 2 and receipt["authorized"] is True
          and type(receipt["githubUserId"]) is int and receipt["githubUserId"] > 0
          and re.fullmatch("[0-9a-f]{64}", receipt["communitySha256"]), "Invalid submission")
    jobs = receipt["plugins"]
    check(type(jobs) is list and receipt["official"] is bool(jobs), "Invalid official consent")
    if jobs:
        versions = {e["id"]: e["version"] for e in entries}
        check(all(isinstance(j, dict) and isinstance(j.get("id"), str) for j in jobs), "Invalid recipe")
        selected = {j["id"] for j in jobs}
        check(len(selected) == len(jobs) and selected <= versions.keys(), "Duplicate or unknown plugin")
        check(selected.isdisjoint(community_only), "V2 案例暂时仅支持社区投稿，不能提交官方代投")
        for job in jobs:
            check(set(job) - {"description", "preserveResolution"} == {"id", "version", "sha256", "minimum", "readme"} and
                  type(job.get("preserveResolution", False)) is bool and
                  ("description" not in job or isinstance(job["description"], str) and job["description"].strip()
                   and len(job["description"].splitlines()) == 1 and not any(ord(c) < 32 for c in job["description"])) and
                  job["version"] == versions[job["id"]] and re.fullmatch("[0-9a-f]{64}", job["sha256"]) and
                  (job["minimum"] is None or re.fullmatch(r"[0-9]+(?:\.[0-9]+){1,3}", job["minimum"])) and
                  (job["readme"] is None or len(job["readme"].encode()) <= 256 * 1024), "Invalid recipe")


def inspect(folder, prepare, used):
    check(re.fullmatch(r"[a-z0-9][a-z0-9_-]{0,63}", folder.name), f"Invalid theme id {folder}")
    manifest = folder / "theme.json"
    check(not folder.is_symlink() and not manifest.is_symlink(), f"Link in {folder}")
    data = json.loads(manifest.read_text(encoding="utf-8-sig"), object_pairs_hook=unique_fields)
    summary = {"id": folder.name}
    for key in ("title", "author", "version", "description", "license", "source"):
        value = data.get(key)
        check(isinstance(value, str) and value.strip(), f"{folder.name}: missing {key}")
        summary[key] = value
    check(summary["author"] != "未署名", f"Missing attribution in {manifest}")
    files, entries, materials = [], [], []
    designs, examples, expected = {}, {}, set()
    community_only = set()
    for path in sorted(folder.rglob("*"), key=lambda p: (p.as_posix().casefold(), p.as_posix())):
        rel = path.relative_to(folder).as_posix()
        check(not path.is_symlink() and ".nova" not in path.parts, f"Private file or link {path}")
        if path.is_dir() or path == manifest:
            continue
        if rel == "examples/.gitkeep" and not path.stat().st_size:
            continue
        if rel.startswith("materials/") or (rel.startswith("references/") and rel != "references/README.md"):
            check_image(path)
            if rel.startswith("references/"):
                check((folder / "references/README.md").is_file(), f"Missing reference credits for {path}")
                continue
            materials.append(rel)
        elif re.fullmatch(r"examples/[^/]+/design\.json", rel):
            check(path.stat().st_size <= 4 << 20, f"Oversized design {path}")
            designs[rel] = json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=unique_fields)
        elif re.fullmatch(r"examples/[^/]+/(preview\.png|assets/[a-f0-9]{64}\.png)", rel):
            check_image(path)
        elif effect := EFFECT_PATH.fullmatch(rel):
            check_effect(path, effect[1])
        else:
            check(rel in ("README.md", "references/README.md"), f"Unexpected public file {path}")
            check(".novaplugin" not in path.read_text(encoding="utf-8").lower(), f"Plugin link in {path}")
        files.append(asset(folder, path))
    by_path = {f["path"]: f for f in files}
    check(len({p.casefold() for p in by_path}) == len(files), f"Case collision in {folder}")
    for rel, design in designs.items():
        doc = design["doc"]
        pid = doc["id"]
        check(type(design["schema"]) is int and design["schema"] in (1, 2) and re.fullmatch(r"[a-z0-9_-]{1,64}", pid)
              and pid not in used and doc["title"].strip() and design["version"].strip(), f"Invalid design {rel}")
        check(not ({"local", "origin", "motion", "focusDecoration", "stage", "effects"} & doc.keys())
              and doc["author"] == data["author"], f"Private data or credit mismatch in {rel}")
        if design["schema"] == 1:
            check("effects" not in design and not ({"skinVersion", "components", "frameless"} & doc.keys()),
                  f"V2 data in a legacy design {rel}")
        style = doc.get("style", {})
        # Some older designs already use panel options. Keep their index unchanged but never relay them.
        if "panel" in style:
            check_panel(style["panel"])
        if design["schema"] == 2 or "panel" in style or {"card_border", "chip_border"}.intersection(style.get("colors", {})):
            community_only.add(pid)
        parent = doc.get("parent")
        if parent is not None:
            check(set(parent) == {"id", "revision"} and parent["id"] != pid and
                  re.fullmatch(r"[a-z0-9_-]{1,64}", parent["id"]) and
                  re.fullmatch("[0-9a-f]{64}", parent["revision"]), "Invalid parent snapshot")
        used.add(pid)
        examples[rel] = pid
        prefix = rel.removesuffix("design.json")
        preview = prefix + "preview.png"
        check(preview in by_path, f"Missing preview {rel}")
        expected.update([rel, preview])
        if "effects" in design:
            effects = design["effects"]
            check(isinstance(effects, dict) and effects and effects.keys() <= EFFECT_LIMITS.keys(),
                  f"Invalid effects {rel}")
            for role, reference in effects.items():
                name = prefix + "effects/" + role + ".novafx"
                check(name in by_path and reference == by_path[name], f"Missing or invalid effect reference {name}")
                expected.add(name)
            check("stage" not in effects or doc.get("frame"), f"Stage needs a frame {rel}")
        check(len(doc["layers"]) == len(design["mirrors"]) <= 256, f"Invalid layers {rel}")
        check(all(l["opacity"] > 0 for l in doc["layers"]), f"Hidden layer {rel}")
        refs = {l["asset"] for l in doc["layers"]}
        if doc.get("frame"):
            refs.add(doc["frame"]["asset"])
        images = design["images"]
        check(isinstance(images, dict) and len(images) <= 128, f"Invalid image set {rel}")
        for digest, name in images.items():
            check(isinstance(name, str) and name in by_path and by_path[name]["sha256"] == digest and name.lower().endswith(".png")
                  and (name in materials or name == prefix + "assets/" + digest + ".png"), f"Invalid reference {name}")
            if name not in materials:
                expected.add(name)
        # Open component images only after validating all names against the local manifest.
        if design["schema"] == 2:
            check_components(folder, doc, images)
            refs.update(part["asset"] for part in doc.get("components", {}).values())
        check(refs == set(images), f"Image set mismatch {rel}")
        entry = dict(id=pid, title=doc["title"], version=design["version"], file=by_path[rel], preview=by_path[preview])
        if design["schema"] == 2:
            kind = "static" if doc.get("frame") or doc.get("components") else "basic"
            entry["kind"] = "motion" if design.get("effects") else kind
        if pid in data.get("legacyHashes", {}):
            digest = data["legacyHashes"][pid]
            check(re.fullmatch("[a-f0-9]{64}", digest), f"Invalid legacy hash {pid}")
            entry["pluginSha256"] = digest
        if pid in data.get("reviews", {}):
            number = data["reviews"][pid]
            check(type(number) is int and number > 0, f"Invalid PR {pid}")
            entry["review"] = number
        entries.append(entry)
    check(expected == {p for p in by_path if p.startswith("examples/")}, f"Unpaired example file in {folder}")
    check(materials or entries, f"Empty theme {folder}")
    check_submission(data, entries, community_only)
    data.update(id=folder.name, examples=examples, files=files)
    canonical = encode(data)
    if prepare:
        manifest.write_bytes(canonical)
    check(manifest.read_bytes() == canonical, f"Run prepare and commit {manifest} first")
    return dict(summary, materials=len(materials), examples=entries,
                cover=entries[0]["preview"] if entries else by_path[materials[0]],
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
        tracked = {}
        for line in git(root, "ls-tree", "-rz", rev, "--", "skins").split(b"\0"):
            if line:
                attributes, name = line.split(b"\t", 1)
                tracked[name.decode()] = attributes.split()[-1]
        # Git may normalize CRLF even when status is clean. Compare unfiltered bytes before pinning.
        hashes = subprocess.check_output(["git", "-C", str(root), "hash-object", "--no-filters", "--stdin-paths"],
            input="".join(path + "\n" for path in tracked).encode()).splitlines()
        check(hashes == list(tracked.values()), "Working files differ from committed bytes. Restore LF and rerun prepare.")
        for p in (root / "skins").rglob("*"):
            if p.is_file():
                check(p.relative_to(root).as_posix() in tracked, f"Not committed: {p}")
        files = {"README.md": homepage(themes), "summary.svg": counter(themes),
                 "catalog.json": encode({"schema": 2, "revision": rev, "themes": themes})}
        for name, payload in files.items():
            output = root / name
            check(not output.is_symlink(), f"Link in {output}")
            if args.action == "index":
                output.write_bytes(payload)
            check(output.read_bytes() == payload, f"Stale {name}")
    print(f"{len(themes)} themes, {len(used)} examples, {sum(t['materials'] for t in themes)} materials")


if __name__ == "__main__":
    main()
