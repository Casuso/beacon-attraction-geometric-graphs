#!/usr/bin/env python3
"""The release version, which the three packages and the citation share (docs/RELEASING.md).

Usage, from the repository root:
    python3 tools/release/versions.py           # checks that every file has the same version
    python3 tools/release/versions.py 0.2.0     # sets it in every file

It exits with 1 when the versions differ, so CI can run it. After setting a version, refresh the
lock files that record it: `uv lock` in python/, and `cargo check` in rust/ and web/engine/.
"""

import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

# Each file with the version, and the pattern of the line that holds it: the first match is the
# package's own version (pyproject.toml's and Cargo.toml's come first in their files).
FILES = [
    ("dotnet/src/BeaconAttraction/BeaconAttraction.csproj", r"(<Version>)([^<]+)(</Version>)"),
    ("python/pyproject.toml", r'(?m)^(version = ")([^"]+)(")'),
    ("rust/Cargo.toml", r'(?m)^(version = ")([^"]+)(")'),
    ("CITATION.cff", r"(?m)^(version: )(\S+)()$"),
]
VERSION = re.compile(r"\d+\.\d+\.\d+")


def versions() -> dict[str, str]:
    found = {}
    for path, pattern in FILES:
        match = re.search(pattern, (ROOT / path).read_text(encoding="utf-8"))
        if match is None:
            sys.exit(f"{path}: no version found.")
        found[path] = match.group(2)
    return found


def set_version(version: str) -> None:
    if not VERSION.fullmatch(version):
        sys.exit(f"{version} is not a version of the form MAJOR.MINOR.PATCH.")
    for path, pattern in FILES:
        file = ROOT / path
        text = file.read_text(encoding="utf-8")
        file.write_text(re.sub(pattern, rf"\g<1>{version}\g<3>", text, count=1), encoding="utf-8")
        print(f"{path}: {version}")
    print("Now refresh the lock files: `uv lock` in python/, `cargo check` in rust/ and web/engine/.")


def main() -> None:
    if len(sys.argv) > 1:
        set_version(sys.argv[1])
        return
    found = versions()
    for path, version in found.items():
        print(f"{version:>10}  {path}")
    if len(set(found.values())) != 1:
        sys.exit("The versions differ: set them all with python3 tools/release/versions.py VERSION.")
    print("One version everywhere.")


if __name__ == "__main__":
    main()
