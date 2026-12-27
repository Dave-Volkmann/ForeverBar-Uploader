"""Verify the expected structure and update policy of an unsigned ClickOnce candidate."""
import argparse
from pathlib import Path
from urllib.parse import unquote
import xml.etree.ElementTree as ET


def require(condition, message):
    if not condition:
        raise ValueError(message)


def elements(root, name):
    return [e for e in root.iter() if e.tag.rsplit("}", 1)[-1] == name]


def one(root, name):
    matches = elements(root, name)
    require(len(matches) == 1, f"Expected exactly one {name}")
    return matches[0]


def referenced_file(root, relative, mapped=False):
    require(relative, "Missing relative payload path")
    path = (root / unquote(relative).replace("\\", "/")).resolve()
    require(path.is_relative_to(root.resolve()), f"Path escapes deployment: {relative}")
    if mapped and not path.is_file():
        path = path.with_name(path.name + ".deploy")
    require(path.is_file() and path.stat().st_size > 0, f"Missing or empty file: {path}")
    return path


def verify(root, version, url):
    root = Path(root).resolve()
    setup = referenced_file(root, "setup.exe")
    deployment_path = referenced_file(root, "ForeverBar.Uploader.application")
    deployment = ET.parse(deployment_path).getroot()
    identity = next(e for e in deployment if e.tag.rsplit("}", 1)[-1] == "assemblyIdentity")
    require(identity.get("version") == version, "Incorrect deployment version")
    desc = one(deployment, "description")
    attrs = {key.rsplit("}", 1)[-1]: value for key, value in desc.attrib.items()}
    require(attrs.get("publisher") == "Azeroth Forever", "Unexpected publisher identity")
    require(attrs.get("product") == "ForeverBar Uploader", "Unexpected product identity")
    policy = one(deployment, "deployment")
    require(policy.get("install") == "true", "Application must be installable")
    require(policy.get("mapFileExtensions") == "true", "Deployment extension mapping disabled")
    require(not policy.get("minimumRequiredVersion"), "Updates must not be mandatory")
    one(one(one(policy, "subscription"), "update"), "beforeApplicationStartup")
    provider = one(policy, "deploymentProvider")
    require(provider.get("codebase") == url + deployment_path.name, "Incorrect update URL")
    manifests = [e for e in elements(deployment, "dependentAssembly")
                 if e.get("codebase", "").lower().endswith(".manifest")]
    require(len(manifests) == 1, "Application manifest missing or ambiguous")
    app_path = referenced_file(root, manifests[0].get("codebase"))
    expected_directory = root / "Application Files" / ("ForeverBar.Uploader_" + version.replace(".", "_"))
    require(app_path.parent == expected_directory, "Unexpected versioned application manifest location")
    app = ET.parse(app_path).getroot()
    payloads = set()
    paths = {setup, deployment_path, app_path}
    for element in elements(app, "file") + elements(app, "dependentAssembly"):
        rel = element.get("name") if element.tag.rsplit("}", 1)[-1] == "file" else element.get("codebase")
        if rel:
            payload = referenced_file(app_path.parent, rel, mapped=True)
            require(payload.is_relative_to(app_path.parent), "Payload is outside version directory")
            paths.add(payload)
            payloads.add(payload.name.removesuffix(".deploy"))
    for name in ("ForeverBar.Uploader.exe", "ForeverBar.Uploader.dll",
                 "ForeverBar.Uploader.Core.dll", "LICENSE", "PRIVACY.md",
                 "CODE_SIGNING.md", "README.md", "CHANGELOG.md"):
        require(name in payloads, f"Expected file is not in the application manifest: {name}")
    print(f"Verified ClickOnce {version}: {len(payloads)} referenced files; updates before startup.")
    return sorted(paths)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("version")
    parser.add_argument("url")
    args = parser.parse_args()
    verify(args.directory, args.version, args.url)
