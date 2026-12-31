"""Local Git fixtures. No token, upstream checkout or live pull request required."""
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import gallery
from prepare_official import git
import review_gallery as review


class GalleryReview(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.repo = Path(scratch.name)
        git(self.repo, "init", "-b", "gallery")
        git(self.repo, "config", "user.name", "Test")
        git(self.repo, "config", "user.email", "test@example.invalid")
        self.theme = self.repo / "skins/demo"
        self.theme.mkdir(parents=True)
        self.image = self.theme / "materials/桃花.png"
        self.image.parent.mkdir()
        self.image.write_bytes((Path(__file__).parent / "fixtures/grid-lamp/source/lamp.png").read_bytes())
        self.doc = dict(id="demo", title="桃花", author="示例", description="素材", source="原创",
                        version="1.0.0", license="CC0", allowRemix=True, examples={})
        self.receipt = dict(schema=2, authorized=True, official=False, plugins=[],
                            communitySha256="a"*64, githubUserId=23)
        self.manifest = self.theme / "theme.json"
        self.index = self.repo / "catalog.json"
        self.write(self.doc)

    def write(self, data):
        self.manifest.write_bytes(gallery.encode(data))

    def commit(self):
        git(self.repo, "add", "-A")
        git(self.repo, "commit", "-qm", "Fixture")
        return git(self.repo, "rev-parse", "HEAD")

    def baseline(self, owner=None):
        if owner:
            self.write(dict(self.doc, submission=dict(self.receipt, githubUserId=owner)))
        summary = gallery.inspect(self.theme, True, set())
        self.index.write_bytes(gallery.encode(dict(schema=2, revision=self.commit(), themes=[summary])))
        return self.commit()

    def evaluate(self, base, trusted=(23,), **changes):
        head = self.commit()
        pr = dict(state="open", draft=False, user=dict(id=23), head=dict(sha=head),
                  base=dict(sha=base, ref="gallery", repo=dict(full_name=review.relay.STUDIO)))
        pr.update(changes)
        with patch.object(review.relay, "api", return_value=pr):
            return review.review(self.repo, 2, head, base, trusted)

    def test_preindexed_consent_only_for_unbound_theme(self):
        base = self.baseline()
        self.write(dict(self.doc, submission=self.receipt))
        theme, reasons = self.evaluate(base)
        self.assertEqual(theme, "demo")
        self.assertIn("历史主题需要核对归属", reasons)

    def test_bound_update_accepts_editor_manifest_without_generated_files(self):
        base = self.baseline(23)
        self.write(dict(self.doc, submission=self.receipt, version="1.1.0"))
        incoming = self.manifest.read_bytes()
        self.assertEqual(self.evaluate(base), ("demo", []))
        self.assertEqual(self.manifest.read_bytes(), incoming)
        self.assertEqual(git(self.repo, "status", "--porcelain"), "")

    def add_motion_example(self, corrupt=False):
        folder = self.theme / "examples/demo"
        effect = folder / "effects/motion.novafx"
        effect.parent.mkdir(parents=True)
        png = self.image.read_bytes()
        (folder / "preview.png").write_bytes(png)
        if corrupt:
            # Damage the pixels while retaining a well-formed envelope and matching manifest hash.
            i = png.index(b"IDAT") + 4
            png = png[:i] + bytes([png[i] ^ 1]) + png[i+1:]
        effect.write_bytes(b"NOVAFX 1\nanchor=background\ncolumns=1\ndurations=50\n\n" + png)
        image = gallery.asset(self.theme, self.image)
        part = dict(asset=image["sha256"], slice=[1]*4, padding=[0]*4, opacity=100)
        doc = dict(schemaVersion=1, id="one", title="案例", author="示例", source="原创", license="CC0",
                   style=dict(colors={}), skinVersion=2, components={"chip_skin": part}, layers=[])
        design = dict(schema=2, version="1.0.0", doc=doc, rows={}, elements={}, columnGap=12, cardRadius=10,
                      rowHeight=1.5, chipHeight=1.6, chipRadius=6, mirrors=[], images={image["sha256"]: image["path"]},
                      effects={"motion": gallery.asset(self.theme, effect)})
        (folder / "design.json").write_bytes(gallery.encode(design))
        self.write(dict(self.doc, submission=self.receipt, version="1.1.0", examples={"examples/demo/design.json": "one"}))

    def test_review_v2_design_and_atlas(self):
        base = self.baseline(23)
        self.add_motion_example()
        self.assertEqual(self.evaluate(base), ("demo", []))

    def test_review_decodes_effect_atlas(self):
        base = self.baseline(23)
        self.add_motion_example(corrupt=True)
        with self.assertRaises((OSError, SyntaxError)):
            self.evaluate(base)

    def test_unknown_author_requires_review_even_with_valid_submission(self):
        base = self.baseline(23)
        self.write(dict(self.doc, submission=self.receipt, version="1.1.0"))
        self.assertIn("该账号尚未列入可信作者", self.evaluate(base, trusted=())[1])

    def test_wrong_owner_even_if_trusted(self):
        base = self.baseline(22)
        self.write(dict(self.doc, submission=self.receipt, version="1.1.0"))
        with self.assertRaisesRegex(ValueError, "原投稿账号"):
            self.evaluate(base)

    def test_spoofed_submitter(self):
        base = self.baseline()
        self.write(dict(self.doc, submission=self.receipt))
        with self.assertRaisesRegex(ValueError, "发起人"):
            self.evaluate(base, user=dict(id=42))

    def test_extra_workflow_and_moved_head(self):
        base = self.baseline()
        self.write(dict(self.doc, submission=self.receipt))
        (self.repo / "unexpected.py").write_text("raise SystemExit()", encoding="utf8")
        with self.assertRaisesRegex(ValueError, "一个主题"):
            self.evaluate(base)
        self.write(dict(self.doc, submission=self.receipt, version="1.1.0"))
        with self.assertRaisesRegex(ValueError, "提交发生变化"):
            self.evaluate(base, head=dict(sha="0"*40))

    def test_image_header_is_not_sufficient(self):
        base = self.baseline()
        self.write(dict(self.doc, submission=self.receipt, version="1.1.0"))
        self.image.write_bytes(self.image.read_bytes()[:12])
        with self.assertRaises(OSError):
            self.evaluate(base)

    def test_private_paths_and_stale_manifest(self):
        base = self.baseline()
        self.write(dict(self.doc, submission=self.receipt, version="1.1.0", files=[]))
        with self.assertRaisesRegex(ValueError, "清单"):
            self.evaluate(base)
        (self.theme / "materials/.draft.png").write_bytes(self.image.read_bytes())
        with self.assertRaisesRegex(ValueError, "私有"):
            self.evaluate(base)

    def test_changed_project_without_version_bump(self):
        base = self.baseline(23)
        self.write(dict(self.doc, submission=self.receipt, title="新版"))
        with self.assertRaisesRegex(ValueError, "提高主题版本"):
            self.evaluate(base)

    def test_version_order(self):
        releases = ["1-alpha", "1.0-beta.3", "1.0-rc.1", "v1.0.0", "1.0.0.1"]
        keys = [review.version(v) for v in releases]
        self.assertEqual(keys, sorted(keys))
        self.assertEqual(review.version("v1.0.0"), review.version("1"))
        for bad in ("next", "0.0.", "1.0+build"):
            with self.assertRaises(ValueError):
                review.version(bad)


if __name__ == "__main__":
    unittest.main()
