import base64
import hashlib
from pathlib import Path
import struct
import tempfile
import unittest
import zipfile
from clickonce_signing import compare_pe, extract, refresh_manifest, digest_parts, manifest_refs
from xml.dom import minidom


class SigningTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)

    def test_pe_only_signature_changes_allowed(self):
        pe = bytearray(512)
        pe[:2] = b"MZ"
        struct.pack_into("<I", pe, 60, 128)
        pe[128:132] = b"PE\0\0"
        struct.pack_into("<H", pe, 128 + 20, 224)
        struct.pack_into("<H", pe, 152, 0x10B)
        unsigned = self.root / "unsigned.exe"
        signed = self.root / "signed.exe"
        unsigned.write_bytes(pe)
        struct.pack_into("<I", pe, 152 + 64, 42)
        struct.pack_into("<II", pe, 152 + 128, 512, 16)
        pe.extend(b"certificate-data")
        signed.write_bytes(pe)
        compare_pe(unsigned, signed)
        pe[400] = 1
        signed.write_bytes(pe)
        with self.assertRaises(ValueError):
            compare_pe(unsigned, signed)

    def test_refresh_digest_and_size(self):
        payload = self.root / "file.dll.deploy"
        payload.write_bytes(b"signed")
        path = self.root / "test.manifest"
        path.write_text('''<assembly xmlns="urn:schemas-microsoft-com:asm.v1"><file name="file.dll" size="1"><hash><Transforms><Transform Algorithm="urn:schemas-microsoft-com:HashTransforms.Identity"/></Transforms><DigestMethod Algorithm="http://www.w3.org/2000/09/xmldsig#sha256"/><DigestValue>old</DigestValue></hash></file></assembly>''')
        refresh_manifest(path)
        doc = minidom.parse(str(path))
        (ref, target), = manifest_refs(doc, self.root, True)
        value, expected = digest_parts(ref, target)
        self.assertEqual(value.firstChild.nodeValue, base64.b64encode(hashlib.sha256(b"signed").digest()).decode())
        self.assertEqual(value.firstChild.nodeValue, expected)
        self.assertEqual(ref.getAttribute("size"), "6")

    def test_signed_app_dependency_preserves_reference_namespace(self):
        app = self.root / "app.manifest"
        app.write_text('<asmv1:assembly xmlns:asmv1="urn:schemas-microsoft-com:asm.v1"><asmv1:assemblyIdentity name="Uploader.exe" version="1.2.0.0" publicKeyToken="1234567890abcdef"/></asmv1:assembly>')
        deployment = self.root / "app.application"
        deployment.write_text('<assembly xmlns="urn:schemas-microsoft-com:asm.v2"><dependency><dependentAssembly codebase="app.manifest" size="1"><assemblyIdentity name="Uploader.exe" version="1.2.0.0" publicKeyToken="0000000000000000"/><hash><Transforms><Transform Algorithm="urn:schemas-microsoft-com:HashTransforms.Identity"/></Transforms><DigestMethod Algorithm="http://www.w3.org/2000/09/xmldsig#sha256"/><DigestValue>old</DigestValue></hash></dependentAssembly></dependency></assembly>')
        refresh_manifest(deployment, app)
        doc = minidom.parse(str(deployment))
        identity = doc.getElementsByTagNameNS("urn:schemas-microsoft-com:asm.v2", "assemblyIdentity")[0]
        self.assertEqual(identity.getAttribute("publicKeyToken"), "1234567890abcdef")

    def test_zip_path_safety(self):
        for i, name in enumerate(("../bad", "C:/bad", "/bad", r"folder\bad", "dir/../bad")):
            archive = self.root / f"{i}.zip"
            with zipfile.ZipFile(archive, "w") as package:
                entry = zipfile.ZipInfo("placeholder")
                entry.filename = name  # Preserve raw ZIP name also on Windows.
                package.writestr(entry, "bad")
            with self.assertRaises(ValueError):
                extract(archive, self.root / f"out{i}")
        archive = self.root / "valid.zip"
        with zipfile.ZipFile(archive, "w") as package:
            package.writestr("Application Files/file", "valid")
        extract(archive, self.root / "valid")
        self.assertEqual((self.root / "valid/Application Files/file").read_text(), "valid")


if __name__ == "__main__":
    unittest.main()
