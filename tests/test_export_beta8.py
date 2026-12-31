"""Run from repository root: python3 -B tests/test_export_beta8.py /path/to/novaplugin.py"""
import base64
import hashlib
import os
from pathlib import Path
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import export_beta8 as compat


if __name__ == "__main__":
    api = compat.validator(Path(sys.argv.pop(1)))
elif os.getenv("STUDIO_NOVAPLUGIN"):
    api = compat.validator(Path(os.environ["STUDIO_NOVAPLUGIN"]))
else:
    api = None


@unittest.skipIf(api is None, "Set STUDIO_NOVAPLUGIN to the path of the official novaplugin.py")
class LegacyExport(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.source = Path(tmp.name) / "in.novaplugin"
        self.target = self.source.with_name("out.novaplugin")
        self.theme = 'version: 1\nname: Sample\nappearance: light\ncolors:\n  text: "#101010"\n'
        self.skin = ('version: 1\npinyin: "#123456"\ndivider: "#ABCDEF"\n'
                     'frame: frame.png\nslice: [0, 0, 0, 0]\n')

    def write(self, version="1.0.6", tamper=False):
        files = {"skin.yaml": self.skin.encode(), "theme.yaml": self.theme.encode(),
                 "frame.png": base64.b64decode(
                     "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")}
        manifest = ("id: studio-" + "1"*32 + "-static\ntype: theme\nname: Sample\n"
                    "version: 1.0.6\napi_version: 1\nauthor: Test\nlicense: MIT\n"
                    'appearance: light\ndescription: Test\nmin_nova: "' + version + '"\nfiles:\n')
        with zipfile.ZipFile(self.source, "w") as archive:
            for name, data in files.items():
                manifest += f"  {name}: {hashlib.sha256(data).hexdigest()}\n"
                archive.writestr(name, data + (b"\n" if tamper and name == "skin.yaml" else b""))
            archive.writestr("manifest.yaml", manifest)

    def test_colors_and_source(self):
        self.write()
        before = self.source.read_bytes()
        compat.export(api, self.source, self.target)
        self.assertEqual(before, self.source.read_bytes())
        old, _, m, errors = compat.read(api, before)
        self.assertEqual(len(errors), 2)
        new, _, result, errors = compat.read(api, self.target.read_bytes())
        self.assertFalse(errors)
        self.assertEqual(new["frame.png"], old["frame.png"])
        for key in ("id", "author", "license", "version"):
            self.assertEqual(m[key], result[key])
        for line in (b'preedit: "#123456"', b'divider: "#ABCDEF"', b'divider: line'):
            self.assertIn(line, new["theme.yaml"])
        with self.assertRaises(FileExistsError):
            compat.export(api, self.source, self.source)
        self.assertEqual(before, self.source.read_bytes())

    def test_explicit_style(self):
        self.theme += "style:\n  divider: none\n"
        self.write()
        compat.export(api, self.source, self.target)
        with zipfile.ZipFile(self.target) as z:
            self.assertIn(b"divider: none", z.read("theme.yaml"))

    def reject(self, **kwargs):
        self.write(**kwargs)
        with self.assertRaises(ValueError):
            compat.export(api, self.source, self.target)
        self.assertFalse(self.target.exists())

    def test_no_downgrade(self):
        self.reject(version="1.0.7")

    def test_bad_hash(self):
        self.reject(tamper=True)

    def test_conflict(self):
        self.theme += '  preedit: "#000000"\n'
        self.reject()

    def test_unknown_field(self):
        self.skin += "future: 1\n"
        self.reject()

    def test_invalid_color(self):
        self.skin = self.skin.replace("#123456", "123")
        self.reject()


if __name__ == "__main__":
    unittest.main()
