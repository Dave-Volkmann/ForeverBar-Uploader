from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
from clickonce_release import previous_version, notes, hosted, URL
import io


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.manifest = self.root / "current.application"

    def test_only_newer_version(self):
        self.manifest.write_text('<assembly><assemblyIdentity version="1.2.0.0"/></assembly>')
        previous_version(self.manifest, "1.2.1.0")
        for version in ("1.2.0.0", "1.1.9.0"):
            with self.assertRaises(ValueError):
                previous_version(self.manifest, version)
        self.manifest.write_bytes(b"")
        previous_version(self.manifest, "1.2.0.0")

    def test_invalid_prior_manifest(self):
        self.manifest.write_text('<assembly><assemblyIdentity version="not-a-version"/></assembly>')
        with self.assertRaises(ValueError):
            previous_version(self.manifest, "1.2.0.0")

    @patch("clickonce_release.bilingual_changes", return_value=("English change", "Deutsche Änderung"))
    def test_notes_only_setup_asset(self, _):
        (self.root / "setup.exe").write_bytes(b"setup")
        output = self.root / "notes.md"
        notes(self.root, "1.2.0", "a" * 40, "123", output)
        text = output.read_text(encoding="utf-8")
        self.assertIn("ForeverBar-Uploader-Setup.exe", text)
        self.assertIn("SHA-256", text)
        self.assertIn("Deutsche Änderung", text)
        self.assertNotIn(".zip", text)

    @patch("clickonce_release.verify")
    @patch("clickonce_release.urlopen")
    def test_hosting_verifies_bytes_mime_and_payload_first(self, fetch, verify):
        payload = self.root / "Application Files" / "version" / "file.dll.deploy"
        payload.parent.mkdir(parents=True)
        payload.write_bytes(b"signed")
        setup = self.root / "setup.exe"
        setup.write_bytes(b"setup")
        verify.return_value = [payload, setup]
        class Headers:
            def get_content_type(self):
                return "application/octet-stream"
        class Response(io.BytesIO):
            headers = Headers()
            def geturl(self):
                return URL + "Application%20Files/version/file.dll.deploy"
        fetch.side_effect = lambda *a, **k: Response(b"signed")
        hosted(self.root, "1.2.0", "payload")
        self.assertEqual(fetch.call_count, 1)
        fetch.side_effect = lambda *a, **k: Response(b"tampered")
        with self.assertRaises(ValueError):
            hosted(self.root, "1.2.0", "payload")

if __name__ == "__main__":
    unittest.main()
