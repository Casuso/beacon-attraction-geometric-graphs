"""conformance/components: the components, numbered by their smallest vertex (MODEL.md §6), on
every form of each graph."""

import pytest

from tests.support.conformance import Form, build, case, case_names, forms

pytestmark = pytest.mark.conformance

FILE = "components/components.json"


@pytest.mark.parametrize(("name", "form"), forms(case_names(FILE)))
def test_components(name: str, form: Form) -> None:
    c = case(FILE, name)
    graph = build(c["graph"], form)
    expected = [tuple(component) for component in c["expected"]["components"]]
    table = graph.components()
    assert table.component_count == len(expected)
    for component_number, vertices in enumerate(expected):
        assert table.component_vertices(component_number) == vertices
        for v in vertices:
            assert table.component_number(v) == component_number
