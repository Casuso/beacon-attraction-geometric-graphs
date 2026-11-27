"""The conformance suite itself: every file loads and follows the format (conformance/README.md)."""

import pytest

from tests.support.conformance import ROOT, SPEC_VERSION, all_files, load

pytestmark = pytest.mark.conformance


def test_suite_is_found_and_has_files() -> None:
    assert (ROOT / "README.md").is_file()
    assert all_files()


@pytest.mark.parametrize("path", all_files())
def test_file_has_the_expected_top_level(path: str) -> None:
    top = load(path)
    assert top["spec_version"] == SPEC_VERSION
    assert top["description"].strip()
    names = [case["name"] for case in top["cases"]]
    assert names
    assert len(names) == len(set(names)), "duplicate case names"
    assert all(isinstance(case["description"], str) for case in top["cases"])
