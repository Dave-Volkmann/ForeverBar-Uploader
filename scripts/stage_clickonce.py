"""Copy only files required by the deployment manifests to a clean directory."""
import argparse
from pathlib import Path
import shutil
from verify_clickonce import verify


def stage(source, destination, version, url):
    source, destination = Path(source).resolve(), Path(destination).resolve()
    if destination == source or destination.is_relative_to(source):
        raise ValueError("Staging directory must be separate from the build directory")
    if destination.exists() and any(destination.iterdir()):
        raise ValueError("Staging directory is not empty")
    paths = verify(source, version, url)
    destination.mkdir(parents=True, exist_ok=True)
    for path in paths:
        target = destination / path.relative_to(source)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(path, target)
    verify(destination, version, url)
    print(f"Staged {len(paths)} files; unreferenced build outputs omitted.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    parser.add_argument("version")
    parser.add_argument("url")
    args = parser.parse_args()
    stage(args.source, args.destination, args.version, args.url)
