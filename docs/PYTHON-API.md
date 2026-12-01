# Python API

How the Python implementation exposes the model (`python/`, package `beacon_attraction`).
The model itself is in [`MODEL.md`](MODEL.md); the C# API is in
[`CSHARP-API.md`](CSHARP-API.md). What the calls cost, measured on graphs of up to a million
vertices and set beside C#'s, is in [`PERFORMANCE.md`](PERFORMANCE.md). This file grows as each
part is discussed and agreed; parts not here yet are still open.

## Principles (agreed)

- **The C# concepts and names, with Python idioms.** The same graphs, queries and results as
  the C# API, so its documentation and MODEL.md translate directly. Names follow Python's
  conventions: `attraction_path` for `AttractionPath`, `vertices` for `Vertices`.
- **Python idioms where they are natural:** results as frozen dataclasses holding tuples;
  ends matched with `match`; `v in tree`, `len(tree)` and iteration instead of `Contains` and
  `Count`.
- **Nothing that exists only because of C#:** no `ParallelOptions` and no cancellation
  tokens.

## Parallelism (decided: sequential)

The pure-Python package is sequential: no query takes a parallel argument, on any Python
build. A frozen copy is immutable, so a caller can still query it safely from several
threads at once, each query on its own thread, though with as little gain as below.

- **Measured, not assumed** ([`research/python-free-threading.md`](research/python-free-threading.md)).
  Free-threaded Python (`python3.14t`) has no global lock, so threads can run Python code at
  the same time. Prototypes of the parallel loops (a forest's steps, a kernel's candidates,
  `to_frozen`'s arrangements) ran only 1.6 to 2.3 times faster at best, and slower again on
  8 threads. Every thread reads the same graph, and on that build each read of a shared
  object updates its reference count with an atomic operation, so the threads queue on the
  graph's objects. On the default build, threads gain nothing at all.
- **Not worth its cost here.** Scaling further would mean writing the step around the
  interpreter's internals (every shared object in a local variable, no enum members in the
  hot path), against the package's readable design, and for a gain that could change with
  each Python version. The measurement can be repeated on a later Python:
  `benchmarks/free_threading.py`.
- **Parallel queries belong to a Rust-backed package**, a separate project (PLAN.md, "Later
  options"). It would copy this package's public layer over a Rust engine, which releases the
  global lock while it computes, so its threads run in parallel on any build. A thread count
  would be its one parallel option, as C#'s `MaxDegreeOfParallelism`, designed with that
  project.

## Numbers (agreed; MODEL.md §8.3)

| Where | Type | Example (`k = 2`) |
|---|---|---|
| Input coordinates | `int`, `Decimal`, `str`, `float` (read as `Decimal(repr(x))`); not `bool` | `4`, `Decimal("2.25")`, `"2.25"`, `2.25` |
| Inside, every decision | `int`, `value × 10ᵏ` | `225` |
| Output vertex coordinates | `Decimal`, exact | `Decimal("2.25")` |
| Output dead points | `Fraction`, exact | `Fraction(16, 17)` |

`0 ≤ k ≤ 28`, as in C#. A `Decimal` and a `Fraction` cannot be added; convert one first
(`Fraction(d)`, or `float(f)`).

## Graph lifecycle (agreed)

Four classes, as in C#: undirected or directed, mutable or frozen.

```python
g = GeometricGraph(dimension=2, decimals=1)          # mutable, validated; decimals is required
d = DirectedGeometricGraph(dimension=2, decimals=1)
f = g.to_frozen()                                    # FrozenGeometricGraph: immutable, indexed
f = FrozenGeometricGraph(g)                          # the same, as frozenset(s) freezes a set
fd = d.to_frozen()                                   # FrozenDirectedGeometricGraph
p = g.to_frozen(index=NeighborIndexKind.PRECOMPUTED) # every step computed once (below)
g.to_directed(); d.to_undirected()                   # the copies of MODEL.md, as networkx names them
```

- **Shared behavior** sits in base classes, the counterpart of C#'s interfaces:
  `AttractionGraph`, and under it `UndirectedGraph` and `DirectedGraph`.
- **Building**, as in C#, plus a bulk constructor that adds the vertices first, then the
  links (the cheap order to validate):

  ```python
  v = g.add_vertex("0.5", 2)          # the coordinates as arguments; returns the new id
  g.add_edge(0, 1)                    # True if new, False if it already existed
  g.move_vertex(0, 1, 1)
  g.remove_edge(0, 1)                 # True if it existed
  d.add_arc(0, 1); d.remove_arc(0, 1)
  g.remove_vertex(1)                  # its links too; the ids above it shift down: costly

  g = GeometricGraph.from_points([(0, 0), (2, 0), (4, 1)], edges=[(0, 1), (1, 2)], decimals=0)
  d = DirectedGeometricGraph.from_points(points, arcs=[(0, 1), (1, 0)], decimals=0)
  ```

  `validate=False` is keyword-only.
- **Removing a vertex,** as in C# (`CSHARP-API.md`, "Identity"): `remove_vertex(w)` removes
  its links, then every vertex above `w` takes the id one below its own, and every link
  follows its vertices (MODEL.md §2, "Removing a vertex"), so the ids stay `0` to
  `vertex_count − 1`. An id kept from before may name another vertex after it, or none, and
  nothing detects it; results and frozen copies made before keep their numbering. It is never
  rejected, and **it is costly:** every id above `w` stored in the graph changes (the
  coordinates shift, every neighbor list is renumbered, the validator's positions and
  segments are built again), `O(V·d + E)`, where adding or removing a link costs its degree. A
  graph that loses many vertices is cheaper built again without them.
- **Errors.** A rejected operation raises `GraphValidationError`, a `ValueError`, with every
  violation it would cause, and leaves the graph unchanged:

  ```python
  e.violations    # (VertexInsideSegment(vertex=3, segment=(0, 1)),)
  ```

  The violations are dataclasses: `CoincidentVertices(first, second)`,
  `VertexInsideSegment(vertex, segment)`, `PrecisionExceeded(vertex)`, `SelfLoop(vertex)`.
  C#'s `CoordinateOutOfRange` has no counterpart: Python integers have no limit. Misuse
  raises Python's usual exceptions: an unknown vertex id `IndexError`; the wrong number of
  coordinates, NaN or infinity `ValueError`; a `bool` coordinate `TypeError`.
- **Edges, arcs and segments are tuples** of two vertex ids. An edge or a segment puts the
  smaller id first, `(3, 4)`; an arc keeps its direction, `(4, 3)` from 4 to 3.
- **Reading a graph:** `dimension`, `decimals`, `vertex_count`, `coordinates(v)` (`Decimal`s);
  undirected `edges()`, `edge_count`, `neighbors(v)`, `has_edge(u, v)`; directed `arcs()`,
  `arc_count`, `out_neighbors(v)`, `in_neighbors(v)`, `has_arc(u, v)`. The counts are
  properties; `edges()` and `arcs()` are methods, iterators over the whole graph. Neighbor
  lists come back as tuples. No `len(g)`: for a graph it is unclear whether it counts vertices
  or links.
- **Not needed in Python:** C#'s version counter, which catches a graph changed while a query
  runs on it; Python queries take no callbacks, so nothing can change the graph mid-query.

## Attraction (agreed in principle)

The four queries of the C# API, with the same results:

```python
p = g.attraction_path(0, 5)
p.vertices                       # (5, 3): travel order
p.end                            # DeadPointEnd(segment=(3, 4), point=(Fraction(0), Fraction(4)))

match p.end:
    case BeaconEnd(vertex): ...
    case DeadVertexEnd(vertex, reason): ...
    case DeadPointEnd(segment, point): ...

t = g.attraction_tree(0, 5)      # the tree vertex 5 belongs to
t.vertices                       # (3, 4, 5): ascending
t.nexts                          # (-1, -1, 3)
t.next_of(5)                     # 3
5 in t, len(t)                   # True, 3

a = g.attraction_beacon_tree(0)  # the attracted set A_V(0): a.vertices == (0, 1, 2)
f = g.attraction_forest(0)       # one end per tree, each vertex's next vertex and end
```

## Components (agreed)

C#'s `Components()`, on every graph, returning the same table (`ComponentTable`, exported):

```python
t = g.components()            # ComponentTable
t.component_count             # 3, numbered 0, 1 and 2
t.component_number(11)        # 2: the number of 11's component
t.component_vertices(2)       # (10, 11, 12): ascending, the table's own tuple
t.component_number(3) == t.component_number(8)   # True: the same component
```

(The conformance case `components-mixed`.) The components of MODEL.md §6, weakly connected
in a directed graph, numbered from 0 in the order of their smallest vertex.

- **A frozen copy** returns the table it keeps, in `O(1)`; each component is a tuple of the
  table's own, returned with no copy ("Kernel", below).
- **A mutable graph** builds a new table on each call, `O(V + E)`, which later changes to the
  graph leave as it was.
- **The connected test** is `component_count == 1`; the empty graph has no components.
- **An unknown vertex or component number** raises `IndexError`, as the graph's queries do for
  an unknown vertex; a negative one too, unlike a tuple's index.
- **The vertices reached by all** of each component, the kernel's candidates, stay internal
  (`_reached_by_all_of`, `_is_reached_by_all`).

## Kernel (agreed)

The four queries of the C# API, on all four graph classes, with the same early-exit test and
algorithms (MODEL.md §6, result 3; §9). The playground graph of MODEL.md §6:

```python
g.kernel()                      # (5, 8): ascending; () if the graph is disconnected, or is
                                # directed with two or more sink parts
g.is_in_kernel(5)               # True: tests vertex 5 only, and stops at its first failure
g.component_kernel(11)          # the kernel of the component containing vertex 11
g.is_in_component_kernel(11)    # whether 11 is in the kernel of its own component
```

- **Tuples, ascending**, as in C# and in the conformance files, and immutable.
- **Methods, not properties:** a kernel can cost up to `V²` steps, and a method call shows
  the cost (`g.kernel()`). `is_in_kernel(b)` is cheaper than `b in g.kernel()`: it tests
  one vertex and stops early.
- The attracted set stays with attraction: `g.attraction_beacon_tree(b).vertices`, and its
  size `len(...)`.
- **A frozen copy keeps its components** (MODEL.md §9, "Components"), found once by
  `to_frozen()` in a `ComponentTable` (`_graph/component_table.py`; public, "Components" above),
  as in C#: the number of each vertex's component, and by component number its vertices and the
  vertices reached by all of it, ascending. The kernel queries then make no graph search:
  `is_in_kernel(b)` returns `False` at once when the graph has two or more components, and
  both single tests when `b` is not reached by all of its component. A mutable graph searches
  its components on each call. Building the table makes `to_frozen()` up to 8% slower for an
  undirected graph, and 25 to 39% for a directed one, whose table also needs the three
  searches of each component ([`PERFORMANCE.md`](PERFORMANCE.md), "Python", run of
  2026-11-30). Two differences from C#, both for Python's sake:
  - **A tuple per component**, which the table returns itself: a tuple cannot change, so it
    needs no copy. C# packs every component into one array and returns views of it, but a
    slice of a tuple would be a copy. A component whose vertices are all reached by all, as
    every undirected one, keeps one tuple for both.
  - **A `set` for the vertices a search finds**, where C# keeps one flag per vertex when the
    search may cover the whole graph: in Python both are one built-in operation per vertex,
    and a flags class would add a method call. The table's own numbering needs neither: its
    list of component numbers, −1 until found, marks the search.

## Covers (agreed)

The two covers of the C# API, with the same algorithms and constants (MODEL.md §9): the
greedy cover's small components of at most 256 vertices take the exact algorithm, and its
rounds draw 16 random candidates. The cut wheel of MODEL.md §6:

```python
c = g.minimum_cover()                  # Cover(beacons=(0, 1, 2, 3, 4, 5), lower_bound=6)
c.beacons                              # (0, 1, 2, 3, 4, 5): ascending
c.lower_bound                          # 6
c.is_optimal                           # True: len(c.beacons) == c.lower_bound
q = g.minimum_cover(time_limit=10)     # the best cover found in about 10 seconds
gc = g.greedy_cover(time_limit=10)     # the limit stops only the small components' searches

len(c); 3 in c; list(c)                # 6, True, the beacons ascending
```

- **The time limit is in seconds**, `time_limit: float | None = None`, as Python's timeouts
  are (`subprocess.run(timeout=5)`). `0` keeps each part's greedy cover, pruned and swapped;
  a negative limit, or NaN, raises `ValueError`. Without a limit, the size and the lower bound
  are those of every implementation, and conformance checks them.
- **`Cover` is a frozen dataclass** with `beacons`, `lower_bound` and the computed
  `is_optimal`, and the protocols of the attraction results: `len`, `in` and iteration.
- **No cancellation argument.** Ctrl-C raises `KeyboardInterrupt` in the middle of a pure
  Python loop, and the time limit returns the best cover so far.

## Neighbor indexes (agreed)

How a step finds the steepest neighbor (MODEL.md §7). Every index gives the same step, so the
results, and the conformance suite, do not depend on which ones exist.

1. **First version: the linear scan**, on the mutable and the frozen graphs alike. The frozen
   copy still packs the neighbors, keeps the vertices by out-degree for the kernel tests, and
   cannot change.
2. **The circular order in 2D** (done). `to_frozen()` sorts each vertex's out-neighbors in
   angular order, so a frozen 2D copy lists its `neighbors(u)` in that order, as in C#, and a
   step binary-searches them (`bisect` with a key). A vertex with at most 3 out-neighbors is
   scanned instead: `benchmarks/neighbor_search.py` times one step at a vertex of each degree
   toward 256 beacons, and the search takes this share of the scan's time (Apple M1 Pro,
   Python 3.14.7):

   | Degree | 1 | 2 | 3 | 4 | 5 | 6 | 8 | 12 | 16 | 32 | 64 |
   |---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
   | Circular / scan | 1.70 | 1.29 | 1.11 | 0.90 | 0.80 | 0.73 | 0.58 | 0.44 | 0.34 | 0.20 | 0.11 |

   C# scans up to 4, where its search is still 1.16 times its scan. On the 2D scenarios of
   about 100,000 vertices (`benchmarks/scenarios.py`), the index makes a forest 1.3 to 2.0
   times faster where most vertices have more than 3 neighbors: 0.61 s instead of 1.25 s on
   `random-geometric-2d-100k`, 0.42 s instead of 0.68 s on `king-grid-90k`. It gains a tenth
   on `random-geometric-2d-sparse-100k` and nothing on `cycle-100k`, whose vertices are
   scanned. On `king-grid-2k` the kernel takes 15 s instead of 25 s. The exact sort makes
   `to_frozen()` cost as much as one to three forests save: 1.24 s on
   `random-geometric-2d-100k`, nearly all of it the sort.
3. **The cone k-d tree from 3D** (done). `to_frozen()` arranges the out-neighbors of each
   vertex it searches as that vertex's tree: grouped by face, then each face sorted part by
   part, so every part is a range of the run with its cut's neighbor in the middle. The index
   keeps only where each face starts. As in C#, a vertex with at most `d·(d + 1)`
   out-neighbors is scanned (12, 20, 30 and 42 in 3D to 6D), and a leaf holds 4 neighbors in
   3D and 8 above. The tree's time over the scan's, for one step at a vertex of each degree
   (`benchmarks/neighbor_search.py`):

   | Degree | 8 | 12 | 16 | 20 | 24 | 32 | 48 | 64 | 96 | 128 |
   |---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
   | 3D, leaf 4 | 1.22 | 0.92 | 0.77 | 0.74 | 0.60 | 0.54 | 0.42 | 0.33 | 0.24 | 0.18 |
   | 4D, leaf 8 | 1.49 | 1.26 | 1.09 | 0.93 | 0.88 | 0.76 | 0.63 | 0.53 | 0.42 | 0.35 |
   | 5D, leaf 8 | 1.80 | 1.73 | 1.39 | 1.23 | 1.14 | 0.99 | 0.83 | 0.72 | 0.61 | 0.53 |
   | 6D, leaf 8 | 1.90 | 1.81 | 1.49 | 1.55 | 1.42 | 1.21 | 1.05 | 0.92 | 0.78 | 0.70 |

   Around the crossover, averaged over three graphs per degree, the scan is faster up to about
   10, 18, 30 and 48 neighbors, so at `d·(d + 1)` the two differ by at most about 6%. Leaves of
   4 and 8 tie in 4D. On the 3D scenarios, the tree makes a forest 1.2 to 1.7 times faster
   (0.93 s instead of 1.57 s on `grid-3d-64k`), and the greedy cover of
   `random-geometric-3d-50k` takes 45 s instead of 55 s. Arranging the trees is nearly all of
   `to_frozen()`: 0.86 s on `random-geometric-3d-50k`, 1.95 s on `grid-3d-64k`.
4. **Precomputed steps, any dimension** (done), as C#'s `NeighborIndexKind.Precomputed`:

   ```python
   p = g.to_frozen(index=NeighborIndexKind.PRECOMPUTED)    # V² steps now
   p = FrozenGeometricGraph(g, index=NeighborIndexKind.PRECOMPUTED)   # the same
   p.kernel()                                              # every step is a lookup
   ```

   `index` is keyword-only, `NeighborIndexKind.AUTOMATIC` by default (the index of the
   dimension, items 1 to 3), and anything but a `NeighborIndexKind` raises `TypeError`. The
   copy computes every vertex's step toward every beacon with the automatic copy's index, so
   it keeps that copy's neighbor order, and gives the same results.
   - **Storage:** one `array('i')` row per beacon, 4 bytes per step, `4·V²` bytes: 16 MB at
     2,000 vertices, 400 MB at 10,000. A row holds each step's number in the graph's list of
     the `2V + 3` steps there can be: `v` for a move to `v`, `V + v` for a dead point toward
     `v`, then `2V`, `2V + 1` and `2V + 2` for the beacon, a tie and no descent. A lookup reads
     two lists and builds nothing. It was measured against C#'s integer codes, which a lookup
     must decode (kernels about 20% slower), and against rows of the step tuples themselves
     (about 15% faster, at twice the memory).
   - **Trees** look their steps up instead of keeping them in a dictionary, as in C#: a beacon
     tree 12 to 21% faster.
   - **Measured** (`benchmarks/report.py`, the kernel table of `docs/PERFORMANCE.md`): building
     the table takes 9 to 20 s at 2,000 vertices, about one costly kernel. Then a kernel that
     holds most of the graph is 19 to 40 times faster (0.40 s instead of 15.9 s on
     `king-grid-2k`); on `line-2k` and `king-grid-2k`, a forest is 14 to 25 times faster and
     `is_in_kernel` 24 to 48 times. The gain is below C#'s 17 to 80 times on the same kernels
     because each step still pays for Python's own work around the lookup. It pays when one
     copy answers several queries that share steps; a single query is cheaper on the automatic
     copy.

Every index's own predicates are tested against their conformance files
(`angular-order.json`, `cube-face.json`, `half-space.json`). The index comparisons run on
the scenarios of up to about 100,000 vertices (`benchmarks/scenarios.py`); the costs of the
calls, on every scenario up to a million vertices, are in `docs/PERFORMANCE.md`
(`benchmarks/report.py`).

Every part of the API is now agreed.
