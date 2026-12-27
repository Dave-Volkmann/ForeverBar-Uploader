"""Refresh ClickOnce hashes without regenerating the manifest and verify the signing handoff."""
import argparse
import base64
import hashlib
from pathlib import Path
import struct
import re
import zipfile
import xml.etree.ElementTree as ET
from xml.dom import minidom
from verify_clickonce import verify, referenced_file, require

PE_NAMES = {"setup.exe", "ForeverBar.Uploader.exe", "ForeverBar.Uploader.dll", "ForeverBar.Uploader.Core.dll"}
DEPLOYMENT = "ForeverBar.Uploader.application"
IDENTITY_TRANSFORM = "urn:schemas-microsoft-com:HashTransforms.Identity"
ALGORITHMS = {
    "http://www.w3.org/2000/09/xmldsig#sha1": "sha1",
    "http://www.w3.org/2001/04/xmlenc#sha256": "sha256",
    "http://www.w3.org/2000/09/xmldsig#sha256": "sha256",  # MSBuild ClickOnce spelling
    "http://www.w3.org/2001/04/xmlenc#sha512": "sha512",
    "http://www.w3.org/2001/04/xmldsig-more#sha384": "sha384",
}


def direct(node, local):
    return [e for e in node.childNodes if e.nodeType == e.ELEMENT_NODE and e.localName == local]


def unique(nodes, name):
    require(len(nodes) == 1, f"Expected exactly one {name}")
    return nodes[0]


def manifest_refs(document, directory, mapped):
    root = document.documentElement
    nodes = direct(root, "file")
    for dep in direct(root, "dependency"):
        nodes += direct(dep, "dependentAssembly")
    for node in nodes:
        rel = node.getAttribute("name") if node.localName == "file" else node.getAttribute("codebase")
        if not rel:
            continue
        path = referenced_file(directory, rel, mapped=mapped)
        yield node, path


def digest_parts(node, path):
    hash_node = unique(direct(node, "hash"), "hash")
    transforms = unique(direct(hash_node, "Transforms"), "Transforms")
    transform = unique(direct(transforms, "Transform"), "Transform")
    require(transform.getAttribute("Algorithm") == IDENTITY_TRANSFORM, "Unexpected manifest hash transform")
    method = unique(direct(hash_node, "DigestMethod"), "DigestMethod").getAttribute("Algorithm")
    require(method in ALGORITHMS, f"Unknown manifest digest algorithm: {method}")
    expected = base64.b64encode(hashlib.new(ALGORITHMS[method], path.read_bytes()).digest()).decode()
    return unique(direct(hash_node, "DigestValue"), "DigestValue"), expected


def check_hashes(root, version, url):
    paths = verify(root, version, url)
    for path in paths:
        if path.suffix not in (".manifest", ".application"):
            continue
        document = minidom.parse(str(path))
        for ref, target in manifest_refs(document, path.parent, path.suffix == ".manifest"):
            value, expected = digest_parts(ref, target)
            require(value.firstChild and value.firstChild.nodeValue.strip() == expected, f"Digest mismatch: {target.name}")
            require(ref.getAttribute("size") == str(target.stat().st_size), f"Size mismatch: {target.name}")
    return paths


def refresh_manifest(path, app=None):
    """Update only sizes, hashes, and the referenced signed application identity."""
    path = Path(path).resolve()
    document = minidom.parse(str(path))
    require(not direct(document.documentElement, "Signature"), "Refusing to edit a signed manifest")
    refs = list(manifest_refs(document, path.parent, path.suffix == ".manifest"))
    require(refs, "Manifest has no local references")
    for ref, target in refs:
        if app:
            require(target == Path(app).resolve(), "Unexpected application manifest reference")
            signed = minidom.parse(str(target))
            identity = unique(direct(signed.documentElement, "assemblyIdentity"), "application identity")
            original = unique(direct(ref, "assemblyIdentity"), "dependency identity")
            # Root application identity belongs to asm.v1, while its dependency
            # identity in the deployment manifest belongs to asm.v2. Keep the
            # reference element/namespace and only update the signing token.
            for attr in ("name", "version", "language", "processorArchitecture", "type"):
                require(original.getAttribute(attr) == identity.getAttribute(attr), f"Application identity changed: {attr}")
            token = identity.getAttribute("publicKeyToken")
            require(re.fullmatch(r"[0-9a-fA-F]{16}", token) and token != "0000000000000000", "Application identity has no signing token")
            original.setAttribute("publicKeyToken", token)
        value, expected = digest_parts(ref, target)
        for child in list(value.childNodes):
            value.removeChild(child)
        value.appendChild(document.createTextNode(expected))
        ref.setAttribute("size", str(target.stat().st_size))
    path.write_bytes(document.toxml(encoding="utf-8"))


def pe_without_signature(path, signed):
    data = bytearray(Path(path).read_bytes())
    require(len(data) > 256 and data[:2] == b"MZ", "Invalid PE file")
    offset = struct.unpack_from("<I", data, 60)[0]
    require(offset + 24 < len(data) and data[offset:offset+4] == b"PE\0\0", "Invalid PE header")
    optional = offset + 24
    size = struct.unpack_from("<H", data, offset + 20)[0]
    magic = struct.unpack_from("<H", data, optional)[0]
    require(magic in (0x10B, 0x20B), "Unknown PE optional header")
    security = optional + (96 if magic == 0x10B else 112) + 32
    require(security + 8 <= optional + size <= len(data), "Missing PE security directory")
    cert_offset, cert_size = struct.unpack_from("<II", data, security)
    if signed:
        require(cert_offset >= optional + size and cert_offset % 8 == 0 and cert_size >= 8
                and cert_offset + cert_size == len(data), "Unexpected PE certificate table")
        del data[cert_offset:]
    else:
        require(cert_offset == cert_size == 0, "Unsigned candidate already carries a signature")
    data[optional + 64:optional + 68] = b"\0" * 4
    data[security:security + 8] = b"\0" * 8
    return bytes(data)


def compare_pe(before, after):
    left, right = pe_without_signature(before, False), pe_without_signature(after, True)
    require(right[:len(left)] == left and len(left) <= len(right) <= len(left) + 7
            and not any(right[len(left):]), f"PE changed beyond Authenticode signature: {before.name}")


def manifest_shape(path):
    """Ignore only signing-related identities, digests and sizes; preserve deployment/entry settings."""
    def shape(node):
        local = node.tag.rsplit("}", 1)[-1]
        if local in ("Signature", "publisherIdentity", "hash"):
            return None
        attrs = dict(node.attrib)
        if local in ("file", "dependentAssembly"):
            attrs.pop("size", None)
        if local == "assemblyIdentity":
            attrs.pop("publicKeyToken", None)
        children = [value for e in node for value in [shape(e)] if value is not None]
        return (node.tag, sorted(attrs.items()), (node.text or "").strip(), children)
    return shape(ET.parse(path).getroot())


def compare(unsigned, signed, version, url):
    unsigned, signed = Path(unsigned).resolve(), Path(signed).resolve()
    old = {p.relative_to(unsigned): p for p in check_hashes(unsigned, version, url)}
    new = {p.relative_to(signed): p for p in check_hashes(signed, version, url)}
    require(old.keys() == new.keys(), "Signed file set differs from build")
    require({p.relative_to(signed) for p in signed.rglob("*") if p.is_file()} == new.keys(),
            "Signed package contains extra unreferenced files")
    for relative, before in old.items():
        after = new[relative]
        if before.name.removesuffix(".deploy") in PE_NAMES:
            compare_pe(before, after)
        elif before.suffix in (".manifest", ".application"):
            require(manifest_shape(before) == manifest_shape(after), f"Unexpected manifest change: {relative}")
        else:
            require(before.read_bytes() == after.read_bytes(), f"Unexpected changed file: {relative}")
    print("Signed payload matches exact CI candidate; all manifest hashes valid.")


def extract(archive, target):
    target = Path(target)
    require(not target.exists(), "Extraction destination already exists")
    with zipfile.ZipFile(archive) as package:
        infos = package.infolist()
        require(len(infos) <= 500 and sum(i.file_size for i in infos) <= 100 * 1024 * 1024, "Unexpected archive size")
        seen = set()
        for i in infos:
            rel = i.orig_filename
            p = Path(rel)
            require(not p.is_absolute() and "\\" not in rel and ":" not in rel and all(part not in ("", ".", "..") and not part.endswith((".", " ")) for part in rel.rstrip("/").split("/"))
                    and (i.external_attr >> 16 & 0o170000) != 0o120000, "Unsafe ZIP entry")
            require(not any(re.search(r'[<>|?*"\x00-\x1f]', part) or re.match(r"(?i)^(?:CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])(?:\.|$)", part) for part in p.parts), "Unsafe Windows ZIP path")
            require(rel.casefold() not in seen, "Duplicate ZIP path")
            seen.add(rel.casefold())
        target.mkdir(parents=True)
        package.extractall(target)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    for name in ("hashes", "compare"):
        p = sub.add_parser(name)
        p.add_argument("root" if name == "hashes" else "unsigned")
        if name == "compare":
            p.add_argument("signed")
        p.add_argument("version")
        p.add_argument("url")
    p = sub.add_parser("refresh")
    p.add_argument("path")
    p.add_argument("--app")
    p = sub.add_parser("extract")
    p.add_argument("archive")
    p.add_argument("target")
    args = vars(parser.parse_args())
    command = args.pop("command")
    {"hashes": check_hashes, "compare": compare, "refresh": refresh_manifest, "extract": extract}[command](**args)
