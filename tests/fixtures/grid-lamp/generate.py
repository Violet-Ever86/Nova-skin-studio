"""Verify grid-lamp test data. Use --write to regenerate only the five PNGs."""

import argparse
import hashlib
import json
import struct
import zlib
from pathlib import Path


ROOT = Path(__file__).resolve().parent
BASE = ROOT / "grid-lamp-base"
STATIC = ROOT / "grid-lamp-static"


CORNER = [
    "...tttttt",
    "..tbbbbbb",
    ".tbbttttt",
    "tbggggbbb",
    "tbgwwgbbb",
    "tbgyygbbb",
    "tbggggbbb",
    "tbtbbbbbb",
    "tbtbbbbbb",
]

# Off-centre highlight and bent handle make the rotation direction observable.
LAMP = [
    "..gg..",
    "...g..",
    ".gggg.",
    "gywyyg",
    "gwwyyg",
    "gyyyyg",
    ".gggg.",
    "..yy..",
]

PALETTE = {
    ".": bytes(4),
    "b": bytes.fromhex("15263DFF"),
    "t": bytes.fromhex("47D7C1FF"),
    "g": bytes.fromhex("DB8627FF"),
    "y": bytes.fromhex("FFCE54FF"),
    "w": bytes.fromhex("FFF5C2FF"),
}


def glow_pixel(x, y):
    # Diamond centred at (7.5, 7.5) with straight alpha.
    distance = abs(2 * x - 15) + abs(2 * y - 15)
    alpha = max(0, 160 - 10 * distance)
    return bytes((71, 215, 193, alpha)) if alpha else bytes(4)


def chunk(kind, data):
    return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))


def png(width, height, pixel):
    header = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    rows = b"".join(
        b"\x00" + b"".join(pixel(x, y) for x in range(width)) for y in range(height)
    )
    # One uncompressed DEFLATE block keeps bytes identical across zlib versions.
    size = len(rows)
    block = b"\x78\x01\x01" + struct.pack("<HH", size, size ^ 0xFFFF) + rows
    stream = block + struct.pack(">I", zlib.adler32(rows))
    return (
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", header)
        + chunk(b"sRGB", b"\x00")
        + chunk(b"IDAT", stream)
        + chunk(b"IEND", b"")
    )


def fixtures():
    def corner(x, y):
        return PALETTE[CORNER[y][x]]

    def lamp(x, y):
        return PALETTE[LAMP[y][x]]

    return {
        "source/corner.png": png(9, 9, corner),
        "source/lamp.png": png(6, 8, lamp),
        "grid-lamp-static/frame.png": png(17, 17, lambda x, y: corner(min(x, 16 - x), min(y, 16 - y))),
        "grid-lamp-static/lamp.png": png(16, 12, lambda x, y: lamp(y // 2, 7 - x // 2)),
        "grid-lamp-static/glow.png": png(16, 16, glow_pixel),
    }


def check_theme(folder, names):
    # These two fixtures have a fixed, flat file set and a final files section.
    # Don't silently include extra files or turn this into a general YAML reader.
    if {p.name for p in folder.iterdir()} != names | {"manifest.yaml"}:
        raise SystemExit(f"Unexpected or missing files in {folder.name}")
    manifest = (folder / "manifest.yaml").read_text(encoding="utf-8")
    header, _, hashes = manifest.partition("\nfiles:\n")
    if not header.startswith(f"id: {folder.name}\ntype: theme\n"):
        raise SystemExit(f"Unexpected id or type in {folder.name}")
    expected = []
    for name in sorted(names):
        digest = hashlib.sha256((folder / name).read_bytes()).hexdigest()
        expected.append(f"  {name}: {digest}")
    if hashes.splitlines() != expected:
        raise SystemExit(f"Check file names, order and SHA-256 in {folder.name}/manifest.yaml")


def check_layout(case):
    def require(ok, field):
        if not ok:
            raise SystemExit(f"{case['id']}: inconsistent {field}")

    width, height = case["content"]
    expected = case["expected"]
    left, top, right, bottom = expected["frame"]
    for axis, start, end in [("cutsX", left, right), ("cutsY", top, bottom)]:
        edge = min(8, (end - start) / 2)
        require(expected[axis] == [start, start + edge, end - edge, end], axis)

    # Every painted rectangle must fit before clipping, including the glow.
    rects = [expected[key] for key in ("frame", "lamp", "glow")]
    margins = [
        max(0, -min(r[0] for r in rects)),
        max(0, -min(r[1] for r in rects)),
        max(0, max(r[2] for r in rects) - width),
        max(0, max(r[3] for r in rects) - height),
    ]
    require(expected["margins"] == margins, "margins")
    if "spaceRightOfFrame" in case:
        available = right + case["spaceRightOfFrame"] - width
        margins[2] = min(margins[2], max(0, available))
    require(expected["visibleMargins"] == margins, "visibleMargins")
    x0, y0, x1, y1 = margins
    require(expected["window"] == [x0 + width + x1, y0 + height + y1], "window")
    for x, y, index in expected["hitTests"]:
        require(0 <= x < expected["window"][0] and 0 <= y < expected["window"][1], "test point")
        matches = []
        for i, hit in enumerate(case["hits"]):
            left, top, right, bottom = hit["rect"]
            if left <= x - x0 < right and top <= y - y0 < bottom:
                matches.append(i)
        require(matches == ([] if index == -1 else [index]), f"hit at ({x}, {y})")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true", help="replace PNGs instead of checking")
    args = parser.parse_args()
    images = fixtures()
    for name, data in images.items():
        path = ROOT / name
        if args.write:
            path.parent.mkdir(exist_ok=True)
            path.write_bytes(data)
        elif not path.is_file() or path.read_bytes() != data:
            raise SystemExit(f"Missing or different PNG: {name}")
    print(f"{'Wrote' if args.write else 'Verified'} {len(images)} grid-lamp PNGs.")
    check_theme(BASE, {"theme.yaml"})
    check_theme(STATIC, {"theme.yaml", "skin.yaml", "frame.png", "glow.png", "lamp.png"})
    if (BASE / "theme.yaml").read_bytes() != (STATIC / "theme.yaml").read_bytes():
        raise SystemExit("Base and static palettes differ")
    cases = json.loads((ROOT / "cases.json").read_text(encoding="utf-8"))
    layouts = cases["layouts"]
    ids = [case["id"] for case in layouts]
    if sorted(ids) != ["down", "long", "short", "taller", "tiny", "up"]:
        raise SystemExit("Unexpected layout cases")
    for case in layouts:
        check_layout(case)
    print(f"Verified both theme file sets and consistency of {len(layouts)} layout cases.")


if __name__ == "__main__":
    main()
