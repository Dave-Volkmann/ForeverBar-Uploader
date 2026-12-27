"""Verify live ClickOnce files, and prepare bilingual notes for the sole release asset."""
import argparse
import hashlib
from pathlib import Path
import re
from urllib.parse import quote
from urllib.request import Request, urlopen
import xml.etree.ElementTree as ET
from verify_clickonce import verify
from prepare_release import bilingual_changes

URL = "https://azeroth-forever.net/clickonce/foreverbar-uploader/"
SETUP_NAME = "ForeverBar-Uploader-Setup.exe"
DEPLOYMENT = "ForeverBar.Uploader.application"


def hosted(directory, version, phase):
    root = Path(directory).resolve()
    for path in verify(root, version + ".0", URL):
        relative = path.relative_to(root).as_posix()
        if phase == "payload" and relative in ("setup.exe", DEPLOYMENT):
            continue
        url = URL + quote(relative, safe="/")
        kind = {".application": "application/x-ms-application", ".manifest": "application/x-ms-manifest",
                ".deploy": "application/octet-stream", ".exe": "application/octet-stream"}
        with urlopen(Request(url, headers={"Cache-Control": "no-cache", "Accept-Encoding": "identity"}), timeout=40) as response:
            if response.geturl() != url:
                raise ValueError(f"Unexpected redirect: {relative}")
            if response.headers.get_content_type() != kind.get(path.suffix.lower(), "application/octet-stream"):
                raise ValueError(f"Unexpected MIME type: {relative}: {response.headers.get_content_type()}")
            actual = hashlib.file_digest(response, "sha256").hexdigest()
        with path.open("rb") as stream:
            expected = hashlib.file_digest(stream, "sha256").hexdigest()
        if actual != expected:
            raise ValueError(f"Hosted bytes differ: {relative}")
        print(f"Verified HTTPS: {relative}")


def previous_version(manifest, new_version):
    """Refuse overwriting an active version or a newer deployment."""
    if Path(manifest).stat().st_size == 0:
        return
    root = ET.parse(manifest).getroot()
    identity = next(e for e in root if e.tag.rsplit("}", 1)[-1] == "assemblyIdentity")
    old = identity.get("version", "")
    if not re.fullmatch(r"\d+\.\d+\.\d+\.\d+", old):
        raise ValueError("Invalid existing ClickOnce version")
    if tuple(map(int, new_version.split("."))) <= tuple(map(int, old.split("."))):
        raise ValueError(f"Cannot replace existing deployment version {old}")


def notes(directory, version, commit, run, output):
    if not re.fullmatch(r"\d+\.\d+\.\d+", version) or not re.fullmatch(r"[a-f0-9]{40}", commit) or not run.isdecimal():
        raise ValueError("Invalid release metadata")
    en, de = bilingual_changes(Path("CHANGELOG.md").read_text(encoding="utf-8-sig"), version)
    setup = Path(directory) / "setup.exe"
    with setup.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    Path(output).write_text(f"""## English

{en}

Download **{SETUP_NAME}** and run it on Windows x64. Setup installs the required .NET Desktop Runtime if necessary and retrieves the signed application over HTTPS. ClickOnce checks for updates before starting the application.

## Deutsch

{de}

Lade ausschließlich **{SETUP_NAME}** herunter und starte die Installation unter Windows x64. Das Setup installiert bei Bedarf die .NET-Desktop-Runtime und lädt die signierte Anwendung per HTTPS. ClickOnce prüft vor dem Programmstart auf verfügbare Updates.

## Build and verification / Build und Prüfung

- Source / Quellcode: {commit}
- GitHub Actions run: {run}
- SHA-256 (Setup.exe): {digest}
- Free code signing provided by SignPath.io, certificate by SignPath Foundation.
- [Code signing policy](https://github.com/Dave-Volkmann/ForeverBar-Uploader/blob/{commit}/CODE_SIGNING.md) · [Privacy / Datenschutz](https://github.com/Dave-Volkmann/ForeverBar-Uploader/blob/{commit}/PRIVACY.md)
""", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    check = sub.add_parser("hosted")
    check.add_argument("directory")
    check.add_argument("version")
    check.add_argument("phase", choices=["payload", "all"])
    previous = sub.add_parser("previous")
    previous.add_argument("manifest")
    previous.add_argument("version")
    release = sub.add_parser("notes")
    for key in ("directory", "version", "commit", "run", "output"):
        release.add_argument(key)
    args = vars(parser.parse_args())
    command = args.pop("command")
    {"hosted": hosted, "previous": previous_version, "notes": notes}[command](**{
        ("new_version" if command == "previous" and k == "version" else k): v for k, v in args.items()
    })
