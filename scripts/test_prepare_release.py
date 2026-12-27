import hashlib
from pathlib import Path
import tempfile
import unittest
import zipfile

from prepare_release import prepare, render_notes
from refresh_draft_notes import draft_update


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.archive = self.root / "ForeverBar-Uploader-v1.1.0-win-x64-unsigned.zip"
        self.changelog = self.root / "CHANGELOG.md"
        self.changelog.write_text("# Changelog / Änderungen\n\n## 1.1.0\n\n### English\n\n- Current change\n\n### Deutsch\n\n- Aktuelle Änderung\n\n## 1.0.0\n\n### English\n\n- Old\n\n### Deutsch\n\n- Alt\n", encoding="utf-8")
        self.commit = "a" * 40
        self.contents = {name: b"test" for name in (
            "ForeverBar.Uploader.exe", "ForeverBar.Uploader.dll",
            "ForeverBar.Uploader.Core.dll", "LICENSE", "README.md", "PRIVACY.md",
            "CODE_SIGNING.md", "CHANGELOG.md",
        )}
        self.contents["BUILD-INFO.txt"] = (
            f"Signing status: UNSIGNED development candidate\r\nVersion: 1.1.0\r\n"
            f"Commit: {self.commit}\r\nGitHub Actions run: 42\r\n"
        ).encode("utf-8-sig")

    def build(self):
        with zipfile.ZipFile(self.archive, "w") as archive:
            for name, content in self.contents.items():
                archive.writestr(name, content)
        self.digest = hashlib.sha256(self.archive.read_bytes()).hexdigest()

    def prepare(self, version="1.1.0", commit=None, run_id="42", digest=None):
        prepare(self.archive, version, commit or self.commit, run_id,
                digest or self.digest, self.changelog)

    def test_valid_package(self):
        self.build()
        self.prepare(digest="sha256:" + self.digest)
        self.assertEqual(
            self.archive.with_name(self.archive.name + ".sha256").read_text(),
            f"{self.digest}  {self.archive.name}\n",
        )
        notes = (self.root / "release-notes.md").read_text(encoding="utf-8")
        self.assertIn("Aktuelle Änderung", notes)
        self.assertIn("Current change", notes)
        self.assertIn("Do not disable Windows security protections.", notes)
        self.assertIn("Windows-Sicherheitsmechanismen nicht deaktivieren.", notes)
        self.assertNotIn("- Old", notes)
        self.assertNotIn("- Alt", notes)
        self.assertIn("unsignierte", notes.lower())
        self.assertIn(self.commit, notes)

    def test_wrong_digest(self):
        self.build()
        with self.assertRaisesRegex(ValueError, "SHA-256 mismatch"):
            self.prepare(digest="0" * 64)

    def test_wrong_commit(self):
        self.build()
        with self.assertRaisesRegex(ValueError, "Unexpected build information"):
            self.prepare(commit="b" * 40)

    def test_wrong_run(self):
        self.build()
        with self.assertRaisesRegex(ValueError, "Unexpected build information"):
            self.prepare(run_id="43")

    def test_wrong_version(self):
        self.build()
        with self.assertRaisesRegex(ValueError, "Unexpected build information"):
            self.prepare(version="1.2.0")

    def test_missing_file(self):
        del self.contents["LICENSE"]
        self.build()
        with self.assertRaisesRegex(ValueError, "Missing release files"):
            self.prepare()

    def test_missing_changelog(self):
        self.changelog.write_text("## 2.0.0\n- Future\n", encoding="utf-8")
        self.build()
        with self.assertRaisesRegex(ValueError, "No changelog section"):
            self.prepare()

    def test_missing_translation(self):
        self.changelog.write_text("## 1.1.0\n- Only one language\n", encoding="utf-8")
        self.build()
        with self.assertRaisesRegex(ValueError, "must contain English and Deutsch"):
            self.prepare()


class DraftRefreshTests(unittest.TestCase):
    def setUp(self):
        self.commit = "a" * 40
        self.digest = "b" * 64
        self.source = "## 1.1.0\n\n- Aktuelle Änderung\n"
        self.current = "## 1.1.0\n\n### English\n\n- Current change\n\n### Deutsch\n\n- Aktuelle Änderung\n"
        self.release = {
            "tag_name": "v1.1.0",
            "draft": True,
            "prerelease": True,
            "target_commitish": self.commit,
            "body": f"- Quellcode / source commit: `{self.commit}`\n- GitHub Actions run: 42\n- SHA-256: `{self.digest}`",
            "assets": [
                {"name": "ForeverBar-Uploader-v1.1.0-win-x64-unsigned.zip", "digest": "sha256:" + self.digest},
                {"name": "ForeverBar-Uploader-v1.1.0-win-x64-unsigned.zip.sha256"},
            ],
        }

    def test_refresh_description_only(self):
        update = draft_update(self.release, "1.1.0", self.current, self.source)
        self.assertEqual(set(update), {"tag_name", "target_commitish", "name", "body"})
        self.assertEqual(update["tag_name"], "v1.1.0")
        self.assertEqual(update["target_commitish"], self.commit)
        self.assertIn("Current change", update["body"])
        self.assertIn("Aktuelle Änderung", update["body"])
        self.assertIn(self.commit, update["body"])
        self.assertIn(self.digest, update["body"])
        self.assertIn("GitHub Actions run: 42", update["body"])

    def test_recover_placeholder_tag(self):
        self.release["tag_name"] = "untagged-995874d866abe1719ba1"
        self.release["body"] = "## ForeverBar Uploader 1.1.0\n\n" + self.release["body"]
        update = draft_update(self.release, "1.1.0", self.current, self.source)
        self.assertEqual(update["tag_name"], "v1.1.0")
        self.assertEqual(update["target_commitish"], self.commit)
        self.assertNotIn("draft", update)
        self.assertNotIn("prerelease", update)
        self.assertNotIn("assets", update)

    def test_placeholder_other_version_rejected(self):
        self.release["tag_name"] = "untagged-995874d866abe1719ba1"
        self.release["body"] = "## ForeverBar Uploader 9.0.0\n\n" + self.release["body"]
        with self.assertRaisesRegex(ValueError, "does not identify"):
            draft_update(self.release, "1.1.0", self.current, self.source)

    def test_wrong_named_tag_rejected(self):
        self.release["tag_name"] = "v9.0.0"
        with self.assertRaisesRegex(ValueError, "unpublished"):
            draft_update(self.release, "1.1.0", self.current, self.source)

    def test_published_release_rejected(self):
        self.release["draft"] = False
        with self.assertRaisesRegex(ValueError, "unpublished"):
            draft_update(self.release, "1.1.0", self.current, self.source)

    def test_changed_source_changes_rejected(self):
        with self.assertRaisesRegex(ValueError, "German changelog differs"):
            draft_update(self.release, "1.1.0", self.current, self.source.replace("Aktuelle", "Andere"))

    def test_wrong_digest_rejected(self):
        self.release["assets"][0]["digest"] = "sha256:" + "c" * 64
        with self.assertRaisesRegex(ValueError, "does not match"):
            draft_update(self.release, "1.1.0", self.current, self.source)

    def test_second_refresh(self):
        update = draft_update(self.release, "1.1.0", self.current, self.source)
        self.release.update(update)
        self.assertEqual(update, draft_update(self.release, "1.1.0", self.current, self.source))


if __name__ == "__main__":
    unittest.main()
