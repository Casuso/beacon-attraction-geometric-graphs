"""conformance/covers: the size of a minimum cover (MODEL.md §6, "Cover"), the greedy cover's size
and lower bound without a time limit (MODEL.md §9, "Greedy cover algorithm"), and the generator
of its random draws. A graph can have several minimum covers, and a small component can get any
of its own, so only sizes are fixed; the runners also check that the beacons attract every
vertex."""

import pytest

from beacon_attraction import AttractionGraph, Cover
from beacon_attraction._cover.splitmix64 import SplitMix64
from tests.support.conformance import Form, build, case, case_names, forms

pytestmark = pytest.mark.conformance

COVERS = "covers/covers.json"
GREEDY_COVERS = "covers/greedy-covers.json"
RANDOM_DRAWS = "covers/random-draws.json"


def attracts_every_vertex(graph: AttractionGraph, cover: Cover) -> bool:
    attracted = {v for b in cover for v in graph.attraction_beacon_tree(b).vertices}
    return len(attracted) == graph.vertex_count


@pytest.mark.parametrize(("name", "form"), forms(case_names(COVERS)))
def test_minimum_covers(name: str, form: Form) -> None:
    c = case(COVERS, name)
    graph = build(c["graph"], form)

    cover = graph.minimum_cover()

    assert len(cover) == c["expected"]["cover_size"]
    assert cover.is_optimal
    assert attracts_every_vertex(graph, cover)


@pytest.mark.parametrize(("name", "form"), forms(case_names(GREEDY_COVERS)))
def test_greedy_covers(name: str, form: Form) -> None:
    c = case(GREEDY_COVERS, name)
    graph = build(c["graph"], form)

    cover = graph.greedy_cover()

    assert len(cover) == c["expected"]["cover_size"]
    assert cover.lower_bound == c["expected"]["lower_bound"]
    assert attracts_every_vertex(graph, cover)


@pytest.mark.parametrize("name", case_names(RANDOM_DRAWS))
def test_random_draws(name: str) -> None:
    c = case(RANDOM_DRAWS, name)
    generator = SplitMix64(int(c["state"]))

    assert [generator.next() for _ in c["expected"]["outputs"]] == [
        int(output) for output in c["expected"]["outputs"]
    ]
