"""Validate a trusted, unsigned GitHub Actions ZIP and prepare release assets."""
import hashlib
from pathlib import Path
import re
import sys
import zipfile


def prepare(archive: Path, version: str, commit: str, run_id: str, digest: str,
            changelog: Path = Path("CHANGELOG.md")) -> None:
    if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version):
        raise ValueError("Invalid version")
    if not re.fullmatch(r"[0-9a-f]{40}", commit) or not run_id.isdecimal():
        raise ValueError("Invalid build identification")
    expected = digest.removeprefix("sha256:")
    with archive.open("rb") as stream:
        actual = hashlib.file_digest(stream, "sha256").hexdigest()
    if actual != expected:
        raise ValueError("Artifact SHA-256 mismatch")

    with zipfile.ZipFile(archive) as package:
        required = {
            "ForeverBar.Uploader.exe", "ForeverBar.Uploader.dll",
            "ForeverBar.Uploader.Core.dll", "BUILD-INFO.txt",
            "LICENSE", "README.md", "PRIVACY.md", "CODE_SIGNING.md", "CHANGELOG.md",
        }
        if not required.issubset(package.namelist()):
            raise ValueError("Missing release files")
        if package.testzip() is not None:
            raise ValueError("Corrupt release ZIP")
        info = package.read("BUILD-INFO.txt").decode("utf-8-sig").splitlines()
        for line in (
            "Signing status: UNSIGNED development candidate",
            f"Version: {version}",
            f"Commit: {commit}",
            f"GitHub Actions run: {run_id}",
        ):
            if line not in info:
                raise ValueError(f"Unexpected build information: {line}")

    text = changelog.read_text(encoding="utf-8-sig")
    match = re.search(
        rf"^## {re.escape(version)}[ \t]*$\n(.*?)(?=^## |\Z)",
        text, re.MULTILINE | re.DOTALL,
    )
    if not match or not match[1].strip():
        raise ValueError(f"No changelog section for {version}")

    notes = f"""## ForeverBar Uploader {version}

**Unsignierte Testversion / unsigned preview.** SignPath-Code-Signing ist noch nicht aktiv.

### Änderungen

{match[1].strip()}

### Installation / Install

- Windows x64, [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) erforderlich.
- ZIP vollständig entpacken und `ForeverBar.Uploader.exe` aus dem entpackten Ordner starten.
- Portable Anwendung; kein Installer, keine automatischen Programmupdates.
- Windows-Sicherheitsmechanismen nicht deaktivieren.

### Build und Transparenz

- Quellcode / source commit: `{commit}`
- GitHub Actions run: {run_id}
- SHA-256: `{actual}` (ZIP; siehe auch separate Prüfsummendatei)
- MIT-Lizenz, Datenschutzinformation und Code-Signing-Richtlinie sind im ZIP enthalten.
"""
    archive.with_name(archive.name + ".sha256").write_text(
        f"{actual}  {archive.name}\n", encoding="utf-8", newline="\n"
    )
    archive.with_name("release-notes.md").write_text(notes, encoding="utf-8", newline="\n")


if __name__ == "__main__":
    if len(sys.argv) != 6:
        raise SystemExit("Usage: prepare_release.py ZIP VERSION COMMIT RUN_ID SHA256")
    prepare(Path(sys.argv[1]), *sys.argv[2:])
