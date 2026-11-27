"""The conformance suite itself: every file loads and follows the format (conformance/README.md)."""

import json
from pathlib import Path
from typing import Any

import pytest

SPEC_VERSION = "0.1"
ROOT = Path(__file__).resolve().parents[3] / "conformance"
FILES = sorted(ROOT.rglob("*.json"))


@pytest.mark.conformance
def test_suite_is_found_and_has_files() -> None:
    assert (ROOT / "README.md").is_file()
    assert FILES


@pytest.mark.conformance
@pytest.mark.parametrize("path", FILES, ids=lambda path: str(path.relative_to(ROOT)))
def test_file_has_the_expected_top_level(path: Path) -> None:
    top: dict[str, Any] = json.loads(path.read_text(encoding="utf-8"))
    assert top["spec_version"] == SPEC_VERSION
    assert top["description"].strip()
    names = [case["name"] for case in top["cases"]]
    assert names
    assert len(names) == len(set(names)), "duplicate case names"
    assert all(isinstance(case["description"], str) for case in top["cases"])
