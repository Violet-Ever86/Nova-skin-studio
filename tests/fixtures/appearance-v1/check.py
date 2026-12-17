"""Read-only contract checks, with no third-party packages required."""
from hashlib import sha256
from pathlib import Path
import json
import re
import struct
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parent
DATA = json.loads((ROOT / "cases.json").read_text(encoding="utf-8"))


def check(condition, what):
    if not condition:
        raise ValueError(what)


def read(name):
    with ZipFile(ROOT / (name + ".novaplugin")) as z:
        files = {n: z.read(n) for n in z.namelist()}
        check(len(files) == len(z.infolist()), name + " repeated path")
    manifest = files.pop("manifest.yaml").decode()
    header, hashes = manifest.split("\nfiles:\n")
    check('min_nova: "1.0.7"' in header and "type: theme" in header, name + " version")
    check(sorted(hashes.splitlines()) ==
          sorted("  " + n + ": " + sha256(b).hexdigest() for n, b in files.items()), name + " hashes")
    expected = {"theme.yaml", "README.md", "preview.png"}
    if name != "base":
        expected.update(["skin.yaml", "frame.png"])
        skin = files["skin.yaml"].decode()
        check("wrap: panel\n" in skin and "frame_padding: [8, 8, 8, 8]\n" in skin and
              "slice: [8, 8, 8, 8]\n" in skin, "frame geometry")
        check(struct.unpack(">II", files["frame.png"][16:24]) == (17, 17), "frame dimensions")
    if name == "layered":
        expected.update(f"layer-{i}.png" for i in range(1, 7))
    check(set(files) == expected, name + " file set")
    return header.splitlines()[0], files


def main():
    packages = [read(n) for n in DATA["profiles"]]
    check(len({p[0] for p in packages}) == 3, "independent identities")
    check(len({p[1]["theme.yaml"] for p in packages}) == 1, "identical base themes")
    base, frame, layers = (p[1] for p in packages)
    check(frame["frame.png"] == layers["frame.png"], "identical frames")
    check(frame["skin.yaml"] == layers["skin.yaml"].split(b"decorations:")[0], "identical insets")
    check(b"  edge: 8\n" in base["theme.yaml"], "base edge")
    specs = [dict(pair.split(": ") for pair in line.split(", "))
             for line in re.findall(r"  - \{(.+?)\}", layers["skin.yaml"].decode())]
    check(len(specs) == 6 and specs[0]["avoid"] == "left", "six decorations")
    order = [i for i, s in enumerate(specs, 1) if s["layer"] == "background"] + ["frame"]
    order += [i for i, s in enumerate(specs, 1) if s["layer"] == "foreground"]
    check(order == DATA["drawOrder"], "draw order")
    for item in DATA["cases"]:
        name, panel = item["id"], item["panel"]
        main_row = None
        if item["blocks"]:
            union = item["preedit"] + item["blocks"]
            main_row = [(min(col) - DATA["edge"] if i < 2 else max(col) + DATA["edge"])
                        for i, col in enumerate(zip(*union))]
        check(main_row == item["mainRow"], name + " semantic region")
        for x, y, target in item["probes"]:
            found = next((n for n, l, t, r, b in item["hits"] if l <= x < r and t <= y < b), -1)
            check(found == target, name + " hit")
        for wrap, expected in item["expect"].items():
            if name == "status-logo":
                check(expected is None, name)
                continue
            l, t, r, b = panel if wrap == "panel" or not main_row else main_row
            opts = item["overrides"]
            left, top, right, bottom = opts["frame_padding"]
            h = max(opts["frame_height"], b - t + top + bottom)
            surplus = h - (b - t + top + bottom)
            y = t - top - (surplus * top // (top + bottom) if top + bottom else surplus // 2)
            x, end = l - left, max(r + right, l - left + opts["min_width"])
            check(expected["frame"] == [x, y, end, y+h], name + " " + wrap)
            check(expected["cutsX"] == [x, x+8, end-8, end] and
                  expected["cutsY"] == [y, y+8, y+h-8, y+h], name + " cuts")
            for s, bounds in zip(specs, expected["layers"], strict=True):
                iw, ih = struct.unpack(">II", layers[s["image"]][16:24])
                w = int(s["width"])
                ah = w*ih/iw
                ax = (x if s["side"] == "left" else end-w) + int(s["x"])
                ay = (y if s["mode"] == "start" else y+h-ah) + int(s["y"])
                check(bounds == [ax, ay, ax+w, ay+ah], name + " " + s["image"])
    print(f'3 packages, {len(DATA["cases"])} scenes, 2 wrap modes verified')


if __name__ == "__main__":
    main()
