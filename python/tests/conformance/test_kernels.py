"""conformance/kernels: the vertex kernel and the component kernels (MODEL.md §6), on every form
of each graph. The yes-or-no queries must agree with the kernels for every vertex."""

import pytest

from tests.support.conformance import Form, build, case, case_names, forms

pytestmark = pytest.mark.conformance

FILE = "kernels/kernels.json"


@pytest.mark.parametrize(("name", "form"), forms(case_names(FILE)))
def test_kernels(name: str, form: Form) -> None:
    c = case(FILE, name)
    graph = build(c["graph"], form)
    expected = c["expected"]
    if "vertex_kernel" in expected:
        kernel = graph.kernel()
        assert kernel == tuple(expected["vertex_kernel"])
        assert [graph.is_in_kernel(v) for v in range(graph.vertex_count)] == [
            v in kernel for v in range(graph.vertex_count)
        ]
    if "component_kernels" in expected:
        for entry in expected["component_kernels"]:
            kernel = tuple(entry["kernel"])
            for v in entry["component"]:
                assert graph.component_kernel(v) == kernel
                assert graph.is_in_component_kernel(v) is (v in kernel)
        listed = sorted(v for entry in expected["component_kernels"] for v in entry["component"])
        assert listed == list(range(graph.vertex_count)), "every vertex is in one component"
