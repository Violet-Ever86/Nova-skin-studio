"""Export a separate Beta.8 copy of a legacy Studio static theme."""
import argparse
import hashlib
import importlib.util
import io
from pathlib import Path
import re
import sys
import zipfile

LIMIT = 12 * 1024 * 1024
FIELDS = {"pinyin": "preedit", "divider": "divider"}


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def validator(filename):
    spec = importlib.util.spec_from_file_location("novaplugin", filename)
    api = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(api)
    require(api.NOVA_VERSION == "1.0.6.3", "Use the official Beta.8 validator")
    return api


def read(api, raw):
    with zipfile.ZipFile(io.BytesIO(raw)) as archive:
        entries = archive.infolist()
        require(len(entries) <= 64 and sum(i.file_size for i in entries) <= LIMIT,
                "Archive exceeds Studio limits")
        names = {i.filename.casefold() for i in entries}
        require(len(names) == len(entries), "Duplicate archive entry")
        for i in entries:
            require(re.fullmatch(r"[A-Za-z0-9_-]+\.(yaml|png|md|txt)", i.filename),
                    "Expected flat Studio archive")
    files, text, errors = api.read_zip(io.BytesIO(raw))
    require(not errors and text and len(files) + 1 == len(entries), str(errors))
    meta, issues, _ = api.check(files, text)
    return files, text, meta, issues


def migrate(files):
    theme = files["theme.yaml"].decode("utf-8").splitlines()
    skin, colors = [], {}
    for line in files["skin.yaml"].decode("utf-8").splitlines():
        key, _, value = line.partition(":")
        if key not in FIELDS:
            skin.append(line)
            continue
        name = FIELDS[key]
        require(name not in colors, "Duplicate legacy field")
        value = value.strip()
        require(re.fullmatch(r'"#[0-9A-Fa-f]{6}"', value), "Expected quoted #RRGGBB")
        colors[name] = value
    require(colors, "No legacy colors found")

    def insert(section, key, value, default=False):
        headers = [i for i, line in enumerate(theme)
                   if line.startswith(section + ":")]
        if not headers:
            headers = [len(theme)]
            theme.append(section + ":")
        start = headers[0]
        require(len(headers) == 1 and theme[start] == section + ":",
                "Ambiguous section: " + section)
        for line in theme[start + 1:]:
            if not line.strip() or line.lstrip().startswith("#"):
                continue
            if not line.startswith(" "):
                break
            if line.split(":", 1)[0].strip() == key:
                require(default, "Conflicting color: " + key)
                return
        theme.insert(start + 1, "  " + key + ": " + value)

    for key, value in colors.items():
        insert("colors", key, value)
    if "divider" in colors:
        insert("style", "divider", "line", default=True)
    for name, lines in (("theme.yaml", theme), ("skin.yaml", skin)):
        files[name] = ("\n".join(lines) + "\n").encode()


def export(api, source, target):
    with source.open("rb") as stream:
        raw = stream.read(LIMIT + 1)
    require(len(raw) <= LIMIT, "Archive too large")
    files, text, meta, issues = read(api, raw)
    require(meta.get("type") == "theme" and meta.get("min_nova") == "1.0.6"
            and re.fullmatch(r"studio-[0-9a-f]{32}-static", meta.get("id", ""))
            and {"skin.yaml", "theme.yaml"} <= files.keys(), "Not a legacy Studio theme")
    expected = {"skin.yaml 含有未知字段：" + key for key in FIELDS}
    require(issues and set(issues) <= expected, str(issues) or "No migration needed")
    require(meta["files"] == {k: hashlib.sha256(v).hexdigest() for k, v in files.items()},
            "Source digest mismatch")
    migrate(files)
    header, sep, _ = text.partition("\nfiles:\n")
    require(sep, "Expected final files section")
    header, count = re.subn(r'^min_nova: "1\.0\.6"$', 'min_nova: "1.0.6.3"',
                            header, flags=re.MULTILINE)
    require(count == 1, "Unexpected version field")
    manifest = header + sep + "".join(
        f"  {name}: {hashlib.sha256(data).hexdigest()}\n" for name, data in sorted(files.items()))
    result = io.BytesIO()
    with zipfile.ZipFile(result, "w", zipfile.ZIP_DEFLATED) as archive:
        archive.writestr("manifest.yaml", manifest)
        for name, data in sorted(files.items()):
            archive.writestr(name, data)
    payload = result.getvalue()
    require(len(payload) <= LIMIT, "Output too large")
    checked, _, final, errors = read(api, payload)
    require(not errors and checked == files and final["min_nova"] == "1.0.6.3"
            and final["id"] == meta["id"], "Output validation failed: " + str(errors))
    with target.open("xb") as stream:
        stream.write(payload)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--validator", type=Path, required=True,
                        help="Trusted nova-macos/scripts/novaplugin.py from v1.0.6.3-beta.8")
    parser.add_argument("source", type=Path)
    parser.add_argument("target", type=Path)
    args = parser.parse_args()
    try:
        export(validator(args.validator), args.source, args.target)
    except (ValueError, KeyError, OSError, zipfile.BadZipFile) as exc:
        sys.exit(f"Export failed: {exc}")
    print("Validated:", args.target)
