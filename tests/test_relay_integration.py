"""Opt-in desktop test with simulated GitHub and real offline official scripts."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import gallery
import relay
from prepare_official import git


@unittest.skipUnless(os.getenv("STUDIO_TEST_THEME"), "Provide a local project plugin to exercise the Windows client")
class RelayIntegration(unittest.TestCase):
    def test_round_trip(self):
        plugin = Path(os.environ["STUDIO_TEST_THEME"]).resolve()
        studio = Path(os.getenv("STUDIO_TEST_BUILDER", ROOT / "windows/bin/Release/net10.0-windows/win-x64/NovaSkinStudio.exe"))
        with tempfile.TemporaryDirectory() as tmp:
            work = Path(tmp)
            subprocess.run(["dotnet", "run", "--project", "tests/windows", "-c", "Release", "--no-build",
                            "--", "--test-github", str(plugin), str(work)], cwd=ROOT, check=True, timeout=120)
            folder = work / "skins/test-theme"
            self.assertFalse(list(folder.rglob("*.novaplugin")))
            gallery.inspect(folder, True, set())
            git(work, "init", "-b", "gallery")
            git(work, "add", "skins")
            git(work, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "Review")
            meta = json.loads((folder / "theme.json").read_bytes())
            pid = meta["submission"]["plugins"][0]["id"]
            relay.build(work, folder.name, pid, ROOT / "out/official-pr-base", studio)
            self.assertFalse(list(work.rglob("*.novaplugin")))


if __name__ == "__main__":
    unittest.main()
