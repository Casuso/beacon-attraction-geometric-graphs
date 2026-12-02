#!/usr/bin/env python3
"""Runs the playground's self-test (docs/WEB.md, "Tests") in headless Chrome, and exits with its
result: 0 when every check passed.

Usage, from the repository root, after python3 web/build.py:
    python3 web/selftest.py              # the page in the repository, web/site/
    python3 web/selftest.py --site DIR   # the published site that build.py --site DIR assembled

It serves the files itself, on a free local port. Chrome is found on the PATH (google-chrome,
chromium) or in macOS's Applications folder; the CHROME variable names another.
"""

import argparse
import functools
import html
import http.server
import os
import re
import shutil
import subprocess
import sys
import tempfile
import threading
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
CHROMES = [
    "google-chrome",
    "google-chrome-stable",
    "chromium",
    "chromium-browser",
    "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
]


class Files(http.server.SimpleHTTPRequestHandler):
    """Serves a folder quietly, with the media types the page's modules need."""

    extensions_map = {
        **http.server.SimpleHTTPRequestHandler.extensions_map,
        ".js": "text/javascript",
        ".wasm": "application/wasm",
    }

    def log_message(self, format: str, *args: object) -> None:
        pass


def chrome() -> str:
    for candidate in [os.environ.get("CHROME"), *CHROMES]:
        if candidate and (shutil.which(candidate) or Path(candidate).is_file()):
            return candidate
    sys.exit("Chrome was not found: install it, or set CHROME to its path.")


def main() -> None:
    parser = argparse.ArgumentParser(description="Runs the playground's self-test in headless Chrome.")
    parser.add_argument("--site", type=Path, metavar="DIR", help="test the published site assembled in DIR")
    arguments = parser.parse_args()
    folder, page = (arguments.site, "playground/index.html") if arguments.site else (ROOT, "web/site/index.html")

    server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), functools.partial(Files, directory=str(folder)))
    threading.Thread(target=server.serve_forever, daemon=True).start()
    url = f"http://127.0.0.1:{server.server_port}/{page}?selftest"
    with tempfile.TemporaryDirectory() as profile:
        command = [chrome(), "--headless=new", f"--user-data-dir={profile}", "--virtual-time-budget=30000", "--dump-dom", url]
        if os.environ.get("CI"):
            # A CI machine runs Chrome without the user namespaces its sandbox needs.
            command.insert(1, "--no-sandbox")
        dom = subprocess.run(command, capture_output=True, text=True, timeout=300).stdout
    server.shutdown()

    summary = re.search(r"selftest: (\d+) passed, (\d+) failed", dom)
    if summary is None:
        title = re.search(r"<title>(.*?)</title>", dom, re.DOTALL)
        sys.exit(f"The self-test did not report; the page's title is {title.group(1) if title else 'missing'!r}.")
    results = re.search(r'<pre id="selftest-results"[^>]*>(.*?)</pre>', dom, re.DOTALL)
    failures = [line for line in html.unescape(results.group(1)).splitlines() if line.startswith("FAIL")] if results else []
    for line in failures:
        print(line)
    print(summary.group(0))
    sys.exit(0 if summary.group(2) == "0" else 1)


if __name__ == "__main__":
    main()
