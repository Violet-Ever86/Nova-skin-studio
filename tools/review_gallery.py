"""Read-only review of a Gallery PR. Run from trusted tools, never from the PR tree."""
import argparse
from io import BytesIO
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

import gallery
from gallery import check, git, unique_fields
import relay


def version(value):
    """Match the editor's PluginVersion ordering, including equivalent trailing zeroes."""
    m = re.fullmatch(r"v?([0-9]+(?:\.[0-9]+)*)(?:-(alpha|beta|rc)(?:\.?([0-9]+))?)?", value)
    check(m, "版本号格式无效")
    core = [int(part) for part in m[1].split(".")]
    serial = int(m[3] or 0)
    check(max(*core, serial) < 1 << 64, "版本号过大")
    while core and core[-1] == 0:
        core.pop()
    return core, ("alpha", "beta", "rc", None).index(m[2]), serial


def decode_image(path, atlas=None):
    from PIL import Image, ImageSequence
    expected = {".png": "PNG", ".gif": "GIF", ".webp": "WEBP", ".jpg": "JPEG", ".jpeg": "JPEG"}
    fmt = "PNG" if atlas is not None else expected.get(path.suffix.lower())
    check(fmt, "图片扩展名不受支持")
    with Image.open(BytesIO(atlas) if atlas is not None else path, formats=[fmt]) as image:
        image.verify()
    with Image.open(BytesIO(atlas) if atlas is not None else path, formats=[fmt]) as image:
        pixels = 0
        for frame in ImageSequence.Iterator(image):
            pixels += frame.width * frame.height
            check(pixels <= 64 << 20, "图片总像素超过工坊上限")
            frame.load()


def read_theme(repo, head, folder):
    """Materialize only regular blobs with public paths, without Git filters or checkout."""
    prefix = f"skins/{folder.name}/"
    listing = git(repo, "ls-tree", "-rlz", head, "--", prefix).split(b"\0")[:-1]
    check(0 < len(listing) <= 500, "主题文件数必须在 1 到 500 之间")
    total, paths, blobs = 0, set(), []
    for row in listing:
        attrs, path = row.decode().split("\t", 1)
        mode, kind, oid, size = attrs.split()
        check(mode == "100644" and kind == "blob" and path.startswith(prefix), "禁止链接、子模块和可执行文件")
        name = path[len(prefix):]
        check(name.casefold() not in paths and len(name) <= 1024 and
              not re.search(r'[\\:*?"<>|\x00-\x1f]', name) and
              all(0 < len(p) <= 255 and not p.startswith(".") and not p.endswith((" ", ".")) and
                  not re.match(r"(?i)^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", p) for p in name.split("/")),
              "文件名重复、包含私有目录或无法在 Windows 上使用")
        paths.add(name.casefold())
        size = int(size)
        total += size
        limit = 64 << 20
        if name == "theme.json":
            limit = 512 << 10
        elif name in ("README.md", "references/README.md"):
            limit = 256 << 10
        elif re.fullmatch(r"examples/[^/]+/design\.json", name):
            limit = 4 << 20
        elif effect := gallery.EFFECT_PATH.fullmatch(name):
            limit = gallery.EFFECT_LIMITS[effect[1]]
        else:
            check(name.startswith("materials/") or
                  re.fullmatch(r"examples/[^/]+/(preview|assets/[a-f0-9]{64})\.png", name),
                  "只能上传工程、预览、素材和来源说明")
        check(0 < size <= limit and total <= 256 << 20, "文件为空或超过工坊投稿大小上限")
        blobs.append((name, oid, size))

    # A single cat-file process keeps the preflight fast even on Windows.
    with subprocess.Popen(["git", "cat-file", "--batch"], cwd=repo, stdin=subprocess.PIPE,
                          stdout=subprocess.PIPE) as batch:
        for name, oid, size in blobs:
            batch.stdin.write((oid + "\n").encode())
            batch.stdin.flush()
            check(batch.stdout.readline() == f"{oid} blob {size}\n".encode(), "无法读取投稿文件")
            contents = batch.stdout.read(size)
            check(len(contents) == size and batch.stdout.read(1) == b"\n", "投稿文件读取不完整")
            target = folder / name
            target.parent.mkdir(parents=True, exist_ok=True)
            with target.open("xb") as f:
                f.write(contents)
            if name in ("README.md", "references/README.md"):
                check(contents.decode("utf8").strip() and b"\0" not in contents, "说明文件必须是非空 UTF-8 文本")
            elif effect := gallery.EFFECT_PATH.fullmatch(name):
                atlas = gallery.check_effect(target, effect[1])
                if atlas is not None:
                    decode_image(target, atlas)
            elif not (name == "theme.json" or name.startswith("examples/") and name.endswith("/design.json")):
                decode_image(target)


def inspect_theme(repo, base, head, folder, author):
    index = json.loads(git(repo, "show", base + ":catalog.json"))
    check(index["schema"] == 2 and index["revision"] == git(
        repo, "log", "-1", "--format=%H", base, "--", "skins").decode().strip(), "请等社区索引更新完成后重试")
    current = next((t for t in index["themes"] if t["id"] == folder.name), None)
    used = {e["id"] for t in index["themes"] if t != current for e in t["examples"]}
    old = json.loads(git(repo, "show", base + f":skins/{folder.name}/theme.json")) if current else {}
    read_theme(repo, head, folder)
    manifest = folder / "theme.json"
    data = json.loads(manifest.read_bytes(), object_pairs_hook=unique_fields)
    check(data.get("id") == folder.name and type(data.get("allowRemix")) is bool and
          set(data) <= {"id", "title", "author", "version", "description", "source", "license", "allowRemix",
                        "examples", "submission", "files", "reviews", "legacyHashes"}, "请检查主题 ID、改编许可和字段")
    check(data["license"].strip().upper() != "NOASSERTION", "请明确素材许可")
    check(data.get("submission", {}).get("githubUserId") == author, "投稿声明与 GitHub 发起人不符")
    check(all(old.get(key) == data.get(key) for key in ("reviews", "legacyHashes")), "禁止修改市场审核记录")
    owner = old.get("submission", {}).get("githubUserId")
    check(owner is None or author == owner, "仅原投稿账号可以更新该主题")

    # Prepare only in the scratch directory. The submitted example mapping and optional
    # generated file list must match what Gallery actually found, including every digest.
    theme = gallery.inspect(folder, True, used)
    canonical = json.loads(manifest.read_bytes())
    check(data["examples"] == canonical["examples"] and data.get("files", canonical["files"]) == canonical["files"],
          "主题清单与实际案例或文件摘要不一致")
    reasons = []
    if current and owner is None:
        reasons.append("历史主题需要核对归属")
    if current and any(data[k] != old[k] for k in ("author", "license", "allowRemix", "source")):
        reasons.append("署名、来源或许可有变更")
    if git(repo, "diff", "--name-only", base, head, "--", f"skins/{folder.name}/references"):
        reasons.append("需核实参考来源变更")
    previous = {e["id"]: e for e in current["examples"]} if current else {}
    check(previous.keys() <= set(data["examples"].values()), "删除已有案例需要单独处理")
    revision = version(data["version"])
    if current:
        same_content = ({k: v for k, v in canonical.items() if k != "submission"} ==
                        {k: v for k, v in old.items() if k != "submission"})
        check(revision > version(old["version"]) or
              same_content and data["submission"] != old.get("submission"), "更新工程时请提高主题版本")
    for example in theme["examples"]:
        design = json.loads((folder / example["file"]["path"]).read_bytes(), object_pairs_hook=unique_fields)
        doc = design["doc"]
        fields = {"schema", "version", "doc", "rows", "elements", "columnGap", "cardRadius",
                  "rowHeight", "chipHeight", "chipRadius", "mirrors", "images"}
        doc_fields = {"schemaVersion", "id", "revision", "title", "author", "source", "parent",
                      "license", "style", "frame", "layers"}
        if design["schema"] == 2:
            doc_fields.update({"skinVersion", "components", "frameless"})
            if "effects" in design:
                fields.add("effects")
        check(set(design) == fields and set(doc) <= doc_fields, "案例字段不符合公开工程格式")
        check(doc.get("license") == data["license"] and doc["source"].strip() and
              isinstance(doc["style"]["colors"], dict) and isinstance(design["rows"], dict) and
              isinstance(design["elements"], dict) and all(type(m) is bool for m in design["mirrors"]),
              "案例授权或设计字段不完整")
        sizes = [(folder / name).stat().st_size for name in design["images"].values()]
        check(max(sizes, default=0) <= 16 << 20 and sum(sizes) <= 192 << 20, "案例引用图片超过工坊打开上限")
        if doc.get("parent"):
            reasons.append("二创需核实父本及改编许可")
        prior = previous.get(example["id"])
        release = version(example["version"])
        if prior:
            check(release >= version(prior["version"]), "案例版本不得降低")
            if prior["file"]["sha256"] != example["file"]["sha256"] and release == version(prior["version"]):
                reasons.append("案例内容变化但版本相同")
    return reasons


def review(repo, number, head, base, trusted):
    check(number > 0 and all(re.fullmatch("[a-f0-9]{40}", sha) for sha in (head, base)), "PR 或提交标识无效")
    pr = relay.api(repo, f"repos/{relay.STUDIO}/pulls/{number}")
    check(pr["base"]["repo"]["full_name"] == relay.STUDIO and pr["base"]["ref"] == "gallery" and
          pr["base"]["sha"] == base and pr["head"]["sha"] == head and
          (pr["state"] == "open" or pr.get("merged")), "PR 分支错误、已关闭或提交发生变化")
    author = pr["user"]["id"]
    check(type(author) is int and author > 0, "缺少投稿账号 ID")
    ancestor = git(repo, "merge-base", "--all", base, head).decode().strip()
    check(re.fullmatch("[a-f0-9]{40}", ancestor), "请先同步社区分支")
    paths = git(repo, "diff", "--name-only", "--no-renames", "-z", ancestor, head, "--").decode().split("\0")[:-1]
    check(0 < len(paths) <= 1000, "变更文件数量异常")
    match = re.fullmatch(r"skins/([a-z0-9][a-z0-9_-]{0,63})/.+", paths[0])
    check(match, "只能修改 skins 下的一个主题")
    theme = match[1]
    prefix = f"skins/{theme}/"
    check(prefix + "theme.json" in paths and all(p.startswith(prefix) for p in paths), "只能修改一个主题并提交其清单")
    check(not git(repo, "diff", "--name-only", ancestor, base, "--", prefix), "此主题已有新提交，请先同步")
    with tempfile.TemporaryDirectory() as tmp:
        reasons = inspect_theme(repo, base, head, Path(tmp) / theme, author)
    if author not in trusted:
        reasons.append("该账号尚未列入可信作者")
    if pr["state"] != "open" or pr["draft"]:
        reasons.append("已合并的历史申请或草稿仅作校验")
    return theme, list(dict.fromkeys(reasons))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("gallery", type=Path)
    parser.add_argument("--pr", required=True, type=int)
    parser.add_argument("--base", required=True)
    parser.add_argument("--head", required=True)
    parser.add_argument("--trusted-ids", default="")
    args = parser.parse_args()
    try:
        trusted = {int(s) for s in re.split(r"[\s,]+", args.trusted_ids) if s}
        theme, reasons = review(args.gallery.resolve(), args.pr, args.head, args.base, trusted)
    except Exception as exc:
        # Never let a submitted path or exception emit workflow commands.
        reason = " ".join(str(exc).split()).replace("::", "：")[:400]
        print(f"预检失败 ({type(exc).__name__}) {reason}", file=sys.stderr)
        return 1
    print(f"{theme} 预检通过。" + ("需人工核对。" + "。".join(reasons) if reasons else "符合自动合并条件。"))
    if os.getenv("GITHUB_OUTPUT"):
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
            output.write(f"theme={theme}\neligible={str(not reasons).lower()}\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
