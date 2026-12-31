"""A pending review request binds inputs but cannot approve or execute them."""

import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import prepare_shader_review as review


class ShaderReviewTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.source = self.root / "星空.hlsl"
        self.source.write_bytes(b'#include "missing.hlsli"\r\n// private text')
        self.common = self.root / "common.hlsli"
        self.common.write_bytes(b"// common")
        self.fallback = ROOT / "examples/effects/fireflies.novafx"
        self.output = self.root / "request.json"

    def prepare(self, **changes):
        args = dict(effect_id="test-sky", version="1.0.0-beta.1", license_id="MIT",
                    sources=[self.source, self.common], fallback=self.fallback, output=self.output)
        return review.prepare(**(args | changes))

    def test_explicit_files_only(self):
        self.prepare()
        raw = self.output.read_bytes()
        data = json.loads(raw)
        self.assertEqual(data["status"], "pending")
        self.assertEqual([data[k] for k in ("id", "version", "license")], ["test-sky", "1.0.0-beta.1", "MIT"])
        self.assertNotIn(self.root.name.encode(), raw)
        self.assertNotIn(b"private text", raw)
        self.assertNotIn(b"missing.hlsli", raw)
        for file, item in zip([self.common, self.source, self.fallback], [*data["sources"], data["fallback"]], strict=True):
            self.assertEqual(item["name"], file.name)
            self.assertEqual(item["bytes"], file.stat().st_size)
            self.assertEqual(item["sha256"], hashlib.sha256(file.read_bytes()).hexdigest())
        self.assertFalse(data["fallback"]["requiresTargetApi"])
        self.assertEqual(data["fallback"]["attachment"], "motion.novafx")
        second = self.root / "second.json"
        self.prepare(output=second, sources=[self.common, self.source])
        self.assertEqual(raw, second.read_bytes())

    def test_reject_overwrite_or_duplicate_names(self):
        self.prepare()
        original = self.output.read_bytes()
        with self.assertRaises(FileExistsError):
            self.prepare(version="1.1")
        self.assertEqual(original, self.output.read_bytes())
        for output in (self.source, self.fallback, self.root / "theme.novaplugin"):
            with self.assertRaises(ValueError):
                self.prepare(output=output)
        duplicate = self.root / "nested" / "COMMON.HLSLI"
        duplicate.parent.mkdir()
        duplicate.write_bytes(b"other")
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            self.prepare(sources=[self.common, duplicate], output=self.root / "other.json")

    def test_invalid_input_leaves_no_output(self):
        for change in [dict(effect_id="../sky"), dict(version="latest"), dict(license_id="C:/private"),
                       dict(license_id=" "), dict(sources=[]), dict(sources=[self.root])]:
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.prepare(**change)
        file = self.root / "bad.novafx"
        original = self.fallback.read_bytes()
        for bad in [original[:-1], b"not a fallback", original.replace(b"\n\n", b"\nshader=raw\n\n", 1),
                    original.replace(b"\n\n", b"\ntarget=current\n\n", 1)]:
            file.write_bytes(bad)
            with self.assertRaises(ValueError):
                self.prepare(fallback=file)
        self.assertFalse(self.output.exists())

    def test_cli_warns_about_new_target_without_running_sources(self):
        source = self.root / "untrusted.py"
        source.write_bytes(b'open("executed", "w").close()')
        file = self.root / "target.novafx"
        old = (ROOT / "examples/effects/butterfly.novafx").read_bytes()
        file.write_bytes(old.replace(b"\n\n", b"\ntarget=current\n\n", 1))
        result = subprocess.run([sys.executable, "-I", "-B", ROOT / "tools/prepare_shader_review.py",
                                 "--id", "focus", "--version", "1.0", "--license", "MIT",
                                 "--fallback", file, "--output", self.output, source],
                                cwd=self.root, capture_output=True, check=True)
        self.assertFalse((self.root / "executed").exists())
        self.assertIn(b"Warning: target", result.stdout)
        data = json.loads(self.output.read_bytes())["fallback"]
        self.assertEqual(data["attachment"], "focus.novafx")
        self.assertTrue(data["requiresTargetApi"])
        self.assertEqual(data["target"], "current")


if __name__ == "__main__":
    unittest.main()
