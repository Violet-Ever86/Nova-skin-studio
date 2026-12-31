"""Exercise gallery validation without a network connection or a real creator's files."""
import hashlib
import json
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

    def attach(self, role, payload):
        self.design["schema"] = 2
        path = self.folder / "effects" / (role + ".novafx")
        path.parent.mkdir(exist_ok=True)
        path.write_bytes(payload)
        self.design.setdefault("effects", {})[role] = gallery.asset(self.root, path)
        self.save()
        return path

    def atlas(self, anchor=b"background"):
        return b"NOVAFX 1\nanchor=" + anchor + b"\ncolumns=1\ndurations=100\n\n" + self.art.read_bytes()

    def test_public_index(self):
        theme = self.inspect()
        self.assertEqual(gallery.counts([theme]), (1, 1, 1))
        self.assertNotIn("kind", theme["examples"][0])
        self.assertEqual(gallery.inspect(self.root, False, set()), theme)
        self.assertNotIn(b".novaplugin", gallery.homepage([theme]))

    def test_v2_components_and_kinds(self):
        doc = self.design["doc"]
        doc.update(layers=[], style=dict(panel=dict(mode="classic")))
        digest, image = next(iter(self.design["images"].items()))
        self.design.update(schema=2, mirrors=[], images={})
        self.save()
        self.assertEqual(self.inspect()["examples"][0]["kind"], "basic")
        part = dict(asset=digest, slice=[1]*4, padding=[0]*4, opacity=100)
        doc.update(skinVersion=2, components={"chip_skin": part, "preedit_skin": part},
                   frameless=dict(asset="", corner=[0]*4, padding=[0]*4))
        self.design["images"][digest] = image
        self.save()
        self.assertEqual(self.inspect()["examples"][0]["kind"], "static")
        self.attach("motion", self.atlas())
        self.assertEqual(self.inspect()["examples"][0]["kind"], "motion")
        for key, value in (("slice", [2048]*4), ("padding", [0]*3), ("opacity", -1), ("asset", "b"*64)):
            with self.subTest(field=key):
                doc["components"]["chip_skin"] = dict(part, **{key: value})
                self.save()
                with self.assertRaisesRegex(ValueError, "component"):
                    self.inspect()
        doc["components"] = {"other": part}
        self.save()
        with self.assertRaisesRegex(ValueError, "slot"):
            self.inspect()

    def test_effects_round_trip(self):
        self.design["doc"]["frame"] = dict(asset=next(iter(self.design["images"])))
        self.attach("motion", self.atlas())
        self.attach("focus", self.atlas(b"glide"))
        self.attach("stage", b"NOVASTAGE 1\r\nheight 80\r\nwave 40 16 32 7 54\r\n")
        summary = self.inspect()
        self.assertEqual(summary["examples"][0]["kind"], "motion")
        self.assertEqual(summary["materials"], 1)
        self.assertEqual(gallery.inspect(self.root, False, set()), summary)
        files = json.loads((self.root / "theme.json").read_bytes())["files"]
        for f in self.design["effects"].values():
            self.assertIn(f, files)

    def test_legacy_and_empty_effects(self):
        self.design["doc"]["style"] = dict(panel=dict(mode="classic"))
        self.save()
        self.assertNotIn("kind", self.inspect()["examples"][0])
        for schema, effects in ((1, {}), (2, {}), (2, None), (2, {"unknown": {}})):
            self.design.update(schema=schema, effects=effects)
            self.save()
            with self.assertRaises(ValueError):
                self.inspect()

    def test_panel_validation(self):
        self.design["schema"] = 2
        for bad in (dict(mode="custom"), dict(cardBorder=0.3), dict(itemGap=-1), dict(local="private")):
            self.design["doc"]["style"] = dict(panel=bad)
            self.save()
            with self.assertRaisesRegex(ValueError, "panel"):
                self.inspect()

    def test_only_local_listed_effects(self):
        path = self.attach("motion", self.atlas())
        ref = self.design["effects"]["motion"]
        for change in ({"path": "examples/other/effects/motion.novafx"}, {"sha256": "0"*64},
                       {"extra": "no"}, {"path": "../outside.novafx"}):
            self.design["effects"]["motion"] = dict(ref, **change)
            self.save()
            with self.assertRaisesRegex(ValueError, "reference"):
                self.inspect()
        del self.design["effects"]
        self.save()
        with self.assertRaisesRegex(ValueError, "Unpaired"):
            self.inspect()
        self.design["effects"] = {"motion": ref}
        self.save()
        path.unlink()
        with self.assertRaisesRegex(ValueError, "reference"):
            self.inspect()

    def test_effect_role_header_and_limits(self):
        for role, payload in (("motion", self.atlas(b"stamp")), ("focus", self.atlas()),
                              ("motion", self.atlas().replace(b"columns", b"target=current\ncolumns")),
                              ("motion", self.atlas() + b"extra"), ("stage", self.atlas()),
                              ("stage", b"NOVASTAGE 1\nheight 80\nrun 1 2\n"),
                              ("stage", bytes((16 << 10) + 1)), ("focus", bytes((4 << 20) + 1))):
            with self.subTest(role=role, length=len(payload)):
                path = self.attach(role, payload)
                with self.assertRaises(ValueError):
                    self.inspect()
                path.unlink()
                del self.design["effects"]

    def test_native_effect_numbers_accept_leading_zeroes(self):
        zeros = b"0" * 4400
        self.design["doc"]["frame"] = dict(asset=next(iter(self.design["images"])))
        self.attach("motion", self.atlas().replace(b"=1", b"=" + zeros + b"1"))
        self.attach("stage", b"NOVASTAGE 1\nheight " + zeros + b"80\nwave 40 16 32 7 54\n")
        self.assertEqual(self.inspect()["examples"][0]["kind"], "motion")

    def test_v2_not_eligible_for_official_rebuild(self):
        self.attach("motion", self.atlas())
        job = dict(id="sample", version="1.0.0", sha256="0"*64, minimum=None, readme=None)
        receipt = dict(schema=2, authorized=True, githubUserId=10, communitySha256="1"*64,
                       official=True, plugins=[job])
        manifest = self.root / "theme.json"
        manifest.write_bytes(gallery.encode(dict(json.loads(manifest.read_bytes()), submission=receipt)))
        with self.assertRaisesRegex(ValueError, "官方代投"):
            self.inspect()
        # A separate legacy design remains eligible in a mixed-theme submission.
        other = self.root / "examples/other"
        other.mkdir()
        (other / "preview.png").write_bytes(self.art.read_bytes())
        design = dict(self.design, schema=1, doc=dict(self.design["doc"], id="other"))
        del design["effects"]
        (other / "design.json").write_bytes(gallery.encode(design))
        job["id"] = "other"
        manifest.write_bytes(gallery.encode(dict(json.loads(manifest.read_bytes()), submission=receipt)))
        self.assertEqual(len(self.inspect()["examples"]), 2)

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
