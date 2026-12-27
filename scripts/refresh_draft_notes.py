"""Refresh an unsigned draft, preserving its intended tag, source and assets."""
import json
from pathlib import Path
import re
import subprocess
import sys

from prepare_release import bilingual_changes, release_title, render_notes, version_section


def draft_build(release: dict, version: str) -> tuple[str, str, str]:
    tag = release.get("tag_name") or ""
    is_placeholder = re.fullmatch(r"untagged-[0-9a-f]{20}", tag) is not None
    if (tag != f"v{version}" and not is_placeholder) or not release.get("draft") or not release.get("prerelease"):
        raise ValueError("Expected an existing unpublished prerelease draft")
    commit = release.get("target_commitish", "")
    if not re.fullmatch(r"[0-9a-f]{40}", commit):
        raise ValueError("Draft must target an exact source commit")
    name = f"ForeverBar-Uploader-v{version}-win-x64-unsigned.zip"
    assets = release.get("assets", [])
    archives = [asset for asset in assets if asset.get("name") == name]
    checksums = [asset for asset in assets if asset.get("name") == name + ".sha256"]
    if len(archives) != 1 or len(checksums) != 1:
        raise ValueError("Expected the original unsigned ZIP and checksum")
    digest = (archives[0].get("digest") or "").removeprefix("sha256:")
    if not re.fullmatch(r"[0-9a-f]{64}", digest):
        raise ValueError("Missing or invalid ZIP digest")
    body = release.get("body") or ""
    # A placeholder is accepted only when the body and original ZIP identify this version.
    if is_placeholder and f"## ForeverBar Uploader {version}" not in body.splitlines():
        raise ValueError("Placeholder draft does not identify the requested version")
    run_ids = re.findall(r"^- GitHub Actions run: ([0-9]+)[ \t]*$", body, re.MULTILINE)
    if len(run_ids) != 1 or f"`{commit}`" not in body or f"`{digest}`" not in body:
        raise ValueError("Existing draft build information does not match the release")
    return commit, run_ids[0], digest


def draft_update(release: dict, version: str, current: str, source: str) -> dict:
    commit, run_id, digest = draft_build(release, version)
    _, translated_german = bilingual_changes(current, version)
    original_section = version_section(source, version)
    if original_section.startswith("### English"):
        _, original_german = bilingual_changes(source, version)
    else:
        original_german = original_section
    if translated_german != original_german:
        raise ValueError("German changelog differs from the original build; refusing to attach new changes to old assets")
    return {
        # GitHub can replace an omitted draft tag with its internal untagged-* ID.
        # Send the verified version and original source explicitly; never retarget to main.
        "tag_name": f"v{version}",
        "target_commitish": commit,
        "name": release_title(version),
        "body": render_notes(current, version, commit, run_id, digest),
    }


if __name__ == "__main__":
    if len(sys.argv) != 4:
        raise SystemExit("Usage: refresh_draft_notes.py DRAFT_JSON VERSION OUTPUT_JSON")
    draft_path, version, output_path = sys.argv[1:]
    release = json.loads(Path(draft_path).read_text(encoding="utf-8"))
    commit, _, _ = draft_build(release, version)
    subprocess.run(["git", "merge-base", "--is-ancestor", commit, "HEAD"], check=True)
    source = subprocess.check_output(["git", "show", f"{commit}:CHANGELOG.md"]).decode("utf-8-sig")
    current = Path("CHANGELOG.md").read_text(encoding="utf-8-sig")
    update = draft_update(release, version, current, source.replace("\r\n", "\n"))
    Path(output_path).write_text(json.dumps(update, ensure_ascii=False), encoding="utf-8")
