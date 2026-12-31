"""Run from the studio root with python -X utf8 -B tests/test_theme_spec.py."""
from collections import Counter
from contextlib import redirect_stderr, redirect_stdout
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import check_theme


class ThemeSpecTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.path = self.root / "schema" / "theme_spec.json"
        self.path.parent.mkdir()
        self.fields = check_theme.studio_fields()

    def run_check(self, expected):
        output = io.StringIO()
        with redirect_stdout(output), redirect_stderr(output):
            code = check_theme.main([str(self.root)])
        self.assertEqual(code, expected, output.getvalue())
        return output.getvalue()

    def save(self, version=2):
        spec = dict(spec_version=version, yaml_version=1,
                    fields=[dict(key=key, **value) for key, value in self.fields.items()])
        self.path.write_text(json.dumps(spec), encoding="utf-8-sig")

    def test_studio_ui_contract(self):
        fields = self.fields
        self.assertEqual(Counter(f["kind"] for f in fields.values()), dict(number=13, color=19, text=6, choice=15))
        self.assertEqual(fields["style/selected_char"]["default"], "underline")
        self.assertEqual(fields["style/preview_alt"]["default"], "solid")
        self.assertEqual(fields["layout/edge"]["default"], 10)
        self.assertEqual(fields["layout/row_height"], dict(kind="number", min=1.1, max=2.5, default=1.5, step=.05))
        self.assertEqual(fields["font/preedit_face"], dict(kind="text"))
        self.assertEqual(fields["font/preedit_size"]["nonzero_min"], 8)
        self.assertEqual(fields["layout/mode"]["choices"], ["classic", "horizontal", "input_box", "segmented"])
        self.assertIn("colors/card_border", fields)

    def test_presentation_changes_are_ignored(self):
        self.fields["style/chip_fill"]["choices"].reverse()
        self.fields["layout/edge"].update(label="边缘", note="新版说明")
        self.fields["colors/text"].update(default="#ffffff")
        self.save()
        self.assertIn(f"{len(self.fields)} 个字段", self.run_check(0))

    def test_schema_changes_are_reported_together(self):
        self.fields["layout/new_mode"] = dict(kind="text")
        del self.fields["style/branch"]
        self.fields["layout/row_height"].update(min=1, max=4, step=.1, default=2)
        self.fields["style/selected_char"]["choices"].append("dot")
        self.fields["font/preedit_size"]["nonzero_min"] = 6
        self.fields["colors/blue"].update(status="deprecated")
        self.save(version=3)
        report = self.run_check(1)
        for token in ["spec_version", "+ layout/new_mode", "- style/branch", "layout/row_height min",
                      "layout/row_height max", "layout/row_height step", "layout/row_height default",
                      "style/selected_char choices", "dot", "font/preedit_size nonzero_min", "deprecated"]:
            self.assertIn(token, report)

    def test_input_errors(self):
        self.run_check(2)
        self.path.write_text("{", encoding="utf-8")
        self.run_check(2)
        self.path.write_text('{"fields":[{"key":"a"},{"key":"a"}]}', encoding="utf-8")
        self.assertIn("重复", self.run_check(2))

    def test_whitespace_and_studio_changes(self):
        for path in ("windows/Document.cs", "windows/ThemePackage.cs", "windows/Palette.cs",
                     "src/formats/project.cpp", "src/formats/export.cpp"):
            text = (check_theme.ROOT / path).read_text(encoding="utf-8")
            file = self.root / path
            file.parent.mkdir(exist_ok=True, parents=True)
            text = text.replace(",", ",\n    ").replace(" == ", "==").replace('theme.Get(', 'theme.Get ( ')
            file.write_text(text, encoding="utf-8")
        self.assertEqual(check_theme.studio_fields(self.root), self.fields)
        palette = self.root / "windows/Palette.cs"
        palette.write_text(palette.read_text(encoding="utf-8").replace('"card_border"', '"future"'), encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "card_border"):
            check_theme.studio_fields(self.root)


if __name__ == "__main__":
    unittest.main()
