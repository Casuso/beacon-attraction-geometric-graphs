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
- Dimension and fixed precision `k` are given when the graph is created, both required:
  `new GeometricGraph(dimension: 2, decimals: 2)`, with `0 ≤ k ≤ 28`. A vertex with
  the wrong number of coordinates is rejected.

## Coordinate input

Accepted types: `decimal`, `int`, `long`, `float` and `double`, each with its own overload. (`Int128` input is not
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

Validation can be turned off when the graph is created (MODEL.md §2, E4):
`new GeometricGraph(2, 1, validate: false)`. That skips the geometric checks (coincident
positions, vertex inside an edge); results on a graph that breaks them are unspecified.
Precision, size limits and self-loops are always checked. There is no
separate "validate everything later" step.

A rejected operation throws `GraphValidationException`, which lists every violation the
operation would cause:

```csharp
public abstract record Violation;
public sealed record CoincidentVertices(int First, int Second) : Violation;
public sealed record VertexInsideEdge(int Vertex, Edge Edge) : Violation;
public sealed record PrecisionExceeded(int Vertex) : Violation;
public sealed record CoordinateOutOfRange(int Vertex) : Violation;   // |value · 10^k| > 2^126 − 1
public sealed record SelfLoop(int Vertex) : Violation;
```

A vertex being added is referred to by the id it would get. Usage errors are not
violations and throw the standard exceptions: an unknown vertex id
(`ArgumentOutOfRangeException`), the wrong number of coordinates, NaN or infinity
(`ArgumentException`).

## Operations

| Operation | v1 | Notes |
|---|---|---|
| Add vertex | yes | Checked against all edges (vertex inside an edge) and all positions (coincidence). |
| Move vertex | yes | Checked like an addition, plus every edge at the vertex against all vertices. Rejected moves leave the graph unchanged. |
| Remove vertex | **no** | Deferred (see `TODO.md`). |
| Add edge | yes | Checked against all vertices (vertex inside the edge) and self-loops. Returns `false` if the edge already exists (like `HashSet.Add`). |
| Remove edge | yes | Removing an edge cannot create a violation, so it is never rejected. Returns `false` if there was no such edge. |

```csharp
public sealed class GeometricGraph : IGeometricGraph
{
    public GeometricGraph(int dimension, int decimals, bool validate = true);

    public int AddVertex(params ReadOnlySpan<decimal> coordinates);   // also double, float, long, int
    public void MoveVertex(int vertex, params ReadOnlySpan<decimal> to);  // same overloads
    public bool AddEdge(int u, int v);        // false: the edge already exists
    public bool RemoveEdge(int u, int v);
}

public interface IGeometricGraph          // also implemented by the frozen copy
{
    int Dimension { get; }
    int Decimals { get; }
    int VertexCount { get; }
    int EdgeCount { get; }
    IReadOnlyList<decimal> Coordinates(int vertex);   // original units
    IReadOnlyList<int> Neighbors(int vertex);
    bool HasEdge(int u, int v);
    IEnumerable<Edge> Edges { get; }                  // each edge once, smaller id first
}
```

Integer literals pick the `int` overload (`g.AddVertex(4, 1)`); a literal with a decimal
point picks `double` (`g.AddVertex(2, 0.5)`).

## Identity

- **Vertex ids.** Vertex ids are stable for the lifetime of the graph and are never
  reused. You can assume they are contiguous (`0, 1, 2, …`) as long as vertex removal
  is not supported.
- **Edges** have no id and no stored orientation. An edge is identified by its two
  endpoints: `(u, v)` and `(v, u)` name the same edge. Adding an existing edge changes
  nothing, so the pair is unique.
- **`Edge` values** are ordered pairs, `readonly record struct Edge(int U, int V)`, because
  a path reports a dead point's edge in the direction of travel. `Edge(0, 1)` and
  `Edge(1, 0)` are different values; `edge.Normalized()` puts the smaller id first.
- **Storage.** A vertex is its id: there are no vertex objects. Coordinates live in one
  flat `Int128` array, neighbors in one list per vertex. There is no separate edge set:
  duplicate checks and `HasEdge` scan the shorter neighbor list.

## Reported values

- **No `t`.** The projection parameter `t` depends on the edge's orientation and is not
  part of any result (MODEL.md §5). P3 decides with integers.
- **Dead points** are reported as `decimal` coordinates, at the full precision `decimal`
  allows. Points with a finite decimal form, such as `(1, 0)` or `(1.5, 0.5)`, are exact.
  Others are rounded, for example `(16/17, 4/17)` → `(0.9411764705882352941176470588,
  0.2352941176470588235294117647)`. Users round further with `Math.Round(x, k)`.
- The exact point (integer numerators over a common denominator) is kept internal, for
  the tests and the conformance runner.
- **Edge direction in results.** In a path, a dead point's edge is in the direction of
  travel: `(u, v)` when the object left `u` toward `v`. In a tree, a dead point has no
  direction (both endpoints may slide into it), so its edge has the smaller id first.

## Attraction

Three methods, on both the mutable graph and the frozen copy. All three are computed
eagerly and return self-contained results that never consult the graph again.

| Method | Returns | Work |
|---|---|---|
| `graph.AttractionPath(b, v)` | `AttractionPath` | greedy steps from `v` only |
| `graph.AttractedTree(b)` | `AttractionTree` | reverse search from `b`: the tree of `b` and its neighbors, at most `O(E)` |
| `graph.AttractionForest(b)` | `AttractionForest` | one greedy step per vertex, `O(E)` |

They share one internal greedy step, and their results agree:
`AttractionForest(b).Trees[0]` has the same contents as `AttractedTree(b)`, and every
vertex's place in a tree matches its `AttractionPath`. Property tests check both.

Example (MODEL.md §6): beacon `0`; vertices `0 (0,0)`, `1 (2,0)`, `2 (4,1)`, `3 (−2,4)`,
`4 (2,4)`, `5 (−4,6)`, `6 (6,−4)`, `7 (8,−2)`; edges `{0,1} {1,2} {3,4} {5,3} {6,7}`.

```
 Tree A — Beacon 0       Tree B — DeadPoint (0,4) on {3,4}      Tree C — DeadVertex 6 (NoDescent)
   0                       ✕ (0,4)                                6
   └─ 1                    ├─ 3                                   └─ 7
      └─ 2                 │  └─ 5
                           └─ 4
```

### Ends

```csharp
abstract record AttractionEnd;
record BeaconEnd(int Vertex) : AttractionEnd;
record DeadVertexEnd(int Vertex, StuckReason Reason) : AttractionEnd;   // Tie | NoDescent
record DeadPointEnd(Edge Edge, decimal[] Point) : AttractionEnd;
```

### Path

```csharp
AttractionPath p = graph.AttractionPath(beacon: 0, vertex: 5);
p.Beacon       // 0
p.Vertices     // [5, 3]
p.End          // DeadPointEnd { Edge = (3, 4), Point = (0, 4) }: direction of travel
p.IsAttracted  // false (End is the beacon)
```

`Vertices` is a list of vertex ids. It ends with the beacon, with the dead vertex, or with
the vertex the object left.

### Tree

```csharp
abstract class AttractionNode { IReadOnlyList<VertexNode> Children { get; } }  // ascending id
sealed class VertexNode : AttractionNode
{
    int Vertex { get; }
    AttractionNode? Parent { get; }        // null only for a vertex that is the root
}
sealed class DeadPointNode : AttractionNode { Edge Edge { get; } decimal[] Point { get; } }  // root only

AttractionTree t = forest.Trees[1];        // tree B
t.Beacon          // 0
t.End             // DeadPointEnd { Edge = (3, 4), Point = (0, 4) }
t.Root            // DeadPointNode; for beacon and dead-vertex trees, the VertexNode of that vertex
t.Root.Children   // [VertexNode 3, VertexNode 4]
t.Count           // 3 (vertices)
t.Vertices        // 3, 4, 5: IEnumerable<int>, breadth-first from the root
```

Children are always vertices; only a root can be a dead point. There is no lookup from a
vertex id to its node for now (traverse instead); it can be added later. Internally a
tree can be stored as arrays, with nodes as small handles into them.

### Forest

```csharp
AttractionForest f = graph.AttractionForest(beacon: 0);
f.Beacon          // 0
f.Trees           // [A, B, C]: the tree of the beacon first, then by smallest vertex id
f.AttractedTree   // shorthand for Trees[0]
```

Every vertex is in exactly one tree.

## Kernel

```csharp
IReadOnlyList<int> k = graph.VertexKernel();   // [5, 8]: K_V(G), ascending
bool inside = graph.IsInVertexKernel(5);       // true
```

(The explainer playground graph.) Both use the early-exit test of MODEL.md §6, result 3:
`b` is in the kernel when every other vertex has a greedy step that reaches its neighbor,
and the test stops at the first vertex that does not. No tree is built. `VertexKernel()`
tries the vertices in the move-to-front order of MODEL.md §9; `IsInVertexKernel(b)` tries
them fewest edges first. The size of an
attracted set is available as `graph.AttractedTree(b).Count`.

## Parallel execution

```csharp
var forest = graph.AttractionForest(0);                                       // sequential (default)
var forest = graph.AttractionForest(0, new ParallelOptions());                // parallel, all cores
var kernel = graph.VertexKernel(new ParallelOptions { MaxDegreeOfParallelism = 4 });
```

- `AttractedTree`, `AttractionForest`, `VertexKernel` and `IsInVertexKernel` take an
  optional `ParallelOptions` (standard .NET: thread limit and `CancellationToken`).
  `AttractionPath` has no parallel form: each step needs the previous one.
- **Sequential by default.** Parallel runs only when asked.
- **Same results as sequential**, always (same trees, same order). Property tests check it.
- **Mutable graph:** a parallel call (like any call) must not run while the graph is
  modified. A version counter detects it and the call throws `InvalidOperationException`.
  The frozen copy has no such restriction.

How each method runs in parallel (internal; thresholds tuned by benchmarks):

| Method | Strategy |
|---|---|
| `AttractionForest` | Phase 1 in parallel: the greedy step of every vertex, each writing only its own entry. Phase 2 sequential: grouping into trees, `O(V)` array work. |
| `AttractedTree` | Reverse search from `b`, sequential while the queue is short. It goes parallel when the queue reaches `S` vertices, or when `V / cores` greedy steps have been spent (whichever comes first). The queued vertices are roots of disjoint subtrees, explored in parallel in bounded chunks. Greedy steps are cached in a shared array, written without locks (two threads may compute the same step; the value is the same). Small trees never go parallel. |
| `VertexKernel` | Candidates in parallel, handed out in small chunks. Each worker thread has its own move-to-front list (no sharing). |
| `IsInVertexKernel(b)` | A first chunk of vertices sequentially, fewest edges first; if `b` survives, the rest in parallel chunks, all stopped at the first failure. |

`Freeze()` also sorts the neighbors of each vertex in parallel, internally.

Measurements behind the `AttractedTree` strategy (cost model, 8 cores, 200 beacons per
family, about 16,000 vertices; `python3 tools/research/measure.py --trees 16000`):

| Family | All greedy steps in parallel | Split at queue `S` + step trigger |
|---|---|---|
| King's grid, Delaunay, dense random geometric | 6.9–8.0× | 5.9–6.4× |
| Gabriel | 5.4× | 4.1× |
| Sparse random geometric, spanning tree (small trees) | 0.01–0.14× (much slower) | 1.0× |
| Cycle on a circle (large, narrow tree) | 8.0× | 1.6× |

Computing every greedy step in parallel wastes work on small trees, so it is used only by
`AttractionForest`. Starting the search sequentially and splitting into subtrees never
loses. A further option, for large narrow trees, is to switch to all greedy steps in
parallel once `V / cores` steps are spent (4.3× on the cycle); it is not in v1.

