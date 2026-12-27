from pathlib import Path
import tempfile
import shutil
import unittest
from verify_clickonce import verify
from stage_clickonce import stage


class ClickOnceVerificationTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.version = "1.2.0.0"
        self.url = "https://example.invalid/foreverbar-uploader/"
        self.app = self.root / "Application Files" / "ForeverBar.Uploader_1_2_0_0"
        self.app.mkdir(parents=True)
        self.deployment = self.root / "ForeverBar.Uploader.application"
        self.xml = f"""<assembly xmlns="urn:schemas-microsoft-com:asm.v1"
          xmlns:a2="urn:schemas-microsoft-com:asm.v2">
          <assemblyIdentity name="ForeverBar.Uploader.application" version="{self.version}"/>
          <a2:description a2:publisher="Azeroth Forever" a2:product="ForeverBar Uploader"/>
          <a2:deployment install="true" mapFileExtensions="true">
            <a2:subscription><a2:update><a2:beforeApplicationStartup/></a2:update></a2:subscription>
            <a2:deploymentProvider codebase="{self.url}ForeverBar.Uploader.application"/>
          </a2:deployment>
          <dependency><dependentAssembly codebase="Application Files\\ForeverBar.Uploader_1_2_0_0\\ForeverBar.Uploader.exe.manifest"/></dependency>
        </assembly>"""
        self.deployment.write_text(self.xml)
        (self.root / "setup.exe").write_bytes(b"setup")
        files = ("ForeverBar.Uploader.exe", "ForeverBar.Uploader.dll",
                 "ForeverBar.Uploader.Core.dll", "LICENSE", "PRIVACY.md",
                 "CODE_SIGNING.md", "README.md", "CHANGELOG.md")
        for file in files:
            (self.app / (file + ".deploy")).write_bytes(b"payload")
        (self.app / "ForeverBar.Uploader.exe.manifest").write_text(
            "<assembly>" + "".join(f'<file name="{x}"/>' for x in files) + "</assembly>")

    def test_valid(self):
        verify(self.root, self.version, self.url)

    def test_stage_omits_unreferenced_outputs(self):
        (self.root / "ForeverBar.Uploader.dll").write_bytes(b"duplicate")
        (self.app / "debug.pdb.deploy").write_bytes(b"debug")
        destination = self.root.parent / (self.root.name + "-staged")
        self.addCleanup(shutil.rmtree, destination, True)
        stage(self.root, destination, self.version, self.url)
        self.assertEqual({p.name for p in destination.iterdir()},
                         {"setup.exe", "ForeverBar.Uploader.application", "Application Files"})
        self.assertFalse(any(destination.rglob("debug.pdb.deploy")))
        verify(destination, self.version, self.url)
        with self.assertRaises(ValueError):
            stage(self.root, destination, self.version, self.url)

    def test_stage_cannot_write_into_source(self):
        with self.assertRaises(ValueError):
            stage(self.root, self.root / "stage", self.version, self.url)

    def test_missing_startup_update(self):
        self.deployment.write_text(self.xml.replace("<a2:beforeApplicationStartup/>", ""))
        with self.assertRaises(ValueError):
            verify(self.root, self.version, self.url)

    def test_wrong_url(self):
        with self.assertRaises(ValueError):
            verify(self.root, self.version, "https://different.invalid/")

    def test_wrong_version(self):
        with self.assertRaises(ValueError):
            verify(self.root, "1.2.1.0", self.url)

    def test_missing_payload(self):
        (self.app / "ForeverBar.Uploader.Core.dll.deploy").unlink()
        with self.assertRaises(ValueError):
            verify(self.root, self.version, self.url)

    def test_mandatory_update(self):
        self.deployment.write_text(self.xml.replace('install="true"', 'install="true" minimumRequiredVersion="1.2.0.0"'))
        with self.assertRaises(ValueError):
            verify(self.root, self.version, self.url)


if __name__ == "__main__":
    unittest.main()
