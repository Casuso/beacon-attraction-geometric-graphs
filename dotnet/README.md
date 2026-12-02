# BeaconAttraction

Beacon attraction in geometric graphs, for .NET. Put a beacon on a vertex: an object at any
other vertex moves along the edge that brings it closer to the beacon fastest, and keeps moving
while its distance shrinks. It reaches the beacon, or it stops at a vertex or inside an edge.
This library computes where every object ends, the vertices a beacon attracts, the kernel (the
vertices that attract every vertex) and covers (sets of beacons that together attract every
vertex). Every decision is exact: coordinates are decimals, and every comparison is made in
integers.

> **0.1.0 is not on NuGet yet.** Until it is, reference the project from a clone of the
> [repository](https://github.com/Casuso/beacon-attraction-geometric-graphs).

## Install

```sh
dotnet add package BeaconAttraction
```

.NET 10 or later.

## Example

![A graph of five vertices: beacon 0 attracts 1 and 3; the objects at 2 and 4 slide toward each other along their edge and stop at the dead point (28/5, 11/5).](https://raw.githubusercontent.com/Casuso/beacon-attraction-geometric-graphs/main/docs/images/readme-example.svg)

Five vertices and five edges, with the beacon at vertex 0. The objects at 1 and 3 reach it.
The objects at 2 and 4 slide toward each other along their edge and stop where it passes
closest to the beacon, at the dead point (28/5, 11/5) = (5.6, 2.2).

```csharp
using BeaconAttraction;

var graph = new GeometricGraph(dimension: 2, decimals: 0);
foreach (var (x, y) in new[] { (2, 4), (8, 4), (5, 1), (7, 6), (7, 5) })
{
    graph.AddVertex(x, y);
}

foreach (var (u, v) in new[] { (0, 1), (0, 3), (1, 3), (1, 4), (2, 4) })
{
    graph.AddEdge(u, v);
}

// The vertices beacon 0 attracts, and where the object at 4 stops.
Console.WriteLine($"Attracted: {string.Join(", ", graph.AttractionBeaconTree(0).Vertices)}");
Console.WriteLine($"The object at 4: {graph.AttractionPath(0, 4).End}");

// No single beacon attracts every vertex, but two do, and no fewer can.
Console.WriteLine($"Kernel: [{string.Join(", ", graph.Kernel())}]");
var cover = graph.MinimumCover();
Console.WriteLine($"Minimum cover: {string.Join(", ", cover.Beacons)}, optimal: {cover.IsOptimal}");
```

It prints:

```text
Attracted: 0, 1, 3
The object at 4: DeadPointEnd { Segment = {2, 4}, Point = [5.6, 2.2] }
Kernel: []
Minimum cover: 1, 4, optimal: True
```

## What it has

- **Graphs:** `GeometricGraph` and `DirectedGeometricGraph` to build and edit, in any
  dimension; `ToFrozen()` gives an immutable copy with neighbor indexes, for repeated and
  parallel queries. Every edit is validated: no vertex may lie inside an edge, and no two may
  coincide.
- **Attraction:** `AttractionPath`, `AttractionTree`, `AttractionBeaconTree` (the attracted
  set) and `AttractionForest` (where every object ends).
- **Components** (`Components()`), the **kernel** (`Kernel()`), and the **covers**:
  `MinimumCover`, exact, and `GreedyCover`, fast, each with a lower bound and an optional time
  limit.
- **Parallelism:** the queries take `ParallelOptions`, with cancellation.

The design and its reasons are in
[docs/CSHARP-API.md](https://github.com/Casuso/beacon-attraction-geometric-graphs/blob/main/docs/CSHARP-API.md).

## Exactness

Coordinates come in as `decimal`s and are stored as integers scaled to the graph's fixed number
of decimals. Every decision, which edge is steepest, whether two are tied, where an object
stops, is made with exact integer arithmetic, in `Int128` while the bit-length bound allows it
and in `BigInteger` beyond. Ties are real: two equally steep edges stop the object, as the model
says. A dead point is decided exactly and reported as the nearest `decimal`; in the example,
5.6 and 2.2 are exact. The same language-neutral conformance suite checks this library and its
Python and Rust siblings.

## Links

- [The model](https://github.com/Casuso/beacon-attraction-geometric-graphs/blob/main/docs/MODEL.md):
  the rules and the exact predicates.
- [The explainer](https://casuso.github.io/beacon-attraction-geometric-graphs/explainer/attraction-predicates.html)
  and [the playground](https://casuso.github.io/beacon-attraction-geometric-graphs/playground/),
  where you draw a graph and watch it.
- [Performance](https://github.com/Casuso/beacon-attraction-geometric-graphs/blob/main/docs/PERFORMANCE.md),
  measured on large scenarios.
- [The repository](https://github.com/Casuso/beacon-attraction-geometric-graphs), with the
  Python and Rust versions.

## License

MIT.
