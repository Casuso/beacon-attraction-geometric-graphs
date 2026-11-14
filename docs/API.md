# C# API design (Phase 1, in progress)

Decisions on the public C# API, agreed in the Phase 1 design discussion. Behavior is
specified in [`MODEL.md`](MODEL.md); this file only covers how the library exposes it.
Items marked **open** are still being discussed.

## Graph lifecycle

- **Mutable graph.** `GeometricGraph` is mutable. Every operation is validated when it
  is made (MODEL.md §2 M2). An operation that would make the graph invalid is rejected,
  and the graph is left unchanged.
- **Frozen copy.** `Freeze()` returns an immutable, optimized copy of the graph. It
  builds the structures that need the whole graph (for example the 2D circular order
  of neighbors). Results computed from a frozen copy never go stale.
- Dimension and fixed precision `k` are given when the graph is created. A vertex with
  the wrong number of coordinates is rejected.

## Coordinate input

Accepted types: `decimal`, `int`, `long`, `float` and `double`. (`Int128` input is not
accepted for now; `long` covers ±9.2×10¹⁸. It can be added later without breaking changes.)

- `float` and `double` are converted through `decimal` first (`double`: 15 significant
  digits, `float`: 7), so `0.1f` and `0.1` both become exactly `0.1` (MODEL.md §8.1).
- Every coordinate must fit the graph's precision `k`, and its scaled value
  (`value × 10^k`) must satisfy `|scaled| ≤ 2^126 − 1` (MODEL.md §8.2). Only an extreme
  `decimal` or `double` can exceed it.

## Errors

Every operation (add vertex, move vertex, add edge, remove edge) is checked individually
when it is called and throws immediately. A rejected operation leaves the graph
unchanged, so invalid data never enters it.

Validation can be turned off when the graph is created (MODEL.md §2, E4). Nothing is
checked then, and results on an invalid graph are unspecified. There is no separate
"validate everything later" step.

## Operations

| Operation | v1 | Notes |
|---|---|---|
| Add vertex | yes | Checked against all edges (vertex inside an edge) and all positions (coincidence). |
| Move vertex | yes | Checked like an addition, plus every edge at the vertex against all vertices. Rejected moves leave the graph unchanged. |
| Remove vertex | **no** | Deferred (see `TODO.md`). |
| Add edge | yes | Checked against all vertices (vertex inside the edge), self-loops and duplicates. |
| Remove edge | yes | Removing an edge cannot create a violation, so it is never rejected. |

## Identity

- **Vertex ids.** Vertex ids are stable for the lifetime of the graph and are never
  reused. You can assume they are contiguous (`0, 1, 2, …`) as long as vertex removal
  is not supported.
- **Edges** have no id and no stored orientation. An edge is identified by its two
  endpoints: `(u, v)` and `(v, u)` name the same edge. Duplicates are rejected, so the
  pair is unique.

## Reported values

- **No `t`.** The projection parameter `t` depends on the edge's orientation and is not
  part of any result (MODEL.md §5). P3 decides with integers.
- **Dead points** are reported as `decimal` coordinates, at the full precision `decimal`
  allows. Points with a finite decimal form, such as `(1, 0)` or `(1.5, 0.5)`, are exact.
  Others are rounded, for example `(16/17, 4/17)` → `(0.9411764705882352941176470588,
  0.2352941176470588235294117647)`. Users round further with `Math.Round(x, k)`.
- The exact point (integer numerators over a common denominator) is kept internal, for
  the tests and the conformance runner.
- **Edge direction in results.** A vertex stuck on an edge reports the edge in its
  direction of travel: `(u, v)` when it left `u` toward `v`.
