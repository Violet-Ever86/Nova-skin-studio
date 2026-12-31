"""Rebuild a reviewed design locally, stage it on the shared fork, or submit a verified staged change."""
import argparse
import base64
from datetime import datetime, timedelta, timezone
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
from urllib.parse import quote

import gallery
from gallery import check, encode
from prepare_official import git, run, prepare, digest, read_json

UPSTREAM = "nova-ime/nova-plugins"
FORK = "Violet-Ever86/nova-plugins"
STUDIO = "Violet-Ever86/Nova-skin-studio"
BEIJING = timezone(timedelta(hours=8))


def api(root, path, *args):
    return json.loads(run(root, "gh", "api", "--hostname", "github.com", path, *args))


def remote(root, repo, branch):
    result = git(root, "ls-remote", f"https://github.com/{repo}.git", "refs/heads/" + branch)
    return result.split()[0] if result else None


def blob_ids(folder, names):
    # The snapshot already excludes line breaks and backslashes. Hash the whole list in one Git invocation.
    paths = "".join((folder / name).absolute().as_posix() + "\n" for name in names).encode()
    hashes = subprocess.check_output(["git", "hash-object", "--no-filters", "--stdin-paths"],
                                     cwd=folder, input=paths).decode().splitlines()
    return dict(zip(names, hashes, strict=True))


def snapshot(repo, theme, root):
    """Copy public files from a committed, reviewed local Gallery. Never run a script from the submission."""
    check(re.fullmatch("[a-z0-9][a-z0-9_-]{0,63}", theme), "Invalid theme ID")
    revision = git(repo, "rev-parse", "refs/heads/gallery")
    check(git(repo, "branch", "--show-current") == "gallery", "Use the gallery worktree")
    folder = root / theme
    folder.mkdir(parents=True)
    prefix = f"skins/{theme}/"
    total = 0
    names = set()
    expected = {}
    for item in git(repo, "ls-tree", "-rz", revision, "--", prefix).split("\0"):
        if not item:
            continue
        flags, path = item.split("\t", 1)
        mode, kind, oid = flags.split()
        check(mode == "100644" and kind == "blob" and path.startswith(prefix), "Unexpected Git entry")
        name = path[len(prefix):]
        check(name.casefold() not in names and not re.search(r'[\\:*?"<>|\x00-\x1f]', name) and
              all(p and not p.startswith(".") and not p.endswith((" ", ".")) and
                  not re.match(r"(?i)^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", p) for p in name.split("/")),
              "Invalid public path")
        names.add(name.casefold())
        source = repo / path
        check(source.resolve() == source and not source.is_symlink() and source.stat().st_size <= 64 << 20,
              "Invalid local file")
        total += source.stat().st_size
        check(total <= 256 << 20 and len(names) <= 500, "Snapshot too large")
        target = folder / name
        target.parent.mkdir(parents=True, exist_ok=True)
        with target.open("xb") as stream:
            stream.write(source.read_bytes())
        expected[name] = oid
    check(blob_ids(folder, expected) == expected, "File differs from gallery commit")
    gallery.inspect(folder, False, set())
    return revision, folder


def verify_author(pr, metadata):
    receipt = metadata["submission"]
    check(pr.get("merged_at") and pr["base"]["repo"]["full_name"] == STUDIO and pr["base"]["ref"] == "gallery"
          and pr["user"]["id"] == receipt["githubUserId"], "Unmerged, wrong base or account mismatch")


def verify_live(repo, revision, folder, metadata, number):
    check(number and number > 0 and remote(repo, STUDIO, "gallery") == revision, "Sync the published Gallery first")
    pr = api(repo, f"repos/{STUDIO}/pulls/{number}")
    verify_author(pr, metadata)
    head = pr["head"]["sha"]
    check(re.fullmatch("[a-f0-9]{40}", head), "Invalid PR commit")
    # Verify this PR actually changed the manifest, even for a consent-only change to an existing theme.
    prefix = f"skins/{folder.name}/"
    manifest = prefix + "theme.json"
    count = pr["changed_files"]
    check(0 < count <= 1000, "Unexpected PR size")
    changes = []
    for page in range(1, (count + 99) // 100 + 1):
        changes.extend(api(repo, f"repos/{STUDIO}/pulls/{number}/files?per_page=100&page={page}"))
    check(len(changes) == count and any(f["filename"] == manifest for f in changes)
          and all(f["filename"].startswith(prefix) and f.get("previous_filename", prefix).startswith(prefix)
                  for f in changes), "Expected a PR for this theme only")
    original = api(repo, f"repos/{STUDIO}/contents/{manifest}?ref={head}")
    check(original["encoding"] == "base64", "Missing original manifest")
    requested = json.loads(base64.b64decode(original["content"]))
    # The desktop omits the generated file list. A pre-indexed theme can retain its exact list.
    check(requested == metadata or requested == {k: v for k, v in metadata.items() if k != "files"},
          "PR and reviewed manifest differ")
    tree = api(repo, f"repos/{STUDIO}/git/trees/{head}?recursive=1")
    check(not tree["truncated"], "Cannot verify complete PR tree")
    blobs = {x["path"][len(prefix):]: x["sha"] for x in tree["tree"] if x["path"].startswith(prefix)
             and x["type"] != "tree" and x["path"] != manifest}
    names = [p.relative_to(folder).as_posix() for p in folder.rglob("*") if p.is_file() and p != folder / "theme.json"]
    check(blobs == blob_ids(folder, names),
          "Reviewed files do not match author submission")
    index = json.loads(git(repo, "show", revision + ":catalog.json"))
    check(index["schema"] == 2 and any(t["id"] == folder.name and t["manifestSha256"] == digest(folder / "theme.json")
          for t in index["themes"]), "Wait for the Gallery index")
    return head


def verify_approval(path, number, theme, job, pr_head, revision, fork_head):
    """The maintainer's release list is separate from the creator's consent to stage."""
    check(path is not None, "A maintainer approval file is required")
    data = read_json(path)
    check(type(data.get("schema")) is int and data["schema"] == 1 and isinstance(data.get("approved"), list),
          "Invalid approval list")
    matches = [a for a in data["approved"] if a["pr"] == number and a["id"] == job["id"]]
    check(len(matches) == 1 and type(matches[0]["pr"]) is int and matches[0] == dict(
        pr=number, theme=theme, id=job["id"], version=job["version"], sha256=job["sha256"], prHead=pr_head,
        upstream=revision, forkHead=fork_head), "Missing, ambiguous or stale maintainer approval")


def verify_fork(repo):
    fork = api(repo, "repos/" + FORK)
    check(fork["fork"] and fork["parent"]["full_name"] == UPSTREAM, "Unexpected fork parent")


def marker(job):
    return f"<!-- nova-studio:{job['id']}@{job['version']} -->"


def duplicate_submission(repo, pull, job):
    pid, version = job["id"], job["version"]
    if marker(job) in (pull.get("body") or "") or pull["title"] == f"投稿主题 {pid} {version}":
        return True
    # PR titles and bodies are editable. Resolve an older queue entry for this ID by its
    # original commit even if the branch was removed or its release marker was edited.
    head = pull["head"]
    if not re.fullmatch(rf"studio/[0-9]+/{re.escape(pid)}(?:/[0-9a-f]+)?", head["ref"]):
        return False
    sha = head["sha"]
    check(re.fullmatch("[a-f0-9]{40}", sha), "Invalid prior submission commit")
    record = api(repo, f"repos/{UPSTREAM}/contents/registry.json?ref={sha}")
    check(record["encoding"] == "base64", "Cannot verify prior submission")
    plugins = json.loads(base64.b64decode(record["content"]))["plugins"]
    previous = [p for p in plugins if p["id"] == pid]
    check(len(previous) == 1, "Cannot identify prior submission")
    return previous[0]["version"] == version


def ensure_idle(repo, job=None):
    # Use all states: a closed review must not silently reappear when the upstream base changes.
    verify_fork(repo)
    today = datetime.now(BEIJING).date()
    for page in range(1, 101):
        pulls = api(repo, f"repos/{UPSTREAM}/pulls?state=all&base=main&per_page=100&page={page}")
        for pull in pulls:
            head = pull["head"]
            if (head["repo"] or {}).get("full_name", "").casefold() != FORK.casefold():
                continue
            check(pull["state"] != "open", "Another PR is pending")
            body = pull.get("body") or ""
            studio = head["ref"].startswith("studio/") or "<!-- nova-studio:" in body
            if not studio:
                continue
            if job:
                check(not duplicate_submission(repo, pull, job),
                      "Already submitted, check the existing official PR")
            created = datetime.strptime(pull["created_at"], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
            check(created.astimezone(BEIJING).date() != today, "Daily studio submission limit reached")
        if len(pulls) < 100:
            return
    raise ValueError("Could not confirm the queue is idle")


def verify_staged(tree, revision, head):
    check(git(tree, "show", "-s", "--format=%H %P", "FETCH_HEAD") == f"{head} {revision}",
          "Fork branch has a different parent or head")
    # build_registry.py stamps the wall clock. Replay just that timestamp in the local
    # scratch index, then compare the entire tree, including the exact registry bytes.
    stamp = json.loads(git(tree, "show", "FETCH_HEAD:registry.json"))["updated_at"]
    check(isinstance(stamp, str) and re.fullmatch(r"[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}Z", stamp),
          "Invalid registry timestamp")
    datetime.strptime(stamp, "%Y-%m-%dT%H:%M:%SZ")
    registry = tree / "registry.json"
    data = read_json(registry)
    data["updated_at"] = stamp
    registry.write_bytes(encode(data))
    git(tree, "add", "--", "registry.json")
    check(git(tree, "rev-parse", "FETCH_HEAD^{tree}") == git(tree, "write-tree"),
          "Fork branch differs from reviewed build")


def submission_text(tree, metadata, job, number, pr_head):
    """Build public text from verified, one-line fields. Never paste raw Markdown from a plugin."""
    def plain(value):
        return " ".join(value.split()).translate(str.maketrans("@#`<>", "＠＃｀＜＞"))

    pid = job["id"]
    entry = next(p for p in read_json(tree / "registry.json")["plugins"] if p["id"] == pid)
    check(entry["author"] == metadata["author"] and entry["license"] == metadata["license"]
          and entry["version"] == job["version"], "Registry and reviewed credits differ")
    name, version = plain(entry["name"]), plain(job["version"])
    title = f"投稿主题「{name}」{version}"
    case = next(k for k, v in metadata["examples"].items() if v == pid)
    folder = f"{STUDIO}/{pr_head}/skins/{metadata['id']}/{quote(case.rsplit('/', 1)[0])}"
    artwork = f"https://github.com/{STUDIO}/tree/{pr_head}/skins/{metadata['id']}"
    preview = f"https://raw.githubusercontent.com/{folder}/preview.png"
    approval_ref = os.environ.get("GITHUB_SHA", "")
    approval_link = (f" · [工坊送审确认](https://github.com/{STUDIO}/blob/{approval_ref}/.github/relay/approved.json)"
                     if re.fullmatch(r"[0-9a-f]{40}", approval_ref) else "")
    lines = [
        f"星语皮肤工坊受作者委托，提交「{gallery.label(name)}」{version}。", "",
        f"- 作者　{gallery.label(plain(metadata['author']))}（GitHub 用户 ID `{metadata['submission']['githubUserId']}`）",
        f"- 许可　{gallery.label(plain(metadata['license']))}",
        f"- 插件 ID　`{pid}`",
        f"- [社区作品与素材来源]({artwork}) · [代投授权与社区审核](https://github.com/{STUDIO}/pull/{number}){approval_link}",
        "", f"![候选窗预览]({preview})", "", marker(job),
    ]
    return title, "\n".join(lines)


def deliver(tree, revision, job, number, *, publish, check_only=False, approval=None, metadata=None, pr_head=None):
    pid = job["id"]
    # A changed registry needs a fresh review. Never overwrite an older queue entry.
    branch = f"studio/{number}/{pid}/{revision[:12]}"
    url = f"https://github.com/{FORK}.git"
    check(not check_only or publish, "A publication check cannot stage a new branch")
    if not publish:
        verify_fork(tree)
    head = remote(tree, FORK, branch)
    if publish:
        check(head, "Stage and review this build on the fork first")
        verify_approval(approval, number, metadata["id"], job, pr_head, revision, head)
        ensure_idle(tree, job)
    if head:
        git(tree, "fetch", "-q", "--no-tags", url, "refs/heads/" + branch)
        verify_staged(tree, revision, head)
    else:
        git(tree, "commit", "-q", "-m", f"Submit theme {pid} {job['version']}")
        head = git(tree, "rev-parse", "HEAD")
        check(remote(tree, UPSTREAM, "main") == revision, "Upstream moved, refresh and rebuild")
        git(tree, "push", url, "HEAD:refs/heads/" + branch)
    check(remote(tree, FORK, branch) == head, "Fork changed during verification")
    if not publish:
        print(f"Staged on fork only: https://github.com/{FORK}/tree/{branch}")
        return
    source = FORK.split("/")[0] + ":" + branch
    check(not api(tree, f"repos/{UPSTREAM}/pulls?state=all&base=main&head={source}"),
          "Already submitted, check the existing official PR")
    title, body = submission_text(tree, metadata, job, number, pr_head)
    check(remote(tree, UPSTREAM, "main") == revision, "Upstream moved, refresh and rebuild")
    if check_only:
        print(f"Ready for review: {source}\n{title}\n\n{body}")
        return
    result = api(tree, "repos/" + UPSTREAM + "/pulls", "-X", "POST",
                 "-f", "head=" + source, "-f", "base=main",
                 "-f", "title=" + title, "-f", "body=" + body)
    print(result["html_url"])


def build(repo, theme, pid, upstream, builder, update_from=None, publish=None, *, stage=None,
          check_publish=None, approval=None):
    actions = [n for n in (stage, publish, check_publish) if n is not None]
    check(len(actions) <= 1, "Choose only one relay action")
    number = actions[0] if actions else None
    releasing = publish is not None or check_publish is not None
    check(not releasing or approval is not None, "Pass --approval with the maintainer release list")
    repo = repo.resolve()
    revision = git(upstream, "rev-parse", "HEAD")
    with tempfile.TemporaryDirectory() as tmp:
        root = Path(tmp)
        accepted, folder = snapshot(repo, theme, root / "source")
        metadata = read_json(folder / "theme.json")
        receipt = metadata.get("submission", {})
        check(receipt.get("official") is True and receipt.get("authorized") is True, "No official consent")
        job = next((j for j in receipt["plugins"] if j["id"] == pid), None)
        check(job and re.fullmatch(r"[a-z0-9_-]{1,64}", pid), "No consent for this plugin")
        if number is not None:
            pr_head = verify_live(repo, accepted, folder, metadata, number)
            check(remote(upstream, UPSTREAM, "main") == revision, "Refresh the official clone first")
        design = next(k for k, v in metadata["examples"].items() if v == pid)
        request = root / "recipe.json"
        request.write_bytes(encode(job))
        product = root / (pid + ".novaplugin")
        env = {k: v for k, v in os.environ.items() if k.upper() in {
            "PATH", "SYSTEMROOT", "WINDIR", "TEMP", "TMP", "LOCALAPPDATA", "APPDATA",
            "USERPROFILE", "PROGRAMDATA", "PROGRAMFILES", "DOTNET_ROOT", "DOTNET_ROOT_X64"}}
        result = subprocess.run([str(builder.resolve()), "--build-reviewed", str(folder / design), str(request),
                                 str(product)], cwd=root, timeout=120, capture_output=True, env=env)
        check(result.returncode == 0 and digest(product) == job["sha256"], "Build failed or candidate digest changed")
        output = root / "review"
        output.mkdir()
        prepare(upstream.resolve(), root, job, output, revision=revision, relay=True, update_from=update_from)
        tree = output / pid
        print(git(tree, "diff", "--cached", "--stat"))
        if number is not None:
            check(remote(repo, STUDIO, "gallery") == accepted, "Gallery moved during build, review again")
            deliver(tree, revision, job, number, publish=releasing, check_only=check_publish is not None,
                    approval=approval, metadata=metadata, pr_head=pr_head)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("gallery", type=Path)
    parser.add_argument("theme")
    parser.add_argument("pid")
    parser.add_argument("upstream", type=Path)
    parser.add_argument("builder", type=Path)
    parser.add_argument("--update-from", help="Current official package SHA-256 after verifying ownership")
    parser.add_argument("--approval", type=Path, help="Trusted approval list maintained separately from the gallery")
    action = parser.add_mutually_exclusive_group()
    action.add_argument("--stage", type=int, metavar="COMMUNITY_PR", help="Queue on the shared fork only")
    action.add_argument("--check-publish", type=int, metavar="COMMUNITY_PR", help="Run release checks without posting")
    action.add_argument("--publish", type=int, metavar="COMMUNITY_PR", help="Verify a queued build and open an upstream PR")
    args = parser.parse_args()
    build(args.gallery, args.theme, args.pid, args.upstream, args.builder, args.update_from, args.publish, stage=args.stage,
          check_publish=args.check_publish, approval=args.approval)


if __name__ == "__main__":
    main()
