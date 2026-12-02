# beacon-attraction

Beacon attraction in geometric graphs, in Rust. Put a beacon on a vertex: an object at any
other vertex moves along the edge that brings it closer to the beacon fastest, and keeps moving
while its distance shrinks. It reaches the beacon, or it stops at a vertex or inside an edge.
This crate computes where every object ends, the vertices a beacon attracts, the kernel (the
vertices that attract every vertex) and covers (sets of beacons that together attract every
vertex). Every decision is exact: coordinates are decimals, and every comparison is made in
integers.

> **0.1.0 is not on crates.io yet.** Until it is, depend on it from a clone of the
> [repository](https://github.com/Casuso/beacon-attraction-geometric-graphs), by path.

## Install

```sh
cargo add beacon-attraction
```

Rust 1.100 or later, edition 2024.

## Example

![A graph of five vertices: beacon 0 attracts 1 and 3; the objects at 2 and 4 slide toward each other along their edge and stop at the dead point (28/5, 11/5).](https://raw.githubusercontent.com/Casuso/beacon-attraction-geometric-graphs/main/docs/images/readme-example.svg)

Five vertices and five edges, with the beacon at vertex 0. The objects at 1 and 3 reach it.
The objects at 2 and 4 slide toward each other along their edge and stop where it passes
closest to the beacon, at the dead point (28/5, 11/5), exactly.

```rust
use beacon_attraction::{AttractionGraph, GeometricGraph};

let graph = GeometricGraph::from_points(
    0,                                                // decimals
    [[2, 4], [8, 4], [5, 1], [7, 6], [7, 5]],         // vertices 0 to 4
    [(0, 1), (0, 3), (1, 3), (1, 4), (2, 4)],         // edges
)?;

// The vertices beacon 0 attracts.
assert_eq!(graph.attraction_beacon_tree(0).vertices(), [0, 1, 3]);

// Where the object at 4 stops.
let end = graph.attraction_path(0, 4).end().to_string();
assert_eq!(end, "dead point (28/5, 11/5) on segment (2, 4)");

// No single beacon attracts every vertex, but two do, and no fewer can.
assert!(graph.kernel().is_empty());
let cover = graph.minimum_cover(None);
assert_eq!(cover.beacons(), [1, 4]);
assert!(cover.is_optimal());
# Ok::<(), beacon_attraction::GraphError>(())
```

## What it has

- **Graphs:** `GeometricGraph` and `DirectedGeometricGraph` to build and edit, in any
  dimension; `to_frozen()` gives an immutable copy with neighbor indexes, for repeated and
  parallel queries. Every edit is validated: no vertex may lie inside an edge, and no two may
  coincide.
- **Attraction**, through the `AttractionGraph` trait: `attraction_path`, `attraction_tree`,
  `attraction_beacon_tree` (the attracted set) and `attraction_forest` (where every object
  ends).
- **Components** (`components()`), the **kernel** (`kernel()`), and the **covers**:
  `minimum_cover`, exact, and `greedy_cover`, fast, each with a lower bound and an optional
  time limit.
- **Parallelism:** the `_with` variants take `ParallelOptions`, on rayon, with cancellation.

The design and its reasons are in
[docs/RUST-API.md](https://github.com/Casuso/beacon-attraction-geometric-graphs/blob/main/docs/RUST-API.md).

## Exactness

Coordinates come in as integers, decimal text, floats or `Decimal`s, and are stored as integers
scaled to the graph's fixed number of decimals. Every decision, which edge is steepest, whether
two are tied, where an object stops, is made with exact integer arithmetic, in `i128` while the
bit-length bound allows it and in `BigInt` beyond, and dead points come back as exact
`Rational`s. Ties are real: two equally steep edges stop the object, as the model says. No
unsafe code. The same language-neutral conformance suite checks this crate and its C# and
Python siblings.

## Links

- [The model](https://github.com/Casuso/beacon-attraction-geometric-graphs/blob/main/docs/MODEL.md):
  the rules and the exact predicates.
- [The explainer](https://casuso.github.io/beacon-attraction-geometric-graphs/explainer/attraction-predicates.html)
  and [the playground](https://casuso.github.io/beacon-attraction-geometric-graphs/playground/),
  where you draw a graph and watch it, computed by this crate in WebAssembly.
- [Performance](https://github.com/Casuso/beacon-attraction-geometric-graphs/blob/main/docs/PERFORMANCE.md),
  measured on large scenarios.
- [The repository](https://github.com/Casuso/beacon-attraction-geometric-graphs), with the C#
  and Python versions.

## License

MIT.
