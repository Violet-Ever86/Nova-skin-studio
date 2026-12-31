"""Exercise gallery validation without a network connection or a real creator's files."""
import hashlib
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import gallery


class PublicGallery(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name) / "sample"
        self.folder = self.root / "examples" / "作品"
        self.folder.mkdir(parents=True)
        self.art = self.root / "materials" / "素材" / "花.png"
        self.art.parent.mkdir(parents=True)
        data = (Path(__file__).parent / "fixtures/grid-lamp/source/lamp.png").read_bytes()
        self.art.write_bytes(data)
        (self.folder / "preview.png").write_bytes(data)
        digest = hashlib.sha256(data).hexdigest()
        self.design = dict(schema=1, version="1.0.0", mirrors=[False], images={digest: "materials/素材/花.png"},
                           doc=dict(id="sample", title="作品", author="作者", layers=[dict(asset=digest, opacity=1)]))
        self.save()
        (self.root / "theme.json").write_bytes(gallery.encode(dict(
            title="样例", version="1.0.0", author="作者", description="创作案例", license="MIT", source="原创")))

    def save(self):
        (self.folder / "design.json").write_bytes(gallery.encode(self.design))

    def inspect(self):
        return gallery.inspect(self.root, True, set())

    def test_public_index(self):
        theme = self.inspect()
        self.assertEqual(gallery.counts([theme]), (1, 1, 1))
        self.assertEqual(gallery.inspect(self.root, False, set()), theme)
        self.assertNotIn(b".novaplugin", gallery.homepage([theme]))

    def test_no_plugin_or_private_draft(self):
        for name in ("copy.novaplugin", "draft.json", "assets/unlisted.png"):
            with self.subTest(name=name):
                path = self.folder / name
                path.parent.mkdir(exist_ok=True)
                path.write_bytes(self.art.read_bytes())
                with self.assertRaises(ValueError):
                    self.inspect()
                path.unlink()

    def test_invalid_art(self):
        self.art.write_bytes(b"PK\x03\x04")
        with self.assertRaisesRegex(ValueError, "Invalid image"):
            self.inspect()

    def test_changed_image(self):
        self.art.write_bytes(self.art.read_bytes() + b"changed")
        with self.assertRaisesRegex(ValueError, "Invalid reference"):
            self.inspect()

    def test_parent_revision(self):
        self.design["doc"]["parent"] = dict(id="original", revision="a" * 64)
        self.save()
        self.inspect()
        for invalid in [dict(id="sample", revision="a" * 64), dict(id="original", revision="latest")]:
            self.design["doc"]["parent"] = invalid
            self.save()
            with self.assertRaisesRegex(ValueError, "parent"):
                self.inspect()

    def test_no_hidden_layer(self):
        self.design["doc"]["layers"][0]["opacity"] = 0
        self.save()
        with self.assertRaisesRegex(ValueError, "Hidden layer"):
            self.inspect()


if __name__ == "__main__":
    unittest.main()
