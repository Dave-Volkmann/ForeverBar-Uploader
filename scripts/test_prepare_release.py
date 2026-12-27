import hashlib
from pathlib import Path
import tempfile
import unittest
import zipfile

from prepare_release import prepare


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.archive = self.root / "ForeverBar-Uploader-v1.1.0-win-x64-unsigned.zip"
        self.changelog = self.root / "CHANGELOG.md"
        self.changelog.write_text("# Änderungen\n\n## 1.1.0\n\n- Aktuelle Änderung\n\n## 1.0.0\n\n- Alt\n", encoding="utf-8")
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


if __name__ == "__main__":
    unittest.main()
