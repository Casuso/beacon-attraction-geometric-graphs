# C# API design

Decisions on the C# API, agreed in the design discussions. Behavior is specified in
[`MODEL.md`](MODEL.md); this file covers how the library exposes it, and the internal
designs behind that (neighbor indexes, parallel strategies). What the calls cost, measured
on graphs of up to a million vertices, is in [`PERFORMANCE.md`](PERFORMANCE.md).

## Graph lifecycle

- **Mutable graphs.** `GeometricGraph` (undirected) and `DirectedGeometricGraph` (its links
  are arcs, MODEL.md §2 M1) are mutable. Every operation is validated when it is made
  (MODEL.md §2 M2). An operation that would make the graph invalid is rejected, and the
  graph is left unchanged.
- **Frozen copy.** `g.ToFrozen()` returns a `FrozenGeometricGraph`, or a
  `FrozenDirectedGeometricGraph` for a directed graph: an immutable, optimized copy of the
  graph, with the same vertex ids. It implements the same interface as its source and has
  no operations. The name and the `To` prefix follow .NET's frozen collections
  (`ToFrozenDictionary()`): the source graph stays mutable. It builds the structures that
  need the whole graph (packed arrays, an exact bounding box, the vertices in order of
  out-degree for the kernel tests, the components and a directed graph's sink parts, and in
  2D the circular order of neighbors). Results
  computed from a frozen copy never go stale, and it can be queried from any number of
  threads at once. `g.ToFrozen(NeighborIndexKind.Precomputed)` also computes every
  steepest step once and keeps them ("Precomputed steps", below).
- **Directed and undirected copies.** `g.ToDirected()` makes each edge its two arcs, one
  each way, and every query gives the same result. `d.ToUndirected()` makes each segment
  an edge, whether one arc lies on it or two, so it loses the directions:
  `d.ToUndirected().ToDirected()` has both arcs of every segment. Both keep the vertex ids,
  and later changes to the source do not affect them.
- **No second validation.** `ToFrozen()`, `ToDirected()` and `ToUndirected()` do not check
  the graph again: a copy has the source's positions and segments, so it is exactly as
  valid. A graph built with `validate: false` stays unchecked, and so do its copies; a
  mutable copy of a validated graph validates its own changes.
- Dimension and fixed precision `k` are given when the graph is created, both required:
  `new GeometricGraph(dimension: 2, decimals: 2)`, with `0 ≤ k ≤ 28`. A vertex with
  the wrong number of coordinates is rejected.

## Coordinate input

Coordinates are `decimal`, the only input type (MODEL.md §8.1):

```csharp
g.AddVertex(4, 1);                  // int literals convert to decimal implicitly
g.AddVertex(2.5m, 0.25m);           // decimal literals
g.AddVertex((decimal)x, (decimal)y); // double data: the caller converts (15 significant digits)
```

- Every coordinate must fit the graph's precision `k`, and its scaled value
  (`value × 10^k`) must satisfy `|scaled| ≤ 2^126 − 1` (MODEL.md §8.2). Only an extreme
  `decimal` with many decimals can exceed it.

## Errors

Every operation (add or move a vertex, add or remove an edge or an arc) is checked
individually when it is called and throws immediately; removing a vertex needs no check. A rejected operation leaves the
graph unchanged, so invalid data never enters it.

Build a graph by adding the vertices first, then the edges or arcs. A new link is checked
with a few hash lookups, but a new vertex is checked against every segment so far, `O(E)`,
so a graph grown vertex by vertex costs up to `O(V·E)` to build (MODEL.md §2,
"Validation"). Moving a vertex also costs `O(E)`. An arc whose opposite arc exists is not
checked: its segment already is.

Validation can be turned off when the graph is created (MODEL.md §2, E4):
`new GeometricGraph(2, 1, validate: false)`. That skips the geometric checks (coincident
positions, vertex inside a segment); results on a graph that breaks them are unspecified.
Precision, size limits and self-loops are always checked. There is no
separate "validate everything later" step.

A rejected operation throws `GraphValidationException`, which lists every violation the
operation would cause:

```csharp
public abstract record Violation;
public sealed record CoincidentVertices(int First, int Second) : Violation;
public sealed record VertexInsideSegment(int Vertex, Segment Segment) : Violation;   // an edge's or an arc's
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
| Add vertex | yes | Checked against all segments (vertex inside a segment) and all positions (coincidence). |
| Move vertex | yes | Checked like an addition, plus every segment at the vertex (of its arcs both ways) against all vertices. Rejected moves leave the graph unchanged. |
| Remove vertex | yes | Never rejected. Removes its links, then every vertex above it takes the id one below its own (MODEL.md §2, "Removing a vertex"). **Costly:** `O(V·d + E)`, where every other operation costs a degree or the edges. |
| Add edge or arc | yes | Checked against all vertices (vertex inside its segment) and self-loops; an arc only when its segment is new. Returns `false` if it already exists (like `HashSet.Add`). |
| Remove edge or arc | yes | Removing a link cannot create a violation, so it is never rejected. Returns `false` if there was no such link. Removing `u→v` leaves `v→u`, and the segment stays until its last arc goes. |

```csharp
public sealed class GeometricGraph : IGeometricGraph
{
    public GeometricGraph(int dimension, int decimals, bool validate = true);

    public int AddVertex(params ReadOnlySpan<decimal> coordinates);
    public void MoveVertex(int vertex, params ReadOnlySpan<decimal> to);
    public void RemoveVertex(int vertex);     // the ids above it shift down: costly, O(V·d + E)
    public bool AddEdge(int u, int v);        // false: the edge already exists
    public bool RemoveEdge(int u, int v);

    public DirectedGeometricGraph ToDirected();    // each edge becomes its two arcs
    public FrozenGeometricGraph ToFrozen(          // an immutable copy
        NeighborIndexKind index = NeighborIndexKind.Automatic,
        ParallelOptions? parallel = null);
}

public sealed class DirectedGeometricGraph : IDirectedGeometricGraph
{
    public DirectedGeometricGraph(int dimension, int decimals, bool validate = true);

    public int AddVertex(params ReadOnlySpan<decimal> coordinates);
    public void MoveVertex(int vertex, params ReadOnlySpan<decimal> to);
    public void RemoveVertex(int vertex);     // its arcs both ways; the ids above it shift down
    public bool AddArc(int u, int v);         // false: the arc u→v already exists
    public bool RemoveArc(int u, int v);      // the arc v→u, if any, stays

    public GeometricGraph ToUndirected();     // each segment becomes an edge
    public FrozenDirectedGeometricGraph ToFrozen(
        NeighborIndexKind index = NeighborIndexKind.Automatic,
        ParallelOptions? parallel = null);
}

public enum NeighborIndexKind { Automatic, Precomputed }   // how the frozen copy finds its steps

public sealed class FrozenGeometricGraph : IGeometricGraph { }                   // queries only
public sealed class FrozenDirectedGeometricGraph : IDirectedGeometricGraph { }   // queries only

public interface IAttractionGraph                     // what all four classes share
{
    int Dimension { get; }
    int Decimals { get; }
    int VertexCount { get; }
    IReadOnlyList<decimal> Coordinates(int vertex);   // original units
    // and the components, attraction and kernel queries ("Components", "Attraction" and "Kernel", below)
}

public interface IGeometricGraph : IAttractionGraph
{
    int EdgeCount { get; }
    IEnumerable<Edge> Edges { get; }                  // each edge once
    IReadOnlyList<int> Neighbors(int vertex);         // in no particular order
    bool HasEdge(int u, int v);                       // in either order
}

public interface IDirectedGeometricGraph : IAttractionGraph
{
    int ArcCount { get; }                             // a two-way link counts twice
    IEnumerable<Arc> Arcs { get; }                    // each arc once, in order of its tail
    IReadOnlyList<int> OutNeighbors(int vertex);      // where an object at the vertex can move
    IReadOnlyList<int> InNeighbors(int vertex);       // the tails of the arcs into it
    bool HasArc(int u, int v);                        // one way: v→u is another arc
}
```

The four classes form a grid: the two in a row (undirected or directed) share an
interface, so code can take a graph or its frozen copy alike; the two in a column
(mutable or frozen) share an internal engine ("Identity", below). The two rows offer the
same operations, named after edges or after arcs.

Integer arguments convert to `decimal` implicitly (`g.AddVertex(4, 1)`). A `double` does
not: `g.AddVertex(2, 0.5)` does not compile, and the caller writes `0.5m` or `(decimal)x`.

## Identity

- **Vertex ids.** Vertex ids are always contiguous, `0` to `VertexCount − 1`: a vertex's id
  is its place in the graph. Adding, moving and the link operations never change an id.
  `RemoveVertex(w)` does: every vertex above `w` takes the id one below its own, and every
  link follows its vertices (MODEL.md §2, "Removing a vertex"). So an id kept from before a
  removal may name another vertex after it, or none, and nothing detects it; results and
  frozen copies made before keep the numbering of their time.
  - **A costly operation.** Every id above `w` stored in the graph changes: the coordinates
    shift (`RemoveRange`), every neighbor list is renumbered, and the validator builds its
    hash tables of positions and segments again, `O(V·d + E)` for one vertex. Adding or
    removing a link costs its degree. A graph that loses many vertices is cheaper built again
    without them.
  - **Example:** the path `0 (0,0)`, `1 (2,0)`, `2 (4,1)`, `3 (6,0)` with the edges `{0,1}`,
    `{1,2}`, `{2,3}`, after `RemoveVertex(1)`, is `0 (0,0)`, `1 (4,1)`, `2 (6,0)` with the edge
    `{1,2}`, which was `{2,3}`.
  - The bounding box that picks the arithmetic and the validator's position lattice stay as
    they were: a removal can only make them looser, which is still correct.
- **Edges and arcs** have no id. An edge is identified by its two endpoints: `(u, v)` and
  `(v, u)` name the same edge. An arc is identified by its tail and its head: `u→v` and
  `v→u` are two arcs, on one segment. Adding an existing edge or arc changes nothing, so
  each is unique.
- **Link values** are `readonly record struct`s of two vertex ids, `U` and `V`:
  - `Segment(U, V)`, where a link lies. A segment has no direction, so it puts the smaller
    id first: `new Segment(2, 1)` is `Segment(1, 2)`, and the two are equal. Violations
    and dead points name segments.
  - `Edge(U, V)`, an edge of an undirected graph, also smaller id first. `edge.Segment` is
    its segment.
  - `Arc(U, V)`, from `U` to `V`, never reordered: `Arc(1, 2)` and `Arc(2, 1)` differ.
    `arc.Segment` is its segment, which the opposite arc shares.

  C# structs cannot inherit, so an edge or an arc gives its segment rather than being one.
  `Edge` and `Arc` print only their ids, as `Edge { U = 1, V = 2 }`.
- **Storage.** A vertex is its id: there are no vertex objects. Each public class forwards
  every call to an internal engine, `MutableGraph` or `FrozenGraph` (folder `Graph/Engines/`),
  which stores the graph and runs its queries; the algorithms read the engines through
  the internal `IGraphView`. Coordinates live in one flat `Int128` array. Links are stored
  as arcs: one list of out-neighbors and one of in-neighbors per vertex. An undirected
  graph keeps a single set of lists for both, so an edge is stored at both ends. There is
  no separate edge set: duplicate checks, `HasEdge` and `HasArc` scan the shorter of `u`'s
  out-list and `v`'s in-list. The frozen copy packs the out-neighbors in two arrays
  (compressed sparse row): every vertex's out-neighbors back to back, and the offset where
  each vertex's run starts; a directed copy has a second pair for the in-neighbors. The
  validator keeps the segments.
- **Components.** The frozen copy also keeps its components (MODEL.md §9), weak ones in a
  directed graph, in a `ComponentTable` built in `ToFrozen` by one graph search per
  component, sequentially:
  - the component of each vertex (an `int[V]`), numbered in the order of the components'
    smallest vertex;
  - the vertices of each component, packed as the neighbors are: every component's vertices
    back to back, ascending (an `int[V]`), and the offset where each component's run starts;
  - the vertices reached by all of each component (those that every vertex of it reaches:
    the kernel's candidates), packed the same way. In a directed copy, its sink part,
    ascending, or an empty run when it has two or more (at most an `int[V]`), found by the
    three searches of MODEL.md §9, run on each component. In an undirected copy, all its
    vertices: the same two arrays, as its in-neighbors are its out-neighbors.

  The table is read by component number: `ComponentNumber(v)` gives `v`'s, and
  `ComponentVertices(c)` and `ReachedByAll(c)` give component `c`'s runs as views of the
  table's arrays (`ReadOnlyMemory<int>`), so reading copies nothing; a caller that needs its
  own array copies the view. Two vertices are in the same component when their numbers are
  equal, and the graph is connected when it has one component. The public `Components()`
  ("Components", below) returns this table, without its reached-by-all members, which stay
  internal; the internal graph search `Component(v)` gives a view of one component on a
  frozen copy. The mutable graph, whose components change with every link, builds a new
  table on each call of `Components()`, and its kernel queries search on each call.
  Building the table makes `ToFrozen` up to 10% slower on one thread for an undirected graph,
  and 50 to 70% for a directed one, whose table also needs the three searches of each
  component. On eight threads, as the table is built on one, a directed freeze takes 2.2 to
  2.8 times as long: 476 ms instead of 170 at a million vertices
  ([`PERFORMANCE.md`](PERFORMANCE.md), "C#", run of 2026-11-30).

  A graph search marks the vertices it finds in an `IVertexSet` of one of two kinds:
  `VertexFlags`, one flag per vertex, for a search that may cover the whole graph, or for
  the searches of every component, which share no vertex and so share the flags; and
  `VertexHashSet` for one component of a mutable graph, which may be much smaller than the
  graph. Both are structs, so each search is compiled for its kind, with no interface call
  per vertex. A mutable graph uses flags for every search that may cover it: its
  `Components()`, and `Kernel()`'s search from vertex 0 and its candidates' searches when the
  component is the whole graph.
- **Neighbor order** is unspecified. The mutable graph keeps insertion order (removing a
  link moves the last neighbor into its place); the frozen copy may reorder them for its
  search structures (in 2D, by angle). `ToUndirected()` lists each vertex's out-neighbors,
  then its in-neighbors with no arc back, so `g.ToDirected().ToUndirected()` keeps `g`'s
  order.

## Reported values

- **No `t`.** The projection parameter `t` depends on the edge's orientation and is not
  part of any result (MODEL.md §5). P3 decides with integers.
- **Dead points** are reported as `decimal` coordinates, at the full precision `decimal`
  allows. Points with a finite decimal form, such as `(1, 0)` or `(1.5, 0.5)`, are exact.
  Others are rounded, for example `(16/17, 4/17)` → `(0.9411764705882352941176470588,
  0.2352941176470588235294117647)`. Users round further with `Math.Round(x, k)`.
- No exact fraction is kept: a dead point goes from P3's integers straight to its
  `decimal` coordinates, and `DeadPointEnd` holds those.
- **Dead points** are named by their segment, smaller id first. The direction of travel
  into one is from the last vertex of the path toward the segment's other endpoint
  (MODEL.md §6).

## Attraction

Four methods, on `IAttractionGraph` (so on all four graph classes). All
four are computed eagerly and return self-contained results that never consult the graph
again. The parallel overloads are described under "Parallel execution".

| Method | Returns | Work |
|---|---|---|
| `graph.AttractionPath(b, v)` | `AttractionPath` | steepest steps from `v` only |
| `graph.AttractionTree(b, v)` | `AttractionTree` | the tree `v` belongs to: up `v`'s path to its end, then a reverse search down from that end. That tree and its neighbors only |
| `graph.AttractionBeaconTree(b)` | `AttractionTree` | the beacon's tree: a reverse search from `b`. That tree and its neighbors only, at most `O(E)` |
| `graph.AttractionForest(b)` | `AttractionForest` | one steepest step per vertex, `O(E)` |

They share one internal steepest step (see "Neighbor indexes"), and their results agree:
`AttractionTree(b, v)` equals `AttractionForest(b).BuildTree(v)` (so `AttractionBeaconTree(b)`
equals `BuildTree(b)`), and every path is the branch of its vertex's tree: the next vertices
from it up to the end. Property tests check all three.

Internally these are `Attraction.Path`, `Attraction.Tree`, `Attraction.BeaconTree` and
`Attraction.Forest`; the public names on the graph all carry the `Attraction` prefix (on a
graph, a bare `Path` or `Tree` could be read as a path between vertices or a spanning tree,
and the prefix also keeps the four queries together in the IDE).

**Results are read bottom-up**, the way they are computed: each vertex has a next vertex,
the one its steepest step moves to, and every path ends at an end. A path lists its
vertices in travel order; a tree and a forest record each vertex's next vertex and end
(MODEL.md §6). There are no node objects: a forest costs two integers per vertex.

Example (MODEL.md §6): beacon `0`; vertices `0 (0,0)`, `1 (2,0)`, `2 (4,1)`, `3 (−2,4)`,
`4 (2,4)`, `5 (−4,6)`, `6 (6,−4)`, `7 (8,−2)`; edges `{0,1} {1,2} {3,4} {5,3} {6,7}`.

```
 beacon 0          dead_point (0,4) on (3,4)      dead_vertex 6 (no_descent)
   0                 ✕                              6
   └─ 1              ├─ 3                           └─ 7
      └─ 2           │  └─ 5
                     └─ 4
```

### Ends

```csharp
public enum StuckReason { Tie, NoDescent }

public abstract record AttractionEnd;
public sealed record BeaconEnd(int Vertex) : AttractionEnd;                          // reaches the beacon
public sealed record DeadVertexEnd(int Vertex, StuckReason Reason) : AttractionEnd;  // stops at a vertex
public sealed record DeadPointEnd(Segment Segment, IReadOnlyList<decimal> Point) : AttractionEnd;   // stops inside a segment
```

- Ends are records: they compare by value, so two vertices are in the same tree exactly
  when their ends are equal. A dead point is identified by its segment (MODEL.md §6), so
  `DeadPointEnd` compares by its segment alone. In a directed graph, the two arcs of a
  segment share its dead point.
- They print readably: `BeaconEnd { Vertex = 0 }`, `DeadVertexEnd { Vertex = 6, Reason =
  NoDescent }`, `DeadPointEnd { Segment = {3, 4}, Point = [0, 4] }`.
- The hierarchy is closed: these three are the only kinds (the base constructor is not
  public).

### Results

```csharp
public abstract class AttractionResult { public int Beacon { get; } }

public sealed class AttractionPath : AttractionResult
{
    public IReadOnlyList<int> Vertices { get; }   // travel order: the start first, the last vertex reached last
    public AttractionEnd End { get; }             // after the last vertex
}

public sealed class AttractionTree : AttractionResult
{
    public AttractionEnd End { get; }
    public IReadOnlyList<int> Vertices { get; }   // ascending
    public IReadOnlyList<int> Nexts { get; }      // Nexts[i]: the next vertex of Vertices[i], or -1 where its path ends
    public int Next(int vertex);                  // by id: a binary search, O(log k)
    public bool Contains(int vertex);             // a binary search, O(log k)
}

public sealed class AttractionForest : AttractionResult
{
    public IReadOnlyList<AttractionEnd> Ends { get; }   // one per tree: the beacon's first, then by their tree's smallest vertex
    public IReadOnlyList<int> Nexts { get; }            // by vertex id
    public AttractionEnd EndOf(int vertex);             // O(1)
    public AttractionTree BuildTree(int vertex);        // a new tree on each call, O(V)
}
```

- **Next vertex.** A vertex's next vertex is `-1` where its path ends: at the end's vertex
  (the beacon, a dead vertex), or into the dead point (the one or two endpoints that slide
  in).
- **`Nexts` by position or by id.** A tree indexes `Nexts` by position in its `Vertices`; a
  forest covers every vertex, so its positions are the vertex ids.
- **The forest stores no trees.** `BuildTree(v)` scans the forest's arrays and builds a new
  tree each call; keep it if you need it again.

```csharp
g.AttractionPath(0, 5)    // Vertices [5, 3], End DeadPointEnd { Segment = {3, 4}, Point = [0, 4] }
g.AttractionPath(0, 2)    // Vertices [2, 1, 0], End BeaconEnd { Vertex = 0 }
g.AttractionPath(0, 7)    // Vertices [7, 6], End DeadVertexEnd { Vertex = 6, Reason = NoDescent }
g.AttractionPath(0, 0)    // Vertices [0], End BeaconEnd { Vertex = 0 }

var t = g.AttractionTree(0, 5);   // the tree vertex 5 belongs to
t.End                             // DeadPointEnd { Segment = {3, 4}, Point = [0, 4] }
t.Vertices                        // [3, 4, 5]
t.Nexts                           // [-1, -1, 3]: 3 and 4 slide into the dead point, 5 moves to 3
t.Next(5)                         // 3
t.Contains(0)                     // false

var f = g.AttractionForest(0);
f.Ends                            // BeaconEnd(0), DeadPointEnd({3, 4}), DeadVertexEnd(6, NoDescent)
f.Nexts                           // [-1, 0, 1, -1, -1, 3, -1, 6]
f.EndOf(5)                        // DeadPointEnd { Segment = {3, 4}, Point = [0, 4] }
f.EndOf(2) is BeaconEnd           // true: 2 is attracted

var attracted = g.AttractionBeaconTree(0).Vertices;   // [0, 1, 2]: the attracted set A_V(0)
```

**Top-down.** To walk a tree from its end outward, group its vertices by their next vertex.
The vertices directly under the end are the group `-1`:

```csharp
var children = t.Vertices.Zip(t.Nexts).ToLookup(p => p.Second, p => p.First);
children[-1]   // [3, 4]: directly under the dead point
children[3]    // [5]
children[5]    // []: a leaf (a lookup returns an empty group, it does not throw)
```

All of a forest's trees at once: `Enumerable.Range(0, f.Nexts.Count).GroupBy(f.EndOf)`.

### Internals

- The steepest step is written once for `Int128` and `BigInteger`; each query picks the
  arithmetic once (MODEL.md §8.2). P3's `n` is the `uv·ub` already computed by P1.
- **Path:** the vertices of the motion, in the order they are visited, then the end.
- **Tree:** a reverse search records each vertex it finds with its next vertex; the pairs
  are sorted by vertex at the end (`Array.Sort(vertices, nexts)`). It reads in-neighbors,
  the vertices that could step into a vertex (its neighbors, in an undirected graph),
  while a step reads out-neighbors.
- **Forest:** every vertex's step (in parallel when asked), then one sequential pass gives
  each vertex its end: it follows the next vertices to a vertex whose end is known, or to
  where the path ends, and gives every vertex it passed that end. Going up the ids, the first
  vertex met in a tree is its smallest, so the ends get their order for free. The forest
  keeps two integer arrays (next vertex, end index) and its ends: about 8 bytes per vertex.
- Each query records the graph's version and throws `InvalidOperationException` if the
  graph changed while it ran.
- An internal reference mode forces `BigInteger`, for the property tests.

## Components

```csharp
ComponentTable components = graph.Components();
int count = components.ComponentCount;                     // 3, numbered 0, 1 and 2
int c = components.ComponentNumber(11);                    // 2: the number of 11's component
ReadOnlyMemory<int> vertices = components.ComponentVertices(c);   // [10, 11, 12], ascending
bool together = components.ComponentNumber(3) == components.ComponentNumber(8);   // true
```

(The conformance case `components-mixed`: the playground graph, an isolated vertex and a
three-vertex path.) The components of MODEL.md §6, weakly connected in a directed graph,
numbered from 0 in the order of their smallest vertex; `Components()` is on
`IAttractionGraph`, so all four classes have it.

- **A frozen copy** returns the table it keeps (`ToFrozen`, "Identity" above), in `O(1)`. Each
  read is `O(1)`, and `ComponentVertices(c)` is a view of the table's array, so reading copies
  nothing; a caller that needs its own array copies the view (`.ToArray()`).
- **A mutable graph** builds a new table on each call, `O(V + E)`. Later changes to the graph
  leave it as it was: it describes the graph when it was built.
- **The connected test** is `ComponentCount == 1`; the empty graph has no components.
- **Unknown arguments:** `ComponentNumber(v)` of no vertex, and `ComponentVertices(c)` of no
  component, throw `ArgumentOutOfRangeException`.
- **`ComponentTable`** is public, its constructor and its reached-by-all members internal:
  those are the kernel's candidates ("Identity" above), not a property of the components.

## Kernel

```csharp
IReadOnlyList<int> k = graph.Kernel();          // [5, 8]: the vertex kernel, ascending; [] if the graph is disconnected,
                                                // or is directed with two or more sink parts (MODEL.md §6, result 5)
bool inside = graph.IsInKernel(5);              // true

IReadOnlyList<int> c = graph.ComponentKernel(11);   // the vertex kernel of the component containing vertex 11
bool inC = graph.IsInComponentKernel(11);           // is 11 in the kernel of its own component?
```

(The playground graph; MODEL.md §6.) A component kernel treats the component as a graph of
its own: attraction never leaves a component. For a connected graph, `ComponentKernel(v)`
equals `Kernel()` for every `v`.

All four use the early-exit test of MODEL.md §6, result 3: `b` is in the kernel when every
other vertex (of the graph, or of its component) has a steepest step that reaches its
neighbor, and the test stops at the first vertex that does not. No tree is built.

- `Kernel()` first checks connectivity (by a graph search, `O(V + E)`, or from a frozen
  copy's kept components; a disconnected graph has an empty kernel; weak components in a
  directed graph). A directed graph then keeps only its sink part as candidates, found by
  three graph searches (MODEL.md §9), or read on a frozen copy. The candidates are tested in
  the move-to-front order of MODEL.md §9.
- `ComponentKernel(v)` finds `v`'s component by a graph search (a frozen copy reads it,
  `O(|C|)`, and in a directed graph the vertices reached by all of it, its candidates), then
  runs the same algorithm on it; its cost follows the component.
- `IsInKernel(b)` and `IsInComponentKernel(b)` try the vertices fewest out-neighbors first,
  with no connectivity check (a disconnected graph fails the test on its own). On a frozen
  copy they return false at once when `b` cannot be in the kernel: `IsInKernel(b)` when the
  graph has two or more components, and both, in a directed graph, when `b` is not reached
  by all of its component (a binary search of their run).
- The attracted set is `graph.AttractionBeaconTree(b).Vertices`, and its size `.Vertices.Count`.

A directed example, the street of MODEL.md §6, result 5:

```csharp
var d = new DirectedGeometricGraph(2, 0);
d.AddVertex(0, 0); d.AddVertex(4, 0); d.AddVertex(8, 0);
d.AddArc(0, 1); d.AddArc(1, 2); d.AddArc(2, 1);

d.Kernel()                          // [1, 2]: the sink part {1, 2}, and both attract every vertex
d.AttractionBeaconTree(0).Vertices  // [0]: from 1 the only arc leads to 2, away from 0
d.ToUndirected().Kernel()           // [0, 1, 2]: the path 0–1–2
```

Internals (folder `Kernel/`, namespace `BeaconAttraction`): `Kernels`, with one algorithm over a
set of vertices (the whole graph or one component), which on a frozen copy reads the
components it keeps, and as candidates the vertices reached by all of each (`ComponentTable`,
"Identity" above), and searches none;
`WitnessOrder`, the move-to-front list,
linked over vertex ids so a move costs `O(1)`; the initial order is a sort by out-degree
(`VerticesByOutDegree`). A frozen copy sorts its vertices by out-degree once, in
`ToFrozen`, whatever its index, and keeps them (an `int[V]`): the order depends only on the
graph. `Kernel()`, `IsInKernel(b)`, and the component queries of a connected graph read
it. The mutable graph, whose out-degrees change with every link, sorts on each call, and so does a component smaller than the graph
(sorting it costs its own size; filtering the kept order would cost `O(V)`). With
precomputed steps the sort was 68–88% of `IsInKernel` (`docs/research/precomputed-index.md`).
A search is created for one beacon, so `Kernel()` creates one per candidate (a few small
arrays, next to the candidate's `O(V)` steps).

## Cover

```csharp
var cover = graph.MinimumCover();  // a minimum cover (MODEL.md §6, "Cover")
cover.Beacons                      // [0, 1, 2, 3, 4, 5]: ascending; together they attract every vertex
cover.LowerBound                   // 6: no cover has fewer beacons
cover.IsOptimal                    // true: Beacons.Count == LowerBound

var quick = graph.MinimumCover(TimeSpan.FromSeconds(10));   // the best cover found in about 10 s
quick.IsOptimal                                             // false when the search stopped before proving it

var greedy = graph.GreedyCover();  // a greedy cover, for large graphs (MODEL.md §9)
greedy.Beacons                     // [0, 1, 2, 3, 4, 5]: the rim here too
greedy.LowerBound                  // 2: no single beacon covers the wheel
```

(The cut wheel of MODEL.md §6, result 9, with six spokes: the rim is a minimum cover.)

```csharp
public sealed class Cover
{
    public IReadOnlyList<int> Beacons { get; }   // ascending
    public int LowerBound { get; }               // proven: no cover has fewer beacons
    public bool IsOptimal { get; }               // Beacons.Count == LowerBound
}

Cover MinimumCover(TimeSpan? timeLimit = null, ParallelOptions? parallel = null);   // on IAttractionGraph
Cover GreedyCover(TimeSpan? timeLimit = null, ParallelOptions? parallel = null);    // on IAttractionGraph
```

Both methods return a `Cover`; the method's name says how it was found.

- **`MinimumCover`: exact, for small graphs.** A minimum cover is NP-hard to find (MODEL.md
  §6). Each component with a kernel vertex is covered by its smallest one, found by the
  early-exit test. Any other component of `n` vertices costs `n` beacon trees (quadratic,
  like the kernel) and `2·n²` bits for the attracted sets and their attractors (100 MB at
  20,000 vertices), then the reductions and the search of MODEL.md §9, which is exponential
  in the worst case.
- **The time limit** of `MinimumCover` stops the search once that much time has passed
  since the call began, and the call returns the best cover found with the lower bound
  proven so far. The kernel tests, the attracted sets and the reductions always run in
  full, so a call can take longer than the limit. `TimeSpan.Zero` skips the search: each
  part keeps its greedy cover, pruned and swapped, a quick cover with a proven gap. Without a limit, the call
  returns a minimum cover, however long it takes. A negative limit throws
  `ArgumentOutOfRangeException`.
- **`GreedyCover`: a greedy, for large graphs** (MODEL.md §9). Each component takes one of
  three routes:
  - **At most 256 vertices:** `MinimumCover`'s exact cover, kernel test first. At that size
    a tree per vertex costs at most 65,536 tree vertices and the sets 16 KB.
  - **Larger, with a kernel vertex:** its smallest one, found by the same early-exit test.
  - **Larger, without one:** the greedy below.

  The greedy works over a pool of beacon trees, computed as it goes. Each
  round adds the trees of the uncovered vertex with the fewest out-neighbors, of its
  out-neighbors and of 16 vertices drawn at random, then takes the pool's beacon that
  attracts the most uncovered vertices. Then the redundant beacons go, and two or more
  beacons are swapped for one tree of the pool while one can be.
  - **Cost:** the trees computed, about 13 to 150 times `n` tree vertices on the families
    measured ([`research/cover-heuristics.md`](research/cover-heuristics.md)), so roughly
    linear. On the benchmark scenarios, on eight threads: 10 to 133 ms where one beacon
    covers the graph, up to a million vertices, found by the kernel test, and 18 to 26 s on
    the random graphs of a million vertices ([`PERFORMANCE.md`](PERFORMANCE.md), "C#", "Covers").
  - **Memory:** the pool's trees, 4 bytes per tree vertex, kept to the end for the swaps.
  - **Quality:** within 1.0 to 1.4 times the minimum on most families of 2,000 vertices; on
    triangulations and grids, one beacon, which is minimum.
  - **Lower bound:** a small component's is its search's, as in `MinimumCover`; a large one
    with a kernel vertex has one. For any other, two, or its vertices that no arc leaves,
    which only themselves attract, if more. So a large component's cover is proven minimum
    when it has one or two beacons, and rarely otherwise.
  - **The time limit** works as `MinimumCover`'s, for the small components' searches only;
    the greedy on the large ones always runs in full.
- **Cancellation** throws `OperationCanceledException`, as everywhere ("Parallel
  execution"). The token is checked at each beacon tree, at each pass of the reductions and
  at each node of the search; in the greedy, at each round and each swap tried. The time
  limit and the token are different requests: the limit asks for the best cover so far, the
  token for nothing.
- **The same cover** every time: sequential or parallel, mutable or frozen, steps computed
  or precomputed, undirected or as a directed copy (for `MinimumCover`, without a time
  limit). Which minimum cover a small component gets is not part of the spec: conformance
  checks only the covers' sizes and lower bounds.
- **Disconnected graphs** get a cover of every component; `Kernel()` is empty for them.

Internals (folder `Cover/`, namespace `BeaconAttraction`):

- `Covers` holds the two entry points the graphs call, `MinimumCover` and `GreedyCover`,
  which forward to `MinimumCovers` and `GreedyCovers`.
- `MinimumCovers` runs the exact algorithm (MODEL.md §9): it finds the components, takes a
  kernel vertex where there is one (`Kernels.SmallestKernelVertex`), computes the attracted
  sets otherwise, and puts the parts' covers together, with the lower bounds added up.
- `SetCover` is a set cover in its own terms: sets and elements numbered `0` to `n − 1`,
  the elements of each set (`Covered`), the sets of each element (`CoveredBy`), the
  candidate sets left and the elements still to cover. It applies the reductions, then
  splits what is left into parts. It knows nothing of beacons or geometry: for a component,
  `MinimumCovers` makes set `i` the attracted set of vertex `component[i]`, and element `i` that
  vertex.
- `CoverSearch` is the branch and bound of one part: the greedy start, pruned and swapped by
  `CoverCleanup`, the branching on the element covered by the fewest sets, and the two lower
  bounds (volume and packing).
- `BitSet` is a set of the numbers `0` to `n − 1` as bits in 64-bit words, so an
  intersection or a count costs `n / 64` word operations. Every set in `SetCover` and
  `CoverSearch` is one: the elements of a set, or the sets of an element.
- `GreedyCovers` runs the greedy algorithm (MODEL.md §9): it finds the components and gives
  each one to a `GreedySetCover`, with the seeds (the vertices by out-degree), the beacons
  known to attract a vertex (itself and its out-neighbors) and a way to compute attracted
  sets: one beacon tree each, a round's trees in parallel. It adds the lower bound.
- `GreedySetCover` is the greedy in set-cover terms, and knows nothing of beacons either. Its
  pool maps each set computed so far to its elements, as an array (a pool set is usually
  small next to `n`, so a `BitSet` per set would cost too much). Gains are lazy: a priority
  queue holds each set's gain when last counted, and the first set whose gain, counted
  again, has not changed is the best, since gains only shrink. `CoverCleanup` then prunes and
  swaps the cover.
- `CoverCleanup` is the prune and the swaps of a set cover, for the greedy cover and for the
  search's starting cover. It keeps, for each element, the sets of the cover that cover it,
  and for each set of the cover, how many elements it covers alone. A set is redundant when
  it covers none alone, and a set of the pool can only replace the sets whose elements
  covered alone it holds. So most sets of the pool are ruled out by reading those counts,
  without touching the cover: on sparse graphs of 32,000 to 128,000 vertices, that took the
  swaps from 0.6 to 2.2 s down to 13 to 170 ms, with the same covers.
- `SplitMix64` is the specified generator of the random draws.

Example of the search, on made-up attracted sets of six vertices (a unit test,
`CoverTests.Search_BeatsTheGreedyCover`):

| `b` | 0 | 1 | 2 | 3 | 4 | 5 |
|---|---|---|---|---|---|---|
| `A_V(b)` | {0, 4} | {1, 2} | {0, 2, 3} | {2, 3, 4, 5} | {1, 4, 5} | {1, 3, 5} |

No reduction applies. Greedy takes 3 (four vertices), then 0 and 1: three beacons. The lower
bound is 2: the volume is ⌈6 / 4⌉ = 2, and vertices 0 and 1 share no attractor. The search
branches on vertex 0, whose attractors are 0 and 2, and tries 2 first, since it attracts more.
Then vertex 1 is left with attractors 1, 4 and 5; beacon 4 covers everything left, so `{2, 4}`
is a cover of two beacons. That meets the lower bound, so the search stops: the branch of
beacon 0 is never opened.

Example of the greedy, on made-up attracted sets of seven vertices, each vertex known to
attract only itself, the seeds in id order (a unit test,
`GreedyCoverTests.GreedySetCover_GrowsItsPool_ThenPrunesAndSwaps`):

| `b` | 0 | 1 | 2 | 3 | 4 | 5 | 6 |
|---|---|---|---|---|---|---|---|
| `A_V(b)` | {0, 3} | {1, 4} | {2} | {0, 2, 3} | {4, 5} | {1, 5} | {1, 6} |

1. Round 1, seed 0: the draws bring every beacon but 3 into the pool. Beacons 0, 1, 4, 5 and
   6 each attract two uncovered vertices, so 0 wins the tie.
2. Round 2, seed 1: the draws bring in 3, which now attracts only one uncovered vertex, 2.
   Beacon 1 wins, against 4, 5 and 6.
3. Rounds 3 to 5 take 2, 4 and 6, one vertex each. The greedy chose 0, 1, 2, 4 and 6.
4. Prune, from the last chosen: 6, 4 and 2 each attract a vertex no other does, but 1 goes,
   since 6 attracts vertex 1 and 4 attracts vertex 4.
5. Swaps: adding 1 makes no beacon redundant. Adding 3 makes both 0 and 2 redundant, so 3
   replaces them. The cover `{3, 4, 6}` is minimum: only 6 attracts vertex 6, and no other
   beacon attracts 0, 2, 3, 4 and 5 together.

## Precomputed steps

```csharp
var frozen = graph.ToFrozen(NeighborIndexKind.Precomputed, new ParallelOptions());   // V² steps, in parallel
var kernel = frozen.Kernel();                                                         // every step is a lookup
```

`NeighborIndexKind.Precomputed` makes the frozen copy compute the steepest step of every
vertex toward every beacon once, when it is built, and keep them (MODEL.md §7). Every
query then looks its steps up instead of computing them. The results are the same: the
steps are computed by the index `Automatic` chooses (by dimension, "Neighbor indexes"
below), which is also the default.

- **Memory:** 4 bytes per vertex and beacon, `4·V²` bytes, for as long as the copy lives:
  4 MB for 1,000 vertices, 400 MB for 10,000, 3.6 GB for 30,000.
- **Building:** `V²` steps, one beacon at a time, in parallel when `parallel` is given and
  cancellable through its token.
- **When it pays:** when many queries share steps, such as the kernel queries or the trees
  of many beacons. A single query is cheaper on the `Automatic` copy, which computes only
  the steps it needs.
- **Measured** (`docs/research/precomputed-index.md`; Apple M1 Pro, graphs of 1,728 to 8,100
  vertices): building the table takes 35–270 ms on 8 threads at about 2,000 vertices and
  0.6–5.8 s at about 8,000, about what one kernel query of the `Automatic` copy costs. Then
  kernels are 26–282 times faster, forests 9–90 times (sequentially), `IsInKernel` 22–257
  times and beacon trees 3–9 times, except where every candidate fails at the first
  witness, whose kernel queries cost the same on both copies.
- **Its search reads stored steps,** so the algorithms do not keep steps as they do with
  computed ones: the tree's sequential phase looks them up again instead of caching them in
  a dictionary, 1.4–1.9 times faster, and its parallel phase needs no claims.

## Neighbor indexes (internal)

The steepest step (MODEL.md §4, §5) is the only place where attraction reads the geometry.
It sits behind a neighbor index (MODEL.md §7). Namespace `BeaconAttraction.Indexes`. An
index searches a vertex's out-neighbors (its neighbors, in an undirected graph): the frozen
copy's out-array, or the mutable graph's out-lists. Every index is a pair of classes,
split where the threads split:

| Type | Lifetime | Holds |
|---|---|---|
| `NeighborIndex` (abstract) | one per graph: built once, immutable, shared by every query and thread | the graph, the index's data, if any, and its parallel thresholds |
| `NeighborSearch<T>` (abstract) | one per beacon and thread; not thread-safe | the beacon; `Steepest(u)`, the one method the algorithms call |
| `GeometricSearch<T>` (abstract) | a `NeighborSearch<T>` that computes each step from the coordinates | `ub`, the steepest neighbor so far, scratch vectors of type `T` (`Int128` or `BigInteger`) |
| `Step` | a value: `Kind` and `Next` | the boundary between the geometry and the results |

```csharp
var search = graph.NeighborIndex.CreateSearch<Int128>(beacon);   // once per beacon and thread
Step step = search.Steepest(u);              // AtBeacon, Moves, DeadPoint, Tie or NoDescent
```

What `GeometricSearch<T>` writes once, and what each search writes:

- `Steepest(u)`, written once: the beacon check, `ub`, the search's walk, then the
  outcome: no descent, a tie, or P3 on the steepest edge (reach the neighbor or stop at a
  dead point).
- `FindSteepest(u)`, written by each search: the walk. It calls `Consider(v)` on every
  neighbor that can be the steepest. The linear search considers them all; the circular
  search binary-searches `ub` in angular order and considers the two neighbors around it.
- `Consider(v)`, written once: P1, then P2 against the steepest so far, with ties. The
  calls can come in any order, and a neighbor can be considered twice. It returns whether
  `v` is now the steepest so far, for walks that steer by it.
- Tools for a walk: `Direction(u, v, into)` (writes `uv`), `UB` and `Graph`, and, read-only,
  the steepest neighbor's numbers: `HasSteepest`, `SteepestDot` (`uv·ub`) and
  `SteepestSquaredLength` (`|uv|²`). The k-d search's half-space test needs them.

**Each direction is measured once.** `Consider` computes, for `uv`, the two numbers P2
needs (MODEL.md §5): `uv·ub` (also P1, and P3's `n`) and `|uv × ub|` in 2D or `|uv|²`
otherwise. P2 then compares numbers (`Predicates.P2Tangent(dotQ, crossQ, dotR, crossR)`,
`Predicates.P2Cosine(dotQ, squaredLengthQ, dotR, squaredLengthR)`, for the moves `pq` and
`pr`), and P3 uses the numbers kept for the steepest neighbor. In 2D, `|uv|²` is computed
only when a neighbor becomes the steepest so far.

Example (MODEL.md §7: `u = (0, 0)`, `b = (4, 3)`, so `ub = (4, 3)` and each `uv` is the
neighbor's own coordinates), counting multiplications. The linear search, neighbors in
insertion order:

| Neighbor | What `Consider` computes | Multiplications |
|---|---|---|
| `(3, 0)` | `uv·ub = 12`, `\|uv × ub\| = 9`; the first, so the steepest: `\|uv\|² = 9` | 6 |
| `(0, 2)` | `uv·ub = 6`, `\|uv × ub\| = 8`; P2: `8·12 = 96 > 9·6 = 54`, less steep | 6 |
| `(−2, 1)` | `uv·ub = −5`: fails P1 | 2 |
| `(2, 2)` | `uv·ub = 14`, `\|uv × ub\| = 2`; P2: `2·12 = 24 < 9·14 = 126`, steeper: `\|uv\|² = 8` | 8 |
| P3 | `n = 14 ≥ m = 8`: it reaches `(2, 2)` | 0 |

Total 22. The circular search on the frozen copy (neighbors sorted: `(3, 0)`, `(2, 2)`,
`(0, 2)`, `(−2, 1)`) probes `(0, 2)`, `(2, 2)` and `(3, 0)` (one cross product each, 6),
then considers `(2, 2)` and `(3, 0)` (6 each): 18. The linear search grows with the
degree (about 6 per neighbor), the circular one with its logarithm (2 per probe, plus 12).

Rules:

- One search per thread: a parallel loop creates it in its per-thread initializer.
- `FindSteepest` must not call `Steepest`, and only `FindSteepest` calls `Consider`.
  Debug builds assert both.
- Each search allocates its scratch once, in its constructor, so a step allocates nothing.

| Index | Search | Used by | Cost per step |
|---|---|---|---|
| `LinearIndex` | `LinearSearch<T>` | the mutable graph; the frozen copy in 1D | `O(deg u)` |
| `CircularIndex` | `CircularSearch<T>` | the frozen copy in 2D | `O(log deg u)` |
| `KDTreeIndex` | `KDTreeSearch<T>` | the frozen copy from 3D on | about `O(log deg u)`, `O(deg u)` at worst |
| `PrecomputedIndex` | `PrecomputedSearch<T>` | the frozen copy with `NeighborIndexKind.Precomputed` | `O(1)`: a lookup |

`ToFrozen()` picks the index by dimension. Both indexes search the frozen copy's own
neighbor array, so their `Build(graph, neighbors, start, ...)` reorders each vertex's run
once, in the arithmetic of the queries (MODEL.md §8.2):

- `CircularIndex.Build` sorts every run in angular order, so a frozen 2D graph's
  `Neighbors(u)` (`OutNeighbors(u)`, when directed) is always in that order. The circular index has no other data.
- `KDTreeIndex.Build` arranges the run of each vertex it searches as that vertex's cone k-d
  tree (MODEL.md §7): grouped by face, then each face sorted part by part, so every part of
  the tree is a range of the run, with its cut's neighbor in the middle. The tree needs no
  nodes. The index holds only where each face starts: `2d + 1` integers per vertex. The
  runs of scanned vertices keep the source's order.
- `KDTreeSearch<T>.FindSteepest` searches `ub`'s face first, then each other face unless
  the half-space test rules out one of the face's bounding half-spaces. Within a face, at
  each cut it considers the cut's neighbor, goes first to the side that holds `ub`, and
  searches the other side unless the half-space test rules it out. The recursion is as deep
  as the tree, about `log₂(deg u)`.

**Scanning small vertices.** The index is per graph, but each search first looks at the
out-degree: a vertex with at most the index's `ScanOutDegree` out-neighbors is scanned
like the linear scan, and only larger ones are searched. The answer is the same either way
(MODEL.md §7).

| Index | `ScanOutDegree` | Leaf size |
|---|---|---|
| `CircularIndex` (2D) | 4 (`CircularIndex.DefaultScanOutDegree`) | — |
| `KDTreeIndex` (dimension `d ≥ 3`) | `d·(d + 1)`: 12, 20, 30, 42 in 3D–6D (`KDTreeIndex.DefaultScanOutDegree(d)`) | 4 in 3D, 8 above (`KDTreeIndex.DefaultLeafSize(d)`) |

The values come from `NeighborSearchBenchmarks<T>` (`dotnet/benchmarks`): one step from a
vertex of a given degree, toward 256 beacons in random directions, in `Int128` and in
`BigInteger`. The `BigInteger` graphs have the same directions, with coordinates just past
the `Int128` bound (MODEL.md §8.2): differences of about 2^34 in 2D and 2^22 from 3D, the
smallest graphs that need it. The index and the linear scan see the same graph, and the index
is forced to search (scan out-degree 0). Measured on an Apple M1 Pro (.NET 10, Arm64) on
2026-11-24, after commit `90a4619`; the standard deviation was about 0.4% of the mean. Time
of the index divided by the linear scan's, in `Int128` / `BigInteger` (below 1, the index is
faster):

| Degree | 2D circular |
|---|---|
| 2 | 1.37 / 1.14 |
| 3 | 1.23 / 0.94 |
| 4 | 1.16 / 0.85 |
| 5 | 1.00 / 0.72 |
| 6 | 0.83 / 0.56 |
| 8 | 0.72 / 0.48 |
| 12 | 0.57 / 0.36 |
| 16 | 0.45 / 0.28 |
| 32 | 0.29 / 0.16 |

| Degree | 3D (leaves of 4) | 4D (8) | 5D (8) | 6D (8) |
|---|---|---|---|---|
| 8 | 1.09 / 1.09 | | | |
| 10 | 0.99 / 0.99 | | | |
| 12 | 0.91 / 0.91 | | | |
| 14 | 0.81 / 0.79 | | | |
| 16 | 0.73 / 0.73 | 0.99 / 0.93 | | |
| 20 | | 0.93 / 0.88 | | |
| 24 | 0.59 / 0.59 | 0.83 / 0.81 | 1.10 / 0.98 | |
| 28 | | 0.76 / 0.75 | | |
| 32 | | 0.71 / 0.69 | 0.95 / 0.88 | |
| 40 | | 0.63 / 0.62 | 0.83 / 0.79 | 1.06 / 0.98 |
| 48 | | | 0.74 / 0.73 | 0.94 / 0.90 |
| 56 | | | 0.68 / 0.66 | 0.89 / 0.86 |
| 64 | | | 0.69 / 0.62 | 0.84 / 0.81 |
| 80 | | | | 0.74 / 0.74 |
| 96 | | | | 0.69 / 0.68 |

In `Int128` the crossovers are about 5 neighbors in 2D, then about 10, 16, 29 and 44 from 3D
to 6D. `d·(d + 1)` was chosen when they were about 12, 22, 35 and 52, before commit
`90a4619` made the half-space test cheaper; it followed them within about 5% of the best
choice at every degree measured, where `2^d` (8, 16, 32, 64) would have searched too early
in 3D and 4D and scanned too long in 6D. It now scans a little long in 3D and 4D: at 12
neighbors in 3D the tree is 9% faster, and at 20 in 4D 7%. It is kept (2026-11-24): only
vertices with 11–12 neighbors in 3D or 17–20 in 4D would gain, and the formula is simpler
than a table. Above 6D it is an extrapolation.

In `BigInteger` a step costs 3 to 5 times as much, the scan's and the index's alike, so from
3D on the crossovers stay where they are, or move a little lower: below the smallest degrees
measured in 4D to 6D. In 2D the circular index slows down less than the scan (3 times
against 5), so it wins from 3 neighbors. One threshold serves both arithmetics: it never
searches too early in `BigInteger`, and scans at most a little long (17% at a 2D vertex of 4
neighbors, 14% at a 4D vertex of 20).

Leaves of 4 are up to 5% faster than leaves of 8 in 3D. In 4D the two are within 2% near
the crossover, but leaves of 4 are 7–11% faster at 256 and 1,024 neighbors; 4D keeps leaves
of 8, since only vertices with hundreds of neighbors would gain. From 5D on they are within
about 2%, and in 6D leaves of 8 are 2–4% faster. Leaves of 2 were slower everywhere (an
earlier run).

The thresholds lean safe: in the benchmark the hub's neighbors lie next to each other in
memory, which favors the scan; in real graphs they are scattered. To measure again (about
20 minutes, both arithmetics):

```
dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- --filter '*NeighborSearch*' --job Short --inProcess
```

Property tests compare both indexes, step by step, with the mutable graph's linear search.
They use scan out-degrees of 0 to 3 and leaves of 1 to 8, so small graphs still exercise the
binary search and deep trees.

**The precomputed index** is built from the index `Automatic` chooses: one row per beacon,
an `int[V]` filled by one search toward that beacon, so its steps are exactly that index's.
A step takes 4 bytes: the next vertex (`≥ 0`) for a move; `−1` at the beacon, `−2` a tie,
`−3` no descent; `−4 − next` for a dead point on the segment toward `next`. Its search reads the
beacon's row: `Steepest(u)` decodes `row[u]`. It never walks, so it is a `NeighborSearch<T>`
but not a `GeometricSearch<T>`, and it ignores `T`: the arithmetic was paid when the rows
were built. One array per row keeps each array far below .NET's limit (about `2³¹`
entries, which a single `V²` array would pass from 46,341 vertices) and lets the rows be
built in parallel.

A new index that computes steps (for example, a grid) is another pair: a `NeighborIndex`
with the shared data and `CreateSearch`, and a `GeometricSearch<T>` with `FindSteepest` and
any per-thread scratch of its own. `Steepest`, `Consider` and the algorithms do not change.

## Parallel execution

```csharp
var forest = graph.AttractionForest(0);                                       // sequential (default)
var forest = graph.AttractionForest(0, new ParallelOptions());                // parallel, all cores
var frozen = graph.ToFrozen(new ParallelOptions { MaxDegreeOfParallelism = 4 });
```

- `ToFrozen`, `AttractionTree`, `AttractionBeaconTree`, `AttractionForest`, `Kernel`,
  `IsInKernel`, `ComponentKernel`, `IsInComponentKernel`, `MinimumCover` and `GreedyCover`
  take an optional last parameter `ParallelOptions? parallel = null`, the standard .NET
  options; `MaxDegreeOfParallelism` limits the threads. `AttractionPath` has no parallel
  form: each step needs the previous one.
- **Sequential by default.** Parallel runs only when asked, and only when the work is large
  enough to gain from it: a loop over fewer than 256 items stays sequential
  (`ParallelLoop.MinParallelCount`). Loops whose items are heavier pass a smaller minimum: the
  kernel loops go parallel from 64 candidates. The values are measured
  (`docs/research/parallel-benchmarks.md`): a parallel loop costs about 5–8 µs to start.
- **The thresholds belong to the index** (`ParallelThresholds`), since the work of a loop
  depends on what a step costs: about 150 ns when computed in 2D, a few nanoseconds when
  precomputed. The values above are those of the indexes that compute steps. With
  precomputed steps (`docs/research/precomputed-index.md`), the forest's steps and
  `IsInKernel`'s witnesses never go parallel, the kernel's candidates go parallel from 64,
  and the tree hands off at 256.
- **Same results as sequential**, always (same trees, same order). Property tests check it.
- **Cancellation** goes through the options' `CancellationToken`. Every loop of the work
  (the steepest steps, or `ToFrozen`'s index build) checks it at each item, whether the
  loop runs in parallel or, being short, sequentially, so a cancelled call throws
  `OperationCanceledException` soon after. Only the short sequential parts between those
  loops (finding a component, sorting: at most `O(V + E)`) do not check it. For a run that
  can be cancelled but uses one thread at a time, pass `MaxDegreeOfParallelism = 1`.
  `null` runs sequentially and cannot be cancelled.
- **Mutable graph:** a parallel call (like any call) must not run while the graph is
  modified. A version counter detects it and the call throws `InvalidOperationException`.
  The frozen copy has no such restriction.
- **The garbage collector does not matter.** Results are arrays (no object per vertex), so a
  forest or a tree causes no collections, and the server collector changes nothing
  (`docs/research/parallel-benchmarks.md`, section 8).

### In the background

The library has no async methods. Every method computes and none does I/O, so an async
form could only wrap the same work in `Task.Run`: no faster, no thread freed, and every
method twice. For compute-bound methods, .NET's guidance is to expose them synchronously
and let the caller choose. To keep a UI responsive, a caller runs a long query on the
thread pool, on a frozen copy (the mutable graph must not change during a query), and
cancels it through the options:

```csharp
var frozen = graph.ToFrozen();   // immutable: safe to query from any thread
var options = new ParallelOptions { CancellationToken = token };
var kernel = await Task.Run(() => frozen.Kernel(options), token);
```

The kernel queries and `MinimumCover` are the ones worth this: they are quadratic in the
number of vertices (MODEL.md §9), and `MinimumCover` can search for longer. `GreedyCover`
computes many trees, so on large graphs it takes seconds. The others are near-linear in the
size of the graph.

### Strategies

How each method runs in parallel (internal; thresholds tuned by benchmarks):

| Method | Strategy |
|---|---|
| `AttractionForest` | Phase 1 in parallel: the steepest step of every vertex, each writing only its own entry. Phase 2 sequential: grouping into trees, `O(V)` array work. |
| `AttractionBeaconTree`, `AttractionTree` | Reverse search level by level (a level is the tree vertices at one depth). Sequential while the levels are narrow, with the computed steps in a `Dictionary` (stored steps are looked up again instead), so small and medium trees never go parallel and cost only their own size. At the first level of at least 256 vertices it hands off, once, to arrays of the graph's size (the steps and next vertices found so far are copied in). Each level then takes one parallel pass: each vertex claims the steps of its in-neighbors that no thread has claimed yet (read first, then an atomic `CompareExchange`, so each step has one writer) and computes them, one search per thread. A claimed vertex whose step moves into the current level joins the next one, added by the thread that claimed it; a vertex claimed in an earlier level is added by the thread of the vertex it moves to. Claims record their level, so each thread knows which case it is in, and each vertex joins exactly once. The next level is collected in per-thread buffers, and the tree is read off the array of next vertices in vertex order, so it needs no sort. Nothing needs a lock. With a `PrecomputedIndex` the steps are stored, so the tree keeps none: the sequential phase looks each step up again, and the parallel pass claims nothing. Each vertex of the level reads its in-neighbors' steps and adds those that move to it; a vertex has one next vertex, so only one thread adds it, with no atomics. Measured against a shared `ConcurrentDictionary` (slower than sequential on 2D trees), a shared work pool (slower still) and two passes per level with a final sort; `docs/research/parallel-benchmarks.md`, sections 3 and 9. |
| `Kernel`, `ComponentKernel` | Candidates in parallel (from 64 candidates), handed out by `Parallel.For`. Each worker thread has its own move-to-front list (no sharing; two arrays of the graph's size per thread). Each candidate writes only its own entry; the kernel is sorted at the end. |
| `IsInKernel(b)`, `IsInComponentKernel(b)` | The first 128 witnesses sequentially, fewest out-neighbors first (failing candidates fail at the first witnesses or test hundreds); if `b` survives, the rest in parallel (from 64 witnesses, `ParallelLoop.Any`), all stopped at the first failure. |
| `MinimumCover` | The components in parallel (from two: their costs differ a lot, from an isolated vertex to a component that needs the search), each writing only its own cover, joined in component order. Within a component: the kernel candidates one at a time, ascending, each as `IsInKernel(b)`; the attracted sets in parallel over the beacons (from 64, like the kernel's candidates: a beacon tree can cost as much as a candidate), each beacon tree sequential and writing only its own set. The reductions and each part's search are sequential. These loops nest, so with a thread limit they share one scheduler that holds it for all of them (below). |
| `GreedyCover` | The components in parallel (from two), as for `MinimumCover`. Within a component, the kernel candidates one at a time, ascending, each as `IsInKernel(b)`, as for `MinimumCover`; then the rounds are sequential, since each depends on what the previous ones covered. Each round computes the trees it adds to the pool in parallel (from two: a round asks for about twenty, and each is a whole tree), each tree sequential and writing only its own set. The prune and the swaps are sequential. The loops nest, and share the thread limit as `MinimumCover`'s do. |

`ToFrozen(parallel)` builds its index in parallel over the vertices: each vertex writes only
its own run (and, from 3D on, its own face starts), and `Build` keeps no shared state. A step
stays sequential: one search per thread.

Internally, every parallel loop goes through `ParallelLoop.For` (namespace
`BeaconAttraction.Parallelism`): a plain loop when `parallel` is `null` or the loop is short,
otherwise `Parallel.For`. Its second form makes one state per thread, such as a neighbor
search, which is not thread-safe; sequentially, one state serves the whole loop. The plain
loop checks the options' cancellation token at each index, as `Parallel.For` does. Two
loops of steps run outside it and check the token too: the attracted tree's sequential
levels (once per level) and `IsInKernel`'s first witnesses (at each witness).

**Nested loops.** `MaxDegreeOfParallelism` limits each parallel loop on its own: an outer
loop of 4 threads whose items run inner loops of 4 can run 16 bodies at once. The covers nest
their loops (components, then each one's kernel tests and attracted sets, or each round's
trees), so they pass their options through `ParallelLoop.WithSharedLimit` first. With a
limit, that returns options with the concurrent scheduler of a
`ConcurrentExclusiveSchedulerPair` holding the limit, which the
runtime's source names as the way to keep one limit "across a bunch of tasks, parallel loops,
dataflow blocks". Every loop of the call gets them, so together they run at most that many
tasks at a time. A nested loop still makes progress when every thread is busy: the scheduler
runs a task inline only on a thread already running one of its tasks, and a loop's calling
thread runs any of its parts that has not started. Without a limit, the options stay as they
are: the thread pool shares its threads between nested loops by itself. A unit test runs
8 × 8 nested bodies with a limit of 2: with plain options, 4 run at once; with the shared
limit, 2.

The measurements of the implementation, and the speedups of each method, are in
[`docs/research/parallel-benchmarks.md`](research/parallel-benchmarks.md). Earlier, the cost
model behind the choice of strategy (8 cores, 200 beacons per
family, about 16,000 vertices; `python3 tools/research/measure.py --trees 16000`):

| Family | All steepest steps in parallel | Split at queue `S` + step trigger |
|---|---|---|
| King's grid, Delaunay, dense random geometric | 6.9–8.0× | 5.9–6.4× |
| Gabriel | 5.4× | 4.1× |
| Sparse random geometric, spanning tree (small trees) | 0.01–0.14× (much slower) | 1.0× |
| Cycle on a circle (large, narrow tree) | 8.0× | 1.6× |

Computing every steepest step in parallel wastes work on small trees, so it is used only by
`AttractionForest`. These measurements predate the level-by-level search, which replaced the
split strategy: it is simpler (no shared work pool, no completion detection) and keeps the
result deterministic. It parallelizes wide levels as the split did, but a long, narrow tree,
such as the cycle, stays sequential (about 1×). The option for such trees is the published
direction-optimizing search (Beamer, Asanović and Patterson, SC 2012): once about
`V / cores` steps are spent, switch from expanding the frontier ("top-down") to computing
every remaining vertex's step in parallel and keeping those whose steps lead into the tree
("bottom-up"; 4.3× on the cycle in the cost model). It is not in v1 (TODO.md, possible
features).


## Public API

Every public type and member of the library is listed, one per line, in two files beside its
project (`dotnet/src/BeaconAttraction/`), which Microsoft's public API analyzer
(`Microsoft.CodeAnalysis.PublicApiAnalyzers`) compares with the code on every build:

- `PublicAPI.Shipped.txt`: what released versions contain. Empty until 0.1.0.
- `PublicAPI.Unshipped.txt`: what was added or changed since the last release.

A public member missing from them fails the build (RS0016), and so does a listed one that is gone
or changed (RS0017), since warnings are errors. So a change to the public API updates
`PublicAPI.Unshipped.txt` in the same commit, and the change shows as a line in its diff. The
IDE's fix for RS0016 adds the line, and for many at once:
`dotnet format analyzers src/BeaconAttraction/BeaconAttraction.csproj --diagnostics RS0016 --severity warn`.
At a release, the Unshipped lines move into Shipped; from then on, a removed or changed shipped
line is a breaking change, to make only in a major version. The analyzer is a build tool only:
the package does not depend on it.
