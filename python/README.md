# beacon-attraction

Beacon attraction in geometric graphs, in pure Python. Put a beacon on a vertex: an object at
any other vertex moves along the edge that brings it closer to the beacon fastest, and keeps
moving while its distance shrinks. It reaches the beacon, or it stops at a vertex or inside an
edge. This package computes where every object ends, the vertices a beacon attracts, the
kernel (the vertices that attract every vertex) and covers (sets of beacons that together
attract every vertex). Every decision is exact: coordinates are decimals, and every comparison
is made in integers.

> **0.1.0 is not on PyPI yet.** Until it is, install it from a clone of the
> [repository](https://github.com/Casuso/beacon-attraction-geometric-graphs).

## Install

```sh
pip install beacon-attraction
```

Python 3.14 or later. No dependencies.

## Example

![A graph of five vertices: beacon 0 attracts 1 and 3; the objects at 2 and 4 slide toward each other along their edge and stop at the dead point (28/5, 11/5).](https://raw.githubusercontent.com/Casuso/beacon-attraction-geometric-graphs/main/docs/images/readme-example.svg)

Five vertices and five edges, with the beacon at vertex 0. The objects at 1 and 3 reach it.
The objects at 2 and 4 slide toward each other along their edge and stop where it passes
closest to the beacon, at the dead point (28/5, 11/5), exactly.

```pycon
>>> from beacon_attraction import GeometricGraph
>>> graph = GeometricGraph.from_points(
...     [(2, 4), (8, 4), (5, 1), (7, 6), (7, 5)],  # vertices 0 to 4
...     [(0, 1), (0, 3), (1, 3), (1, 4), (2, 4)],  # edges
...     decimals=0,
... )
>>> graph.attraction_beacon_tree(0).vertices  # the vertices beacon 0 attracts
(0, 1, 3)
>>> end = graph.attraction_path(0, 4).end  # where the object at 4 stops
>>> end.segment, end.point
((2, 4), (Fraction(28, 5), Fraction(11, 5)))
>>> graph.kernel()  # no single beacon attracts every vertex
()
>>> cover = graph.minimum_cover()  # but two do, and no fewer can
>>> cover.beacons, cover.is_optimal
((1, 4), True)
```

## What it has

- **Graphs:** `GeometricGraph` and `DirectedGeometricGraph` to build and edit, in any
  dimension; `to_frozen()` gives an immutable copy with neighbor indexes, for repeated
  queries.
  Every edit is validated: no vertex may lie inside an edge, and no two may coincide.
- **Attraction:** `attraction_path`, `attraction_tree`, `attraction_beacon_tree` (the attracted
  set) and `attraction_forest` (where every object ends).
- **Components** (`components()`), the **kernel** (`kernel()`), and the **covers**:
  `minimum_cover()`, exact, and `greedy_cover()`, fast, each with a lower bound.

The design and its reasons are in
[docs/PYTHON-API.md](https://github.com/Casuso/beacon-attraction-geometric-graphs/blob/main/docs/PYTHON-API.md).

## Exactness

Coordinates come in as integers, decimal strings, `Decimal`s or floats, and are stored as
integers scaled to the graph's fixed number of decimals. Every decision, which edge is
steepest, whether two are tied, where an object stops, is made with exact integer arithmetic,
and dead points come back as `Fraction`s. Ties are real: two equally steep edges stop the
object, as the model says. The same language-neutral conformance suite checks this package and
its C# and Rust siblings.

## Links

- [The model](https://github.com/Casuso/beacon-attraction-geometric-graphs/blob/main/docs/MODEL.md):
  the rules and the exact predicates.
- [The explainer](https://casuso.github.io/beacon-attraction-geometric-graphs/explainer/attraction-predicates.html)
  and [the playground](https://casuso.github.io/beacon-attraction-geometric-graphs/playground/),
  where you draw a graph and watch it.
- [Performance](https://github.com/Casuso/beacon-attraction-geometric-graphs/blob/main/docs/PERFORMANCE.md),
  measured on large scenarios.
- [The repository](https://github.com/Casuso/beacon-attraction-geometric-graphs), with the C#
  and Rust versions.

## License

MIT.
