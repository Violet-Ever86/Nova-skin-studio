"""Offline checks for the GitHub community PR to official PR handoff."""
import base64
from datetime import datetime
from io import StringIO
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import gallery
import relay
from prepare_official import git


class RelayTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.job = dict(id="demo", version="1.0.0", sha256="a"*64, readme=None, minimum=None)
        self.receipt = dict(schema=2, authorized=True, official=True, communitySha256="b"*64,
                            githubUserId=23, plugins=[self.job])
        self.meta = dict(submission=self.receipt)
        self.entries = [dict(id="demo", version="1.0.0")]
        self.pr = dict(merged_at="today", user=dict(id=23), head=dict(sha="d"*40), changed_files=1,
                       base=dict(ref="gallery", repo=dict(full_name=relay.STUDIO)))
        self.approved = dict(pr=10, theme="sample", id="demo", version="1.0.0", sha256="a"*64,
                             prHead="d"*40, upstream="a"*40, forkHead="b"*40)
        self.approval = self.root / "approved.json"
        self.approval.write_bytes(gallery.encode(dict(schema=1, approved=[self.approved])))
        self.public = dict(self.meta, id="sample", author="作者", license="CC BY-NC-SA 4.0",
                           examples={"examples/玫瑰 窗/design.json": "demo"})
        entry = dict(id="demo", version="1.0.0", name="哥特 · 玫瑰窗", author="作者", license="CC BY-NC-SA 4.0")
        (self.root / "registry.json").write_bytes(gallery.encode(dict(plugins=[entry])))
        self.options = dict(publish=True, metadata=self.public, approval=self.approval, pr_head="d"*40)

    def test_consent_scope(self):
        gallery.check_submission(self.meta, self.entries)
        gallery.check_submission(dict(submission=dict(self.receipt, official=False, plugins=[])), self.entries)
        for changes in [dict(authorized=False), dict(official=False), dict(githubUserId=True), dict(plugins=[]),
                        dict(plugins=[self.job]*2), dict(plugins=[dict(self.job, version="2")])]:
            with self.assertRaises(ValueError):
                gallery.check_submission(dict(submission=dict(self.receipt, **changes)), self.entries)

    def test_one_plugin_from_series(self):
        entries = self.entries + [dict(id="other", version="2.0.0")]
        job = dict(self.job, description="Single case", preserveResolution=True)
        gallery.check_submission(dict(submission=dict(self.receipt, plugins=[job])), entries)
        for jobs in [[job, job], [dict(job, id="unknown")], [dict(job, id="other")],
                     [dict(job, preserveResolution=1)], [dict(job, description="one\ntwo")],
                     [dict(job, unexpected=True)], [None]]:
            with self.subTest(jobs=jobs), self.assertRaises(ValueError):
                gallery.check_submission(dict(submission=dict(self.receipt, plugins=jobs)), entries)
        with patch.object(relay, "snapshot", return_value=("revision", self.root)), \
             patch.object(relay, "read_json", return_value=self.meta), patch.object(relay, "git"), \
             self.assertRaisesRegex(ValueError, "No consent for this plugin"):
            relay.build(self.root, "demo", "other", self.root, self.root)

    def test_pr_identity(self):
        relay.verify_author(self.pr, self.meta)
        for changes in [dict(merged_at=None), dict(user=dict(id=22)), dict(base=dict(self.pr["base"], ref="main"))]:
            with self.assertRaises(ValueError):
                relay.verify_author(dict(self.pr, **changes), self.meta)

    def test_approved_contents(self):
        content = base64.b64encode(gallery.encode(self.meta)).decode()
        with patch.object(relay, "remote", return_value="revision"), \
             patch.object(relay, "api", side_effect=[self.pr, [dict(filename=f"skins/{self.root.name}/theme.json")],
                 dict(encoding="base64", content=content),
                 dict(truncated=False, tree=[dict(path=f"skins/{self.root.name}/new", sha="d"*40, type="blob")])]):
            with self.assertRaisesRegex(ValueError, "files do not match"):
                relay.verify_live(self.root, "revision", self.root, self.meta, 4)

    def test_unrelated_pr_cannot_prove_consent(self):
        for path in ["skins/unrelated/theme.json", f"skins/{self.root.name}/README.md"]:
            with patch.object(relay, "remote", return_value="revision"), \
                 patch.object(relay, "api", side_effect=[self.pr, [dict(filename=path)]]), \
                 self.assertRaisesRegex(ValueError, "this theme only"):
                relay.verify_live(self.root, "revision", self.root, self.meta, 4)

    def test_private_files_and_changed_snapshot(self):
        git(self.root, "init", "-b", "gallery")
        folder = self.root / "skins/demo"
        folder.mkdir(parents=True)
        (folder / "theme.json").write_bytes(b"{}")
        git(self.root, "add", "skins")
        git(self.root, "-c", "user.name=Test", "-c", "user.email=test@example.invalid", "commit", "-qm", "theme")
        (folder / "theme.json").write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "differs"):
            relay.snapshot(self.root.resolve(), "demo", self.root / "stage")
        with self.assertRaises(ValueError):
            relay.snapshot(self.root.resolve(), "../demo", self.root / "stage")

    def test_pending_job(self):
        fork = dict(fork=True, parent=dict(full_name=relay.UPSTREAM))
        pull = dict(state="open", head=dict(repo=dict(full_name=relay.FORK)))
        with patch.object(relay, "api", side_effect=[fork, [pull]]), self.assertRaises(ValueError):
            relay.ensure_idle(self.root)
        with patch.object(relay, "api", return_value=dict(fork=False)), self.assertRaises(ValueError):
            relay.ensure_idle(self.root)

    def test_maintainer_approval_binds_exact_candidate(self):
        def verify(approved):
            self.approval.write_bytes(gallery.encode(dict(schema=1, approved=approved)))
            relay.verify_approval(self.approval, 10, "sample", self.job, "d"*40, "a"*40, "b"*40)
        verify([self.approved])
        for approvals in [[], [self.approved] * 2] + [
                [dict(self.approved, **{k: "changed"})] for k in self.approved]:
            with self.subTest(approvals=approvals), self.assertRaises(ValueError):
                verify(approvals)
        for mode in ["publish", "check_publish"]:
            with self.assertRaisesRegex(ValueError, "approval"):
                relay.build(self.root, "sample", "demo", self.root, self.root, **{mode: 10})

    def test_submission_links_the_workflow_release_record(self):
        for sha in ("e" * 40, "", "broken](https://example.org)"):
            with patch.dict(relay.os.environ, {"GITHUB_SHA": sha}):
                _, body = relay.submission_text(self.root, self.public, self.job, 10, "d" * 40)
                self.assertEqual("approved.json" in body, len(sha) == 40)
                self.assertNotIn("example.org", body)

    def test_closed_pr_on_previous_base_blocks_replay(self):
        fork = dict(fork=True, parent=dict(full_name=relay.UPSTREAM))
        prior = dict(state="closed", created_at="2020-01-01T00:00:00Z",
                     head=dict(ref="studio/1/demo/eeeeeeeeeeee", repo=dict(full_name=relay.FORK)))
        for changes in [dict(title="投稿主题 demo 1.0.0"), dict(title="Renamed", body=relay.marker(self.job))]:
            with patch.object(relay, "api", side_effect=[fork, [dict(prior, **changes)]]), \
                 self.assertRaisesRegex(ValueError, "Already submitted"):
                relay.ensure_idle(self.root, self.job)

    def test_removed_marker_uses_original_registry(self):
        pull = dict(title="Closed", head=dict(ref="studio/77/demo/eeeeeeeeeeee", sha="b"*40))
        saved = gallery.encode(dict(plugins=[self.job]))
        with patch.object(relay, "api", return_value=dict(encoding="base64", content=base64.b64encode(saved))) as api:
            self.assertTrue(relay.duplicate_submission(self.root, pull, self.job))
            self.assertFalse(relay.duplicate_submission(self.root, pull, dict(self.job, version="1.1.0")))
            self.assertIn("registry.json?ref=" + "b"*40, api.call_args.args[1])

    def test_daily_limit_in_beijing(self):
        fork = dict(fork=True, parent=dict(full_name=relay.UPSTREAM))
        def pull(created, owner=relay.FORK, branch="studio/1/another/abc"):
            return dict(state="closed", title="previous", created_at=created,
                        head=dict(ref=branch, repo=dict(full_name=owner)))
        with patch.object(relay, "datetime", wraps=datetime) as clock:
            clock.now.return_value = datetime(2026, 12, 29, 0, 15, tzinfo=relay.BEIJING)
            other = [pull("2026-12-28T16:01:00Z", owner="other/nova-plugins"),
                     pull("2026-12-28T16:02:00Z", branch="fix"),
                     pull("2026-12-28T15:59:59Z")]
            with patch.object(relay, "api", side_effect=[fork, other]):
                relay.ensure_idle(self.root, self.job)
            with patch.object(relay, "api", side_effect=[fork, [other[0]] * 100, [pull("2026-12-28T16:00:00Z")]]), \
                 self.assertRaisesRegex(ValueError, "Daily studio"):
                relay.ensure_idle(self.root, self.job)

    def test_stage_only(self):
        fork = dict(fork=True, parent=dict(full_name=relay.UPSTREAM))
        with patch.object(relay, "api", side_effect=[fork]) as api, \
             patch.object(relay, "remote", side_effect=[None, "a"*40, "b"*40]), \
             patch.object(relay, "git", return_value="b"*40) as command:
            relay.deliver(self.root, "a"*40, self.job, 10, publish=False)
            self.assertEqual(command.call_args.args[1:], ("push", "https://github.com/" + relay.FORK + ".git",
                                                        "HEAD:refs/heads/studio/10/demo/aaaaaaaaaaaa"))
            api.assert_called_once_with(self.root, "repos/" + relay.FORK)

    def test_only_publish_verified_fork(self):
        fork = dict(fork=True, parent=dict(full_name=relay.UPSTREAM))
        rev, head = "a"*40, "b"*40
        for remote, staged, error in [(None, "", "Stage and review"), (head, "changed", "different parent")]:
            with patch.object(relay, "api", side_effect=[fork, []]), patch.object(relay, "remote", return_value=remote), \
                 patch.object(relay, "git", return_value=staged), self.assertRaisesRegex(ValueError, error):
                relay.deliver(self.root, rev, self.job, 10, **self.options)
        with patch.object(relay, "api", side_effect=[fork, [], [], dict(html_url="mock")]) as api, \
             patch.object(relay, "remote", side_effect=[head, head, rev]), \
             patch.object(relay, "git"), patch.object(relay, "verify_staged") as verify:
            relay.deliver(self.root, rev, self.job, 10, **self.options)
            verify.assert_called_once_with(self.root, rev, head)
            self.assertIn("head=Violet-Ever86:studio/10/demo/aaaaaaaaaaaa", api.call_args.args)
            self.assertIn("title=投稿主题「哥特 · 玫瑰窗」1.0.0", api.call_args.args)
            body = api.call_args.args[-1]
            for text in ["作者", "23", "CC BY-NC-SA 4.0", "demo", f"{relay.STUDIO}/pull/10",
                         "https://raw.githubusercontent.com/", "%20", "/preview.png", relay.marker(self.job)]:
                self.assertIn(text, body)

    def test_check_publish_never_pushes_or_posts(self):
        fork = dict(fork=True, parent=dict(full_name=relay.UPSTREAM))
        with patch.object(relay, "api", side_effect=[fork, [], []]) as api, \
             patch.object(relay, "remote", side_effect=["b"*40, "b"*40, "a"*40]), \
             patch.object(relay, "git") as command, patch.object(relay, "verify_staged") as verify, \
             patch("sys.stdout", new_callable=StringIO) as output:
            relay.deliver(self.root, "a"*40, self.job, 10, check_only=True, **self.options)
            verify.assert_called_once()
            self.assertIn("哥特 · 玫瑰窗", output.getvalue())
            self.assertTrue(all("POST" not in call.args for call in api.call_args_list))
            self.assertTrue(all("push" not in call.args for call in command.call_args_list))

    def test_restaging_only_tolerates_registry_clock(self):
        git(self.root, "init", "-b", "main")
        def commit():
            git(self.root, "-c", "user.name=Test", "-c", "user.email=test@example.invalid",
                "commit", "-qm", "Local", "--allow-empty")
            return git(self.root, "rev-parse", "HEAD")
        base = commit()
        registry = self.root / "registry.json"
        data = dict(updated_at="2026-12-28T01:00:00Z", plugins=[self.job])
        registry.write_bytes(gallery.encode(data))
        git(self.root, "add", "registry.json")
        head = commit()
        git(self.root, "fetch", "-q", ".", "main")
        registry.write_bytes(gallery.encode(dict(data, updated_at="2026-12-28T02:00:00Z")))
        git(self.root, "add", "registry.json")
        relay.verify_staged(self.root, base, head)
        registry.write_bytes(gallery.encode(dict(data, plugins=[])))
        git(self.root, "add", "registry.json")
        with self.assertRaisesRegex(ValueError, "differs"):
            relay.verify_staged(self.root, base, head)


if __name__ == "__main__":
    unittest.main()
