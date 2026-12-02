"""The READMEs' Python examples run as written: python/README.md, which PyPI shows, and the
repository's README.md. Each ``pycon`` block is a doctest session."""

import doctest
import re
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parents[3]
READMES = [ROOT / "python" / "README.md", ROOT / "README.md"]
BLOCK = re.compile(r"```pycon\n(.*?)```", re.DOTALL)


@pytest.mark.parametrize("readme", READMES, ids=lambda path: str(path.relative_to(ROOT)))
def test_readme_examples_run_as_written(readme: Path) -> None:
    blocks = BLOCK.findall(readme.read_text(encoding="utf-8"))
    assert blocks, f"{readme} has no pycon example"
    parser = doctest.DocTestParser()
    runner = doctest.DocTestRunner(optionflags=doctest.NORMALIZE_WHITESPACE)
    for number, block in enumerate(blocks, start=1):
        test = parser.get_doctest(block, {}, f"{readme.name}, example {number}", str(readme), 0)
        runner.run(test)
    results = runner.summarize(verbose=False)
    assert results.attempted > 0
    assert results.failed == 0
