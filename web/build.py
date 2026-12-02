#!/usr/bin/env python3
"""Builds the web playground (docs/WEB.md): the engine into web/site/pkg/, and the example graphs
into web/site/examples.json. Neither is committed.

Usage, from the repository root:
    python3 web/build.py                    # the engine and the examples
    python3 web/build.py --examples         # the examples only
    python3 web/build.py --site DIR         # both, then the published site, assembled in DIR
    python3 web/build.py --wasm-bindgen-version   # prints the version the engine is locked to

The engine needs Rust with its WebAssembly target (web/engine/rust-toolchain.toml asks rustup
for it) and wasm-bindgen-cli at the version of web/engine/Cargo.lock:
    cargo install wasm-bindgen-cli --version VERSION --locked
"""

import argparse
import json
import re
import shutil
import subprocess
import sys
from pathlib import Path

WEB = Path(__file__).resolve().parent
ENGINE = WEB / "engine"
SITE = WEB / "site"
CONFORMANCE = WEB.parent / "conformance"
EXPLAINER = WEB.parent / "docs" / "explainer"
REPOSITORY = "https://github.com/Casuso/beacon-attraction-geometric-graphs"
MODULE = ENGINE / "target" / "wasm32-unknown-unknown" / "release" / "beacon_attraction_web.wasm"

# The examples menu (docs/WEB.md, feature 4): conformance cases that teach something, by group.
# Each is (group, file, case, label, beacon); a beacon of None takes the case's first query's,
# or vertex 0.
EXAMPLES = [
    ("Start", "kernels/kernels.json", "playground", "Playground (kernel {5, 8})", 0),
    ("Ends", "attraction/attraction.json", "three-ends", "Three ends", None),
    ("Ends", "attraction/attraction.json", "tie-at-vertex", "A tie at a vertex", None),
    ("Ends", "attraction/attraction.json", "stop-inside-edge", "Stopping inside an edge", None),
    ("Ends", "attraction/attraction.json", "steepest-edge-ex1", "The steepest edge first", None),
    ("Ends", "attraction/attraction.json", "rotated-tie-decimals", "A tie, with decimals", None),
    ("Ends", "attraction/attraction.json", "crossing-pass-through", "Crossing edges", None),
    ("Components and kernels", "attraction/attraction.json", "disconnected", "Two components", None),
    ("Components and kernels", "kernels/kernels.json", "components-mixed", "Three components", None),
    ("Components and kernels", "kernels/kernels.json", "two-triangles", "Two triangles", None),
    ("Components and kernels", "kernels/kernels.json", "grid-3x3", "A 3×3 grid", 4),
    ("Components and kernels", "components/components.json", "crossing-edges", "Edges that cross", 0),
    ("Directed", "attraction/attraction.json", "directed-one-way-street", "A one-way street", None),
    ("Directed", "attraction/attraction.json", "directed-playground-one-way", "Playground, one way", None),
    ("Directed", "attraction/attraction.json", "directed-playground-two-ways", "Playground, two ways", None),
    ("Directed", "kernels/kernels.json", "directed-two-sinks", "Two sinks", 1),
    ("Directed", "kernels/kernels.json", "directed-components", "Directed components", 2),
    ("3D", "attraction/attraction.json", "3d-path", "A path in 3D", None),
    ("3D", "attraction/attraction.json", "3d-hub", "A hub in 3D", None),
    ("3D", "attraction/attraction.json", "hub-3d", "A larger hub in 3D", None),
    ("3D", "attraction/attraction.json", "random-geometric-3d", "200 random points in 3D", None),
    ("3D", "attraction/attraction.json", "directed-random-geometric-3d", "200 random points in 3D, directed", None),
    ("Larger", "attraction/attraction.json", "hub-2d", "A hub of 64 neighbors", None),
    ("Larger", "attraction/attraction.json", "random-geometric-2d", "300 random points", None),
    ("Larger", "attraction/attraction.json", "directed-random-geometric-2d", "300 random points, directed", None),
]


def run(command: list[str], cwd: Path) -> None:
    print("$", " ".join(command))
    subprocess.run(command, cwd=cwd, check=True)


def locked_version(package: str) -> str:
    """The version of `package` in the engine's lock file."""
    lock = (ENGINE / "Cargo.lock").read_text()
    match = re.search(rf'name = "{re.escape(package)}"\nversion = "([^"]+)"', lock)
    if match is None:
        sys.exit(f"{package} is not in web/engine/Cargo.lock.")
    return match.group(1)


def build_engine() -> None:
    """Compiles the engine for the browser, then writes its module and JavaScript glue into
    site/pkg/ with wasm-bindgen, which must be the version the crate is locked to."""
    version = locked_version("wasm-bindgen")
    install = f"cargo install wasm-bindgen-cli --version {version} --locked"
    if shutil.which("wasm-bindgen") is None:
        sys.exit(f"wasm-bindgen is not installed. Install it with:\n    {install}")
    found = subprocess.run(["wasm-bindgen", "--version"], capture_output=True, text=True).stdout.split()
    if found[-1:] != [version]:
        sys.exit(f"wasm-bindgen {found[-1] if found else '?'} is installed; the engine needs {version}:\n    {install}")

    run(["cargo", "build", "--release", "--target", "wasm32-unknown-unknown"], ENGINE)
    package = SITE / "pkg"
    shutil.rmtree(package, ignore_errors=True)
    run(["wasm-bindgen", "--target", "web", "--no-typescript", "--out-dir", str(package), str(MODULE)], WEB)


def first_beacon(case: dict) -> int | None:
    queries = case.get("queries") or []
    if queries:
        return queries[0]["beacon"]
    return 0 if case["graph"]["vertices"] else None


def write_examples() -> None:
    """site/examples.json: the examples menu, in order, each with its graph and beacon."""
    files: dict[str, dict[str, dict]] = {}
    examples = []
    for group, file, name, label, beacon in EXAMPLES:
        if file not in files:
            suite = json.loads((CONFORMANCE / file).read_text())
            files[file] = {case["name"]: case for case in suite["cases"]}
        case = files[file][name]
        examples.append({
            "id": name,
            "group": group,
            "label": label,
            "description": case["description"],
            "source": f"conformance/{file}, case {name}",
            "beacon": first_beacon(case) if beacon is None else beacon,
            "graph": case["graph"],
        })
    target = SITE / "examples.json"
    target.write_text(json.dumps({"start": "playground", "examples": examples}, ensure_ascii=False) + "\n")
    print(f"wrote {target.relative_to(WEB.parent)}: {len(examples)} examples")


# The page's links that only work in a clone, and what they become in the published site, where
# the playground is playground/ beside explainer/, and MODEL.md is read on GitHub. Each appears
# exactly as often as counted, so that a changed link stops the build instead of breaking.
PUBLISHED_LINKS = [
    ("../../docs/explainer/attraction-predicates.html", "../explainer/attraction-predicates.html", 2),
    ("../../docs/MODEL.md", f"{REPOSITORY}/blob/main/docs/MODEL.md", 2),
]


def assemble_site(target: Path) -> None:
    """The published site (docs/WEB.md, "Publishing"): a landing page, the playground with its built
    files, and the explainer."""
    shutil.rmtree(target, ignore_errors=True)
    shutil.copytree(SITE, target / "playground")
    shutil.copytree(EXPLAINER, target / "explainer")
    shutil.copy(WEB / "landing.html", target / "index.html")
    page = target / "playground" / "index.html"
    html = page.read_text()
    for link, published, count in PUBLISHED_LINKS:
        if html.count(f'href="{link}"') != count:
            sys.exit(f'web/site/index.html should link to {link} {count} times; update PUBLISHED_LINKS.')
        html = html.replace(f'href="{link}"', f'href="{published}"')
    page.write_text(html)
    print(f"assembled the site in {target}")


def main() -> None:
    parser = argparse.ArgumentParser(description="Builds the web playground.")
    parser.add_argument("--examples", action="store_true", help="write the examples only")
    parser.add_argument("--site", type=Path, metavar="DIR", help="then assemble the published site in DIR")
    parser.add_argument("--wasm-bindgen-version", action="store_true", help="print the locked wasm-bindgen version")
    arguments = parser.parse_args()
    if arguments.wasm_bindgen_version:
        print(locked_version("wasm-bindgen"))
        return
    if not arguments.examples:
        build_engine()
    write_examples()
    if arguments.site:
        assemble_site(arguments.site)
        print("\nTest it:  python3 web/selftest.py --site", arguments.site)
        return
    print("\nServe the repository root, then open the page:")
    print("    python3 -m http.server 8000")
    print("    http://localhost:8000/web/site/")


if __name__ == "__main__":
    main()
