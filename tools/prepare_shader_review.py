"""Create a local, pending review request. No compilation, installation or upload."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import struct


def require(ok, message):
    if not ok:
        raise ValueError(message)


def local(path):
    # Do not accept UNC paths, device names or Windows alternate data streams.
    reserved = os.path.isreserved(path) if hasattr(os.path, "isreserved") else path.is_reserved()
    require(not str(path).startswith(("//", "\\\\")) and not reserved and
            ":" not in str(path)[len(path.drive):] and "\\" not in path.name and path.name.isprintable(),
            "Expected a local file name")


def source_record(path):
    require(path.suffix.lower() not in {".novafx", ".novaplugin"}, "Pass the shader sources separately")
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1 << 20), b""):
            digest.update(block)
        length = stream.tell()
    require(length, "Empty source")
    return dict(name=path.name, bytes=length, sha256=digest.hexdigest())


def fallback_record(path):
    # Read just the declared attachment. The shared parser and decoder remain
    # authoritative. This preflight only identifies the format and target.
    require(path.suffix.lower() == ".novafx", "Expected a baked .novafx fallback")
    limit = 4 << 20
    with path.open("rb") as stream:
        data = stream.read(limit + 1)
    end = data.find(b"\n\n", 0, 16 << 10)
    require(len(data) <= limit and end > 0, "Invalid NOVAFX size or header")
    magic, *lines = data[:end].decode("ascii").split("\n")
    require(magic == "NOVAFX 1", "Expected NOVAFX 1")
    fields = {}
    numbers = {"columns", "width", "plays", "idle_from", "idle_ms", "cover", "travel_ms", "band_height", "viewport"}
    for line in lines:
        key, _, value = line.partition("=")
        require(key not in fields and value and (key in {"anchor", "target", "durations"} or
                (key in numbers and value.isdigit())), "Unknown, repeated or invalid NOVAFX field")
        fields[key] = value
    anchor, target = fields.get("anchor"), fields.get("target")
    focus = anchor in {"stamp", "glide", "flight"}
    require(focus or anchor in {"left", "right", "background"}, "Invalid NOVAFX anchor")
    require(target is None or (target == "current" and focus) or
            (target in {"main_row", "candidate_list"} and anchor == "background"), "Invalid NOVAFX target")
    require(("width" in fields) == (anchor in {"left", "right", "flight"}), "Invalid NOVAFX width field")
    times = fields.get("durations", "").split(",")
    columns = int(fields.get("columns", "0"))
    require(1 <= columns <= len(times) <= 2048 and all(t.isdigit() and int(t) > 0 for t in times)
            and sum(map(int, times)) <= 3600000, "Invalid NOVAFX grid or durations")
    png = data[end + 2:]
    require(png.startswith(b"\x89PNG\r\n\x1a\n\0\0\0\rIHDR") and png.endswith(b"\0\0\0\0IEND\xaeB\x60\x82")
            and b"IDAT" in png and len(png) >= 45, "Missing NOVAFX PNG atlas")
    w, h = struct.unpack_from(">II", png, 16)
    rows = (len(times) + columns - 1) // columns
    require(0 < w <= 4096 and 0 < h <= 4096 and w * h <= 4194304 and w % columns == h % rows == 0,
            "Invalid atlas size")
    return dict(name=path.name, bytes=len(data), sha256=hashlib.sha256(data).hexdigest(),
                attachment="focus.novafx" if focus else "motion.novafx", anchor=anchor, target=target,
                requiresTargetApi=target is not None)


def prepare(effect_id, version, license_id, sources, fallback, output):
    require(re.fullmatch("[a-z0-9][a-z0-9_-]{0,63}", effect_id), "Invalid effect ID")
    require(re.fullmatch(r"v?[0-9]+(?:\.[0-9]+)*(?:-(?:alpha|beta|rc)(?:\.?[0-9]+)?)?", version),
            "Expected a version such as 1.0.0 or 1.0.0-beta.1")
    require(license_id.strip() and license_id.isprintable() and not re.search(r"[/\\:]", license_id),
            "Use a license identifier, not a path")
    local(output)
    require(output.suffix.lower() == ".json", "Expected a new .json output file")
    if output.exists() or output.is_symlink():
        raise FileExistsError("Output already exists. Choose a new JSON file.")
    require(sources, "Provide at least one shader source")
    names = set()
    for path in [*sources, fallback]:
        local(path)
        require(path.name.casefold() not in names, "Duplicate input file name")
        names.add(path.name.casefold())
        require(not path.is_symlink() and path.is_file(), "Expected regular files, no symlinks")
    request = dict(schema="nova-studio.shader-review-request.v1", status="pending",
                   id=effect_id, version=version, license=license_id, fallback=fallback_record(fallback),
                   sources=[source_record(p) for p in sorted(sources, key=lambda p: p.name)])
    data = (json.dumps(request, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    with output.open("xb") as stream:
        stream.write(data)
    return request


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--id", required=True)
    parser.add_argument("--version", required=True)
    parser.add_argument("--license", required=True)
    parser.add_argument("--fallback", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("sources", type=Path, nargs="+")
    args = parser.parse_args()
    try:
        request = prepare(args.id, args.version, args.license, args.sources, args.fallback, args.output)
    except (ValueError, OSError) as exc:
        parser.error(str(exc))
    print("Local review request created. Pending review. No upload or approval.")
    if request["fallback"]["requiresTargetApi"]:
        print("Warning: target requires a compatible FX host and renderer. Older versions may skip this effect.")


if __name__ == "__main__":
    main()
