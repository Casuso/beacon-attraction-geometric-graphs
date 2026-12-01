# Beacon Attraction Model — Specification

**Spec version:** 0.1 (draft)
**Status:** agreed in design discussions; open edge cases are tracked in [`TODO.md`](../TODO.md).

This document is the language-neutral reference for every implementation in this
repository (C# first, Python later, possibly Rust). Each implementation states the spec
version it implements and must pass the shared conformance suite in `conformance/`.
When behavior changes, this document changes first.

The model is inspired by the author's MSc thesis, [*Cobertura por Beacons en Gráficas
Geométricas*](https://ru.dgb.unam.mx/items/b44ba5a9-7e0f-4080-9e20-f588691a2391) (UNAM,
2017), and goes its own way where that serves the library: it restates the model with vector
algebra instead of half-plane case analysis, and extends it (directed graphs, exact
predicates, the greedy cover). Results proved in the thesis are cited as
"(thesis)". Section 10 maps the two notations and lists what the library adds.

**Notation.** Points are single letters: `u`, `v`, `w` are vertices, `b` is the beacon,
and `p`, `q`, `r` are any points (for example, a point inside an edge). A **direction** is
named by its two points, start first, like the thesis's ray from `u` through `v`:
`uv = v − u`, the direction from `u` toward `v`. Directions are never normalized. In
prose, "edge `uv`" is the segment; in a formula, `uv` is the direction. In a directed
graph, `u→v` is the arc from `u` to `v`. Products:
`uv·uw` (dot), `|uv|² = uv·uv`, and in 2D the cross product `uv × uw = uvₓ·uw_y − uv_y·uwₓ`,
positive when `uw` is counterclockwise from `uv`. `x` and `y` name coordinates, never
points.

---

## 1. Scope

The library answers, for a geometric graph, undirected or directed (M1):

- **Attraction:** where does every vertex end up when a single beacon is active? Which
  vertices are attracted?
- **Kernel:** which vertices attract every vertex of the graph on their own?
- **Cover:** beacons that together attract every vertex: the fewest, computed exactly for
  small graphs, or a greedy cover for large ones.

Routing problems are out of scope.

## 2. Domain

**M1. Graph.** `G = (V, E)` is a simple, undirected graph: no loops, no parallel edges.
Each vertex is a point in ℚᵈ. Each edge is the closed straight segment between its
endpoints. The core is dimension-agnostic; the plane (`d = 2`) is the primary case.

**Directed graphs.** `G` may instead be directed: its links are **arcs**, each from a tail
`u` to a head `v`, written `u→v`, and an object moves along an arc only toward its head.
Two opposite arcs `u→v` and `v→u` may both exist (a two-way link); loops and parallel arcs
may not. The **segment** of a link is the closed straight segment between its endpoints:
an edge's, or that of one arc or two opposite arcs, which share it. The **out-neighbors**
of `u` are the heads of the arcs that leave it, and its **in-neighbors** the tails of the
arcs into it; in an undirected graph both are its neighbors, and its **out-degree** is its
degree. Everything in this document holds for both kinds of graph, with the out-neighbors
in place of the neighbors wherever an object moves; where a rule differs, it says so.

An undirected graph behaves exactly as the directed graph with both arcs of every edge:
every result is the same. Conversely, the undirected graph of a directed one has an edge on
each of its segments, and loses the directions.

**M2. Validity.** A graph is valid when:

1. **Distinct positions:** no two vertices share a position.
2. **No vertex inside a segment:** no vertex lies in the interior of a segment (an edge's,
   or an arc's) it is not an endpoint of. Vertex `w` lies in the interior of segment `uv`
   exactly when:
   - `w` is collinear with `u` and `v`: `uv × uw = 0` in 2D, or `|uv|²·|uw|² = (uv·uw)²`
     in any dimension (equivalently, every 2×2 minor `uvᵢ·uwⱼ − uvⱼ·uwᵢ` is zero, which
     needs only products of two coordinates); and
   - `w` is strictly between them: `0 < uw·uv < uv·uv`.

Other collinear configurations are allowed (for example, paths along a line, grids, or a
beacon on the line through an edge). This replaces the thesis's stronger assumption that
no three vertices are collinear. It guarantees what the thesis's proofs use: the edges at
each vertex point in pairwise distinct directions. It also rules out overlapping edges,
since two collinear edges that overlap always have an endpoint of one inside the other.

**Why the rule is needed.** With `u = (0,0)`, `w = (2,0)`, `v = (4,0)` and edges `uw`, `uv`,
the two edges leave `u` in the same direction. With beacon `v`, P2 gives `8²·16 = 16²·4`, a
tie, so `u` would be stuck although it is adjacent to the beacon. A vertex lying on a
foreign edge is ambiguous in the drawing (junction or not), so it is also excluded.

**Validation.** A graph is built and changed one operation at a time, and each operation
is checked on its own against the current (valid) graph. An operation that would make
the graph invalid is rejected with an error listing every violation it would cause, and
the graph is left unchanged, so a graph is always valid. A vertex inside a segment is
reported with the segment, smaller vertex id first. Edges are never split automatically.

| Operation | Checks | Cost |
|---|---|---|
| Add vertex `w` | precision; `w` against every position; `w` against every segment | `O(E)` |
| Add edge or arc `uv` | self-loop; every vertex against `uv`, when its segment is new | `O(min(m, V))` |
| Move vertex `w` | as adding `w`, plus every vertex against each segment at `w` | `O(E + deg(w)·min(m, V))` |
| Remove edge or arc | none: removing a link cannot create a violation | `O(deg)` |
| Remove vertex `w` | none: removing a vertex and its links cannot create a violation | `O(V·d + E)`, below |

In a directed graph, validity is that of the segments, and `E` counts them here. An arc
is checked only when its segment is new, so adding `v→u` next to `u→v` is never rejected,
and a segment goes when its last arc does. Moving a vertex checks the segments of its arcs
both ways, and `deg(w)` counts them.

The costs are those of finding the candidates as follows (expected costs, since positions
are hashed; `m` is defined below, one per edge):

- **Positions.** The vertices are kept in a hash table keyed by their scaled coordinates
  (§8.1). Two positions coincide exactly when their scaled coordinates are equal, so the
  vertex at a position, if any, is found in `O(1)`.
- **Vertices inside an edge.** Scaled coordinates are integers, so a vertex inside the
  segment from `p` to `q` sits on one of the segment's points with integer coordinates.
  With `m = gcd(|pq₁|, …, |pq_d|)`, those are `p + t·pq/m` for `t = 0, …, m`, so only the
  `m − 1` inside the segment are looked up in the hash table. Example: from `(0,0)` to
  `(6,4)`, `m = 2` and the only candidate is `(3,2)`; from `(0,0)` to `(7,4)`, `m = 1` and
  there is none. When `m − 1 ≥ V`, every vertex is tested instead.
- **Segments through a vertex.** Every segment is tested against the vertex, `O(E)`. The
  segments are kept in a list of their own, so the scan does not pass through every
  vertex's neighbors, which would cost `O(V + E)`. A hash table gives each segment's place
  in the list, so a removed segment leaves it in `O(1)`: the last segment takes its place.

The tests against an edge are cheap to reject: a vertex outside the edge's bounding box
is not inside it, which takes only comparisons.

**A coarser lattice.** Fewer points need looking up when the vertices lie on a coarser
lattice. On each axis `i`, let `gᵢ` be the gcd of the differences between the vertices'
coordinates on that axis (`0` if they are all equal). Every vertex is a vertex's position
plus multiples of `gᵢ` on each axis, so the points of the segment worth looking up are
those on that lattice. One end of the segment is always a vertex; the other may be the
new position of a moving vertex, off the lattice. Both lie on the finer lattice of
spacing `hᵢ = gcd(gᵢ, |pqᵢ|)` through either end, which still holds every vertex, so `m`
is the gcd of the `pqᵢ / hᵢ` (leaving out the axes with `hᵢ = 0`). Example: with six
decimals and whole coordinates, every scaled coordinate is a multiple of `10⁶`. The edge
from `(0,0)` to `(3,0)` is `(3000000, 0)` scaled, with 2999999 integer points inside it,
but with `h = (10⁶, 10⁶)` it becomes `(3, 0)`, so `m = 3`: only `(1,0)` and `(2,0)` are
looked up (scaled). The `gᵢ` are kept up to date as vertices are added and moved. They
only shrink, even when a vertex moves away or is removed; a smaller `gᵢ` is a finer lattice
and still correct. For coordinates in general position, `m` is small (in 2D it is 1 for about 61%
of random edges, `6/π²`).

**Removing a vertex.** Vertex ids are always `0` to `V − 1`: a vertex's id is its place in
the graph. Removing `w` removes its links, then every vertex above `w` takes the id one below
its own, and every link follows its vertices. Example: the path `0 (0,0)`, `1 (2,0)`,
`2 (4,1)`, `3 (6,0)` with edges `{0,1} {1,2} {2,3}`, without `1`, is `0 (0,0)`, `1 (4,1)`,
`2 (6,0)` with the edge `{1,2}`, which was `{2,3}`. So an id kept from before a removal may
name another vertex after it, or none; what was computed before, results and frozen copies,
keeps the numbering of its time. A removal is costly next to the other operations: every id
above `w` stored in the graph changes, so one removal costs `O(V·d + E)` (the coordinates
shift, every neighbor list is renumbered, and the hash tables of positions and segments are
rebuilt), where adding or removing a link costs its degree. A graph that loses many vertices
is cheaper built again without them. The lattice spacing `gᵢ` (below) and the bounding box of
§8.2 stay as they were: a removal can only make them looser, which is still correct.

Adding an edge that already exists (in either order) and removing an edge that does not
exist are not errors: they change nothing, and the operation reports that nothing changed,
like adding to or removing from a set. Arcs work the same way, except that `v→u` is not
`u→v`: removing one of two opposite arcs leaves the other.

A vertex whose coordinates exceed the precision is rejected for that reason alone (its
position cannot be represented), and a self-loop is rejected without further checks.
Building a graph of `V` vertices and `E` edges this way costs `O(V + Σ min(m, V))` when
the vertices are added first, the sum over the edges, and up to `O(V·E)` when vertices
are added after edges (each tested against every edge). Implementations may find the
candidate vertices and edges in other ways, as long as every decision is made by the
exact tests above.

Validation can be disabled for trusted input. That skips the geometric checks (distinct
positions, no vertex inside a segment), and results on a graph that breaks them are
unspecified. Two checks always run: the precision and size of every coordinate (it must
be stored exactly) and self-loops (cheap, and a self-loop would corrupt the neighbor
lists). Existing edges and arcs are always detected, since that decides whether anything
changes.

**Degenerate graphs** need no special cases. The empty graph has an empty kernel. A single
vertex `v` is its own vertex kernel, `{v}`. Two or more vertices with no edges form a disconnected
graph, so its kernel is empty (M4).

**M3. Crossings.** Edges may cross. A crossing point is **not** a junction: an object on
an edge passes straight through it.

**M4. Disconnected graphs** are allowed. Attraction never leaves a connected component,
so the kernel of a disconnected graph is empty. In a directed graph, the components are
weakly connected: two vertices are in the same one when arcs, taken either way, join them.

**M5. Beacon.** A beacon is a vertex `b ∈ V`. One beacon is active at a time.

**M6. Object.** A memoryless, momentum-free point located either at a vertex or in the
interior of a segment.

## 3. Principle

> An object moves, among the directions available to it, in the direction along which its
> distance to the beacon decreases fastest. It moves only while that rate is strictly
> positive. It has no memory and no momentum.

For an object at `p` moving at unit speed toward `q`, the distance to `b` changes at rate
`−cos θ`, where `θ = ∠(pq, pb)`. Fastest descent is therefore smallest angle.

## 4. Rules

**Available directions.** At a vertex `u`: one direction toward each neighbor; in a
directed graph, toward each out-neighbor, so an object never moves against an arc. At an
interior point of edge `uv`: exactly two directions, toward `u` and toward `v`. Inside an
arc, only toward its head, unless the opposite arc exists too. An object enters an arc
only from its tail, heading for the head, and that direction descends until the foot of
the perpendicular (P3), so R4 and R6 below give the same result as on an edge.

| Rule | Statement |
|---|---|
| **R1** Steepest first, monotone second | At a vertex, the object commits to the steepest available direction, even if that edge leads to a dead point inside it while a less steep edge would have reached `b`. |
| **R2** Tie means stuck | If two or more available directions are equally steepest, there is no steepest direction and the object does not move. |
| **R3** Zero rate means stuck | If the steepest available direction has `θ ≥ 90°`, the object does not move. |
| **R4** Edge interiors | An interior point moves toward the endpoint with `θ < 90°`. It stays put only at the foot of the perpendicular from `b`. |
| **R5** Re-evaluation | On arriving at a vertex, the object applies the rules again from scratch. |
| **R6** Stopping inside an edge | An object that leaves `u` along `uv` and stops at the foot of the perpendicular stays there (R4: both directions have `θ = 90°`). |
| **R7** Absorption | An object at `b` stays there. An object starting at `b` is attracted. |
| **R8** Neighborhood of `b` *(consequence)* | Every edge incident to `b`, and every neighbor of `b`, is attracted. In a directed graph: every arc into `b`, and every in-neighbor of `b`. |
| **R9** Closed boundary *(consequence)* | If `∠uvb = 90°` exactly, the interior points of `uv` reach `v`. |

**Termination.** The distance to `b` strictly decreases from vertex to vertex, so every
trajectory is a finite simple path. Every object ends in exactly one of three places:
at `b`, at a dead vertex, or at a dead point inside a segment.

## 5. Predicates

All decisions reduce to three exact predicates. For an object at `p`:

- `pb` is the direction toward the beacon;
- `pq` is the direction of a possible move toward `q`, and `pr` another one (P2 compares
  two moves).

At a vertex `u`, moving toward a neighbor `v`, they are `ub` and `uv`.

### P1. Does moving along `pq` decrease the distance?

```
pq · pb > 0
```

**Why.** Moving to `p + s·pq` gives squared distance `D(s) = |pb|² − 2s(pq·pb) + s²|pq|²`,
whose slope at `s = 0` is `−2(pq·pb)`. Geometrically, `pq·pb = |pq||pb|cos θ`, which is
positive exactly when `θ < 90°`.

### P2. Is `pq` strictly steeper than `pr`?

P2 is defined only for candidates that pass P1 (`pq·pb > 0` and `pr·pb > 0`). Without that
filter, squaring loses the sign and a direction pointing straight away from `b` would win.
P2 is a strict weak order (transitive, with transitive ties), so a single linear scan that
keeps the current best and a tie flag finds the steepest direction.

**Meaning:** `∠(pq, pb) < ∠(pr, pb)`. Two exact forms implement it:

| Form | Dimension | Test (`pq` steeper ⇔ …) | Degree |
|---|---|---|---|
| Tangent | 2 only | `|pq × pb|·(pr·pb) < |pr × pb|·(pq·pb)` | 4 |
| Cosine | any | `(pq·pb)²·|pr|² > (pr·pb)²·|pq|²` | 6 |

Equality in either form is an exact tie (R2). Implementations must use the tangent form in
2D and the cosine form otherwise. Tests check that both forms agree on every 2D input.

Each form needs two numbers per direction: `pq·pb` (already computed by P1) and
`|pq × pb|` (tangent) or `|pq|²` (cosine). A search measures each direction once and
compares the numbers.

### P3. Where does an edge take you?

For an edge from `u` to `v`, project `b` onto the line through them:

```
t = (ub·uv) / |uv|²        foot of the perpendicular: f = u + t·uv
```

| `t` | Interior points of `uv` |
|---|---|
| `t ≤ 0` | reach `u` |
| `0 < t < 1` | stop at the dead point `f` |
| `t ≥ 1` | reach `v` |

An object leaving vertex `u` along its steepest edge `uv` has `t > 0` (by P1). It reaches
`v` if `t ≥ 1`, and otherwise stops at `f`.

**Exact form.** `t` explains the geometry, but it is never computed as a fraction. With the
integers `n = ub·uv` and `m = |uv|²` (`m > 0`):

| Integer test | Same as | Interior points of `uv` |
|---|---|---|
| `n ≤ 0` | `t ≤ 0` | reach `u` |
| `0 < n < m` | `0 < t < 1` | stop at `f` |
| `n ≥ m` | `t ≥ 1` | reach `v` |

The dead point is the exact rational point `f = (m·u + n·uv) / m`: integer
numerators over one common denominator. Example: `u = (0,0)`, `v = (4,1)`, `b = (1,0)`
gives `n = 4`, `m = 17`, so `0 < 4 < 17` and `f = (16, 4)/17`.

`t` is not part of any result. It depends on the orientation of the edge (reversing it
turns `t` into `1 − t`), while the dead point does not.

P1 and P3 are the same parabola `D(s)`: P1 is its slope at the start, and `t` is the
location of its minimum.

## 6. Ends, paths, attraction trees, kernel, cover

**End.** An object that starts at a vertex under beacon `b` follows steepest steps until it
stops. Where it stops is its **end**, one of:

| End | Meaning |
|---|---|
| `beacon` | it reaches `b` (the vertex is **attracted**) |
| `dead_vertex` | it stops at a vertex, with reason `tie` (R2) or `no_descent` (R3) |
| `dead_point` | it stops inside a segment, at an exact rational point (P3) |

**Path.** The path of vertex `v` is read **in travel order**: the vertices the object
visits, starting with `v` and ending with the last vertex it reaches, then its end. A
`beacon` or `dead_vertex` end is that last vertex itself. A `dead_point` end comes after
the vertex that slid into it, so the object stopped inside the segment heading from that
last vertex toward the segment's other endpoint. The dead point's segment is always
written with the smaller vertex id first.

Example: edge `{0, 1}` with `v0 = (0,0)`, `v1 = (4,1)`, beacon `b = (1,0)`. If each vertex's
only move is along this edge, the path of `v0` is `0`, then `dead_point {0, 1}`, and the
path of `v1` is `1`, then `dead_point {0, 1}`, both at `(16/17, 4/17)`: `v0` slid from 0,
`v1` from 1.

**Attraction trees.** Vertices with the same end form one **attraction tree**. Its root
is the end: the vertex `b`, the dead vertex, or the dead point. Its other nodes are
vertices, and the parent of a vertex is the next vertex on its path (or the root, when the
path ends there). A tree is therefore given by its end and the next vertex of each of its
vertices; a vertex whose path ends at the root has none. A dead point is identified by its
segment, so only the two endpoints of that segment can slide into it: a dead-point root
has one or two children. In a directed graph an endpoint slides in only along an arc that
leaves it, so two children need both arcs of the segment. Two dead points at the same
coordinates on different (crossing) segments are different ends (M3). The path of a vertex
is the branch of its tree from it up to the root.

**Attraction forest.** The attraction trees of `b`, one per distinct end, cover every
vertex exactly once. The tree of `b` comes first; the others follow in the order of their
smallest vertex.

Example (beacon `0`; vertices `0 (0,0)`, `1 (2,0)`, `2 (4,1)`, `3 (−2,4)`, `4 (2,4)`,
`5 (−4,6)`, `6 (6,−4)`, `7 (8,−2)`; edges `{0,1} {1,2} {3,4} {5,3} {6,7}`):

```
 beacon 0          dead_point (0,4) on (3,4)      dead_vertex 6 (no_descent)
   0                 ✕                              6
   └─ 1              ├─ 3                           └─ 7
      └─ 2           │  └─ 5
                     └─ 4
```

The path of `5` is `5, 3`, then `dead_point {3, 4}` at `(0, 4)`: vertex 5 moves to 3, which
slides into edge `{3, 4}`. The path of `2` is `2, 1, 0`, ending at `beacon 0`. The trees
are in this order: the beacon's, then the dead point's (smallest vertex 3), then the dead
vertex's (smallest vertex 6).

The attraction forest is the structure of `F_b` (thesis): its trees are the trees of
`F_b` with their edges reversed, except that the trees of `F_b` whose roots slide into the
same dead point are joined under that point.

| Symbol or name | Definition |
|---|---|
| `A_V(b)` | vertices whose end is `beacon` (including `b` itself): the vertices of the tree of `b` |
| `F_b` | spanning subgraph of the edges that steepest steps travel (in either direction) |
| `T_b` | the tree of `F_b` containing `b` |
| **vertex kernel** | `{b : A_V(b) = V}` |
| **component kernel** of a connected component `C` | `{b ∈ C : A_V(b) = C}` |

**Component kernels.** An object only moves along edges, so attraction never leaves a
connected component (weakly connected, in a directed graph; M4): `A_V(b) ⊆ C` for `b ∈ C`. Within `C` everything behaves as if `C` were
a graph of its own (crossings with other components' edges are pass-through, M3, and a
subgraph of a valid graph is valid). So the component kernel of `C` is the vertex kernel of that subgraph, and
the results below hold for it with `C` in place of `V`. In a connected graph, the vertex
kernel is the component kernel of `V`; a disconnected graph has an empty vertex kernel,
while its components can have non-empty kernels. Example: two separate triangles have an
empty vertex kernel, and each triangle can be its own component kernel.

**Components.** The graph's components (M4: weakly connected in a directed graph) are an
answer of their own. They are numbered from 0 in the order of their smallest vertex, and each
lists its vertices ascending; the answer gives their number, the number of each vertex's
component, and the vertices of each. Two vertices are in the same component exactly when
their numbers are equal, and the graph is connected when it has one component (the empty
graph has none). Edges that cross do not join their components (M3). Example: the graph
of vertices `0 (0,0)`, `1 (4,0)`, `2 (2,−2)`, `3 (2,2)` and edges `{0,1} {2,3}`, which cross
at `(2,0)`, has two components, `[0, 1]` and `[2, 3]`; with the arc `2 → 1` added, in a directed
graph, it has one, `[0, 1, 2, 3]`.

Thesis results that implementations rely on, and that property tests check:

1. `F_b` is a forest, with at most one outgoing steepest edge per vertex.
2. `A_V(b) = V(T_b)`.

The tree of `b` in the attraction forest is `T_b` with its edges reversed.

Both results hold for directed graphs, and so do results 3 and 4 below, with each vertex's
out-arcs in place of its edges: a step only ever follows an arc that leaves its vertex, and
the distance to `b` still decreases at every step.

A consequence used to compute the kernel (not stated in the thesis):

3. `b` is in the vertex kernel ⇔ every vertex `v ≠ b` has a steepest step that reaches its neighbor (it is
   neither a dead vertex nor stops at a dead point).

   *Proof.* In `F_b` every vertex has at most one outgoing edge, and each tree has exactly
   one vertex without one (its root), so the number of trees equals the number of vertices
   without an outgoing edge. `b` has none. If it is the only one, `F_b` is a single tree,
   which is `T_b`, so `A_V(b) = V` by result 2. Conversely, if `A_V(b) = V`, every `v ≠ b`
   moves along its path toward `b`, so its first steepest step reaches a neighbor.

   Testing `b` can therefore stop at the first vertex that fails, without building any
   tree. Example (MODEL.md §6 forest example, `b = 0`): vertex 1 steps to 0, vertex 2 to 1,
   vertex 3 stops at a dead point on `(3, 4)`, so 0 is not in the vertex kernel and vertices 4–7 are never
   examined.

4. **Dead zones.** The dead zone `D(v)` of a vertex `v` is the set of positions `p ≠ v`
   such that the first steepest step of `v` fails when the beacon is at `p`. Then the
   vertex kernel is `{ b : b ∉ D(v) for every vertex v ≠ b }`.

   *Proof.* By result 3, `b` is in the vertex kernel exactly when no `v ≠ b` fails its first step under
   `b`, that is, when `b ∉ D(v)` for every `v ≠ b`. ∎

   The shape of `D(v)` follows from R1–R3 and P3. Outside `D(v)` the positions form one
   convex piece per edge `vw`: those where `vw` is strictly steepest and that are not short
   of the perpendicular through `w` (`vw·wp ≥ 0`). So `D(v)` is star-shaped
   around `v`: along any ray from `v`, the dead positions are a first stretch of the ray,
   or the whole ray. It contains the **dead cone** of `v`, the positions at 90° or more
   from every edge of `v` (no descending edge, R3).

   Example: `v = (0,0)` with neighbors `(4,0)`, `(0,3)`, `(−3,2)`. A beacon at `(3,2)` is
   in `D(v)` (steepest edge to `(4,0)`, `n = 12 < m = 16`); at `(6,3)` it is not
   (`24 ≥ 16`); at `(5,5)` it is (a tie); at `(−2,−5)` it is (dead cone).

   Consequence used by the kernel algorithm (§9): a vertex `v` that eliminates one
   candidate eliminates every candidate inside `D(v)`, so it is worth testing first.
   Details and measurements: [`research/vertex-kernel.md`](research/vertex-kernel.md).

5. **Where a directed kernel can be.** In a directed graph, a **sink part** is a strongly
   connected part (any two of its vertices reach each other along arcs) that no arc leaves.
   Every graph with a vertex has at least one. The vertex kernel lies inside the sink part
   when the graph has exactly one, and is empty when it has two or more.

   *Proof.* If `b` attracts every vertex, each vertex's path follows arcs to `b`, so every
   vertex reaches `b`. Nothing outside a sink part is reachable from inside it, so a vertex
   that every vertex reaches lies in every sink part: with two or more, there is none. With
   exactly one, `b` lies in it. ∎

   Example: the vertices `0 (0,0)`, `1 (4,0)`, `2 (8,0)` and the arcs `0→1`, `1→2`, `2→1`.
   The sink part is `{1, 2}`, and both of its vertices attract every vertex, so the vertex
   kernel is `{1, 2}`. Under beacon 0, vertex 1's only arc leads to 2, away from 0, so 1 is
   a dead vertex. With both arcs of each link instead, the whole graph is one part and the
   kernel is `{0, 1, 2}`, as for the undirected path. With only the arcs `1→0` and `1→2`,
   the parts `{0}` and `{2}` are both sink parts, so the kernel is empty.

**Cover.** A **cover** is a set of beacons `B` that together attract every vertex: each
vertex is in `A_V(b)` for some `b ∈ B` (the thesis's *cobertura por beacons*, in its vertex
variant). A **minimum cover** has the fewest beacons, and their number is the **cover
number**. Every vertex attracts itself, so the set of all vertices is a cover, and the
empty graph's minimum cover is empty. A graph can have several minimum covers: an
implementation returns one, and conformance checks only the cover number. Finding a
minimum cover is NP-hard (thesis, chapter 5, by a reduction from Set Cover), so the exact
algorithm (§9) is meant for small graphs. For large graphs, the **greedy cover** (§9)
computes only some attraction trees, except in components small enough for the exact
algorithm. Without a time limit its size is fixed, and conformance checks it. The
**attractors** of a vertex `v` are the beacons that attract it: the `b` with `v ∈ A_V(b)`.

6. **Components.** Attraction never leaves a component, so a minimum cover is the union of
   a minimum cover of each component, and the cover number is the sum of theirs.

7. **One beacon.** A component's cover number is 1 exactly when its component kernel is not
   empty: a beacon that attracts the whole component is in its kernel, by definition.

8. **Neighbors.** A beacon `b` attracts every vertex `u` with an arc `u→b` (an edge `u–b`,
   in an undirected graph).

   *Proof.* The direction `ub` points straight at `b`, so it passes P1 and no direction is
   steeper. Another out-neighbor `w` as steep would lie on the ray from `u` through `b`, so
   `w` would be inside the segment of `u` and `b`, or `b` inside that of `u` and `w`: M2
   excludes both. So the step from `u` follows `ub`, and P3 gives `n = m` (`t = 1`): `u`
   reaches `b`. ∎

9. **Bounds.** A connected undirected graph with `n ≥ 2` vertices has cover number at most
   `⌊n/2⌋` (thesis): color a spanning tree's vertices in two colors, adjacent vertices
   differing, and take the smaller color class. By result 8, each vertex of the other class
   is attracted by a neighbor in the tree.

   The bound is tight. In the thesis's **cut wheel**, `k` vertices on a circle are joined in
   a cycle, and each has a spoke to a vertex near the center, on its own ray (there is no
   center vertex). Each inner vertex is attracted only by itself and its rim vertex, so the
   cover number is `k`, half the vertices.

   A directed graph has no such bound. In an out-star, with arcs from a center to `n − 1`
   leaves, no arc leaves a leaf, so only the leaf itself attracts it: the cover number is
   `n − 1`.

## 7. Dimensions

| Works in any dimension | Planar only |
|---|---|
| The model, P1, P3, P2 (cosine form), the cone k-d tree (from 3D) | P2 tangent form, angular order |
| Paths, attraction forest, `F_b`, kernel by linear scan | Circular sorting of neighbors and binary-search algorithms |

A **neighbor index** answers the one question a steepest step asks of the geometry: at
vertex `u`, with beacon `b`, which neighbor is the steepest descent (P1 filter, P2
maximum), is there a tie, or does no neighbor descend? Every index gives the same answer;
they differ only in cost.

- **Linear scan**, any dimension: every neighbor, `O(deg u)`.
- **Circular order**, 2D: each vertex's neighbors are sorted once in angular order
  (below). Walking around the circle away from `ub`, the angle to `ub` grows in both
  directions, so the steepest neighbor is one of the two neighbors on either side of `ub`:
  the first neighbor not before `ub`, and the one before it. The order wraps around: past
  the last neighbor comes the first. A binary search finds them: `O(log deg u)`, then P1 on
  each and P2 between them. Every other neighbor is strictly less steep than one of the
  two, so the only possible tie is between them. Two neighbors cannot share a direction in
  a valid graph (one would lie on the other's edge, M2).
- **Cone k-d tree**, any dimension from 3 (below): each vertex's neighbors are grouped by
  the face of a cube around `u` and arranged as a k-d tree within each face. A step goes
  down toward `ub`, then back up, skipping every part proven strictly less steep than the
  steepest neighbor so far. Usually `O(log deg u)`, and `O(deg u)` at worst.
- **Precomputed**, any dimension: the step of every vertex toward every beacon, found once
  by one of the indexes above and stored. A step is then a lookup, `O(1)`. It holds `V²`
  steps for as long as the graph lives, and building it costs `V²` steps. It pays when
  many queries share steps, such as kernels or the trees of many beacons.

An index may **scan** a vertex with few neighbors instead of searching its structure: the
answer is the same, and below some degree the scan is faster. That degree, the **scan
out-degree**, is a constant of each implementation, chosen by measurement (C#:
`docs/CSHARP-API.md`, "Neighbor indexes"; Python: `docs/PYTHON-API.md`, "Neighbor
indexes"). In a directed graph, an index searches a vertex's out-neighbors, and `deg u` in
this section is its out-degree.

**Angular order.** Directions in the plane are ordered by their angle, counterclockwise
from the positive x axis, in `[0°, 360°)`. Two exact integer tests decide whether `pq`
comes before `pr` (degree 2):

1. **Half-plane.** The upper half (`y > 0`, or `y = 0` and `x > 0`: angles in
   `[0°, 180°)`) comes before the lower half (every other direction: `[180°, 360°)`).
2. **Cross product,** within the same half: `pq` comes before `pr` when `pq × pr > 0`
   (`pr` is counterclockwise from `pq`). `pq × pr = 0` means the same direction, since
   opposite directions are in different halves.

Example (`u = (0, 0)`, so each direction `uv` has the neighbor's own coordinates;
neighbors `(3, 0)`, `(2, 2)`, `(0, 2)`, `(−2, 1)` in angular order, all in the upper half):

- `b = (4, 3)`: `(3, 0) × (4, 3) = 9 > 0`, so `(3, 0)` comes before `ub`;
  `(2, 2) × (4, 3) = −2 < 0`, so `(2, 2)` comes after it. `ub` falls between them. Both
  pass P1 (`12 > 0`, `14 > 0`), and P2 (tangent form) gives `2·12 = 24 < 9·14 = 126`: the
  steepest neighbor is `(2, 2)`.
- `b = (4, −1)`: `ub` is in the lower half, after every neighbor. The two around it are
  the last, `(−2, 1)`, and, wrapping around, the first, `(3, 0)`. Only `(3, 0)` passes P1
  (`12 > 0`, while `(−2, 1)·(4, −1) = −9`), so it is the steepest neighbor.

**Cone k-d tree.** On the unit sphere around `u`, the steepest neighbor is the one whose
direction is closest to `ub` (P2 compares those angles). The tree cuts the space around `u`
into cones with planes through `u`, so every side test is the sign of an integer dot
product, which scaling a direction does not change.

*Faces.* The cube centered at `u` has `2d` faces. A direction `up` points through the face
of its largest component in absolute value, `upᵢ` (the lowest such axis `i` on ties), with
that component's sign `s`: face `(i, s)`. Every direction of face `(i, s)` has
`|upⱼ| ≤ s·upᵢ` for every axis `j`. Examples: `(4, 3, 2)` is on face `(x, +)`, `(1, −5, 2)`
on `(y, −)`, and `(−2, 1, 2)` ties between x and z, so it is on `(x, −)`.

*Face coordinates.* On face `(i, s)`, the face coordinate of `up` on an axis `j ≠ i` is
`upⱼ / (s·upᵢ)`, a number in `[−1, 1]`. Two directions of the same face are compared by
cross-multiplying, since both denominators are positive (degree 2):
`uvⱼ / (s·uvᵢ) < uwⱼ / (s·uwᵢ)` exactly when `uvⱼ·|uwᵢ| < uwⱼ·|uvᵢ|`.

*The tree.* Each vertex's neighbors are grouped by face. Within a face, they are sorted by
their face coordinate on the first axis `j ≠ i`, and the middle neighbor `w` (position
`⌊n/2⌋`, counting from 0) becomes the part's cut: the neighbors before it form the lower
part and those after it the upper part. Each of the two is arranged the same way on the
next axis (the axes `j ≠ i` in increasing order, cycling), while `w` stays in place, until
a part holds at most `K` neighbors: a **leaf**. `K` is a constant of the implementation. A
vertex that is scanned (above) needs no tree. The **cut** through `w` is the plane
through `u` of the directions with `w`'s face coordinate: `h·up = 0`, with
`h = |uwᵢ|·eⱼ − s·uwⱼ·eᵢ` (`eⱼ` is the unit vector of axis `j`). The lower part lies in
`h·up ≤ 0` and the upper part in `h·up ≥ 0`. Neighbors with `w`'s face coordinate may be on
either side: both sides are closed.

*The half-space test.* Let `v` be the steepest neighbor so far (`uv·ub > 0`). Every
direction `up` of the half-space `h·up ≥ 0`, bounded by a plane through `u`, is strictly
less steep than `uv` when

    h·ub < 0   and   (h·ub)² · |uv|² > |h|² · (|uv|²·|ub|² − (uv·ub)²)

The angle `φ` from `ub` to the half-space has `sin φ = |h·ub| / (|h|·|ub|)`, and the angle
`θ` from `ub` to `uv` has `sin² θ = (|uv|²·|ub|² − (uv·ub)²) / (|uv|²·|ub|²)`. Both are at
most 90° (`θ` is below 90° by P1), so `φ > θ` exactly when `sin φ > sin θ`, which the test
squares and multiplies out. The test is strict: a half-space that may hold a direction
exactly as steep as `uv` is still searched, so ties are never lost.

*The search.* A step searches the face of `ub` first, then every other face in order,
unless the half-space test rules out one of the face's bounding half-spaces: `s·upᵢ ≥ 0`
and, for each `j ≠ i`, `s·upᵢ − upⱼ ≥ 0` and `s·upᵢ + upⱼ ≥ 0`. Within a face, at each
part that is not a leaf it considers the cut's neighbor `w`, goes first to the side that
holds `ub` (the upper side when `h·ub ≥ 0`), and on the way back searches the other side
unless the half-space test rules that side out. At a leaf it considers every neighbor. Before any neighbor descends, nothing is ruled
out. The answer is the linear scan's: every skipped neighbor lies in a half-space proven
strictly less steep than a neighbor that was considered, so it is neither the steepest nor
tied with it.

Example (`u = (0, 0, 0)` and `b = (4, 3, 2)`, so `ub = (4, 3, 2)`, on face `(x, +)`).
Suppose the leaf of `ub` gives the steepest neighbor so far `v = (1, 1, 1)`: `|uv|² = 3`,
`uv·ub = 9` and `|uv|²·|ub|² − (uv·ub)² = 3·29 − 81 = 6`.

| Half-space | `h` | `h·ub` | Test | Result |
|---|---|---|---|---|
| `y ≤ 0` (a cut at `y = 0`) | `(0, −1, 0)` | `−3` | `9·3 = 27 > 1·6 = 6` | ruled out: 33.9° from `ub`, beyond `θ = 15.2°` |
| `−x ≥ 0`, bounding face `(x, −)` | `(−1, 0, 0)` | `−4` | `16·3 = 48 > 1·6 = 6` | ruled out |
| `y − x ≥ 0`, bounding face `(y, +)` | `(−1, 1, 0)` | `−1` | `1·3 = 3 < 2·6 = 12` | searched: 7.5° from `ub` |
| `z − x ≥ 0`, bounding face `(z, +)` | `(−1, 0, 1)` | `−2` | `4·3 = 12 = 2·6 = 12` | searched: `(1, 1, 1)` lies on this plane, so the face may hold a neighbor exactly as steep |

Faces `(y, +)` and `(z, +)` are searched because none of their other bounding half-spaces
is ruled out either.

## 8. Numeric representation

### 8.1 Precision and scaling

- A graph is created with a fixed number of decimal places `k`, chosen explicitly (there is
  no default). Allowed: `0 ≤ k ≤ 28` (the most decimals a C# `decimal` holds).
  Recommended maximum: 4.
- Every input coordinate must have at most `k` decimals; otherwise it is rejected.
- Coordinates are stored as integers: `X = value × 10ᵏ`. Scaling the whole picture by a
  positive constant changes no predicate result.
- Input type (C#): `decimal` only. `int` and `long` values convert to `decimal`
  implicitly and exactly. A caller with `double` or `float` data converts it explicitly
  (`(decimal)x`, which keeps 15 or 7 significant digits), so the conversion is visible.
- Outputs (C#) are `decimal`. A vertex coordinate is `X / 10ᵏ`, exactly. A dead point is
  an exact rational (§5); it is reported rounded to the nearest `decimal` at full
  precision (ties to even), and is exact whenever its decimal form fits.

### 8.2 Integer type and limits (C#)

- Stored type: `Int128`. Hard limit: `|X| ≤ 2¹²⁶ − 1` (≈ 8.5 × 10³⁷), so the difference of
  any two coordinates fits. Input beyond the limit is rejected when the vertex is added.
- The arithmetic is chosen once per query from `bits`, the bit length of the largest
  coordinate difference in the graph (largest `max − min` over the axes, tracked as
  vertices are added or moved; a removal leaves it as it was, an upper bound still). Every direction a predicate uses has components
  below `2^bits`. The query computes in `Int128` when the most demanding predicate it uses
  is safe, otherwise in `BigInteger`. Stored values never change.

| Predicate | Largest intermediate value | `Int128` safe when |
|---|---|---|
| P1, P3 | `d · 2^(2·bits)` | `bits ≤ 62` |
| P2 tangent form (2D) | `2^(4·bits + 2)` | `bits ≤ 31` |
| P2 cosine form (`d ≤ 5`) | `d³ · 2^(6·bits)` | `bits ≤ 20` (in general: `d³ · 2^(6·bits) ≤ 2¹²⁷`) |
| Angular order (2D, §7) | `2^(2·bits + 1)` | `bits ≤ 62` |
| Face coordinate order (cone k-d tree, §7) | `2^(2·bits)` | `bits ≤ 62` |
| Half-space test (cone k-d tree, §7) | `2·d² · 2^(6·bits)` | whenever the P2 cosine form is (`2·d² ≤ d³`) |

A 2D query uses the tangent form, so it runs in `Int128` when `bits ≤ 31`. A query in any
other dimension uses the cosine form. The circular index and the cone k-d tree build and
search in the arithmetic of the queries, which their own bounds always allow. In the
half-space test, a cut's normal `h` has components below `2^bits` (a face's bounding
normals have components 0 and ±1), so `|h·ub| < 2^(2·bits + 1)` and `|h|² < 2^(2·bits + 1)`.

In 2D, if every scaled coordinate lies within `±2³⁰`, every predicate runs in `Int128`.

- The `Int128` path runs in **checked** arithmetic: an overflow throws instead of wrapping.
- A **reference mode** forces `BigInteger` everywhere. It is internal (for tests), not a
  public option. Property tests compare both modes.
- Possible later optimization (TODO.md): a floating-point filter (double plus a proven error bound)
  in front of the exact evaluation. Ties and right angles always reach the exact path.

### 8.3 Python

Python integers are unbounded, so the Python implementation stores plain `int` values
(`value × 10ᵏ`) and needs no size tiers, bounds or checked mode. `0 ≤ k ≤ 28` still holds, so
a graph built in Python also loads in C#.

- Input (Python): `int`, `Decimal`, `str` (a decimal number, such as `"2.25"`) and `float`,
  read as `Decimal(repr(x))`, so `0.1` is the number as written, not its binary expansion.
  `bool` is rejected, though Python counts it as an integer. A coordinate with more than `k`
  decimals is rejected, as in every implementation.

- Outputs (Python): a vertex coordinate is a `Decimal`, `X / 10ᵏ` exactly. A dead point's
  coordinates are `Fraction`s: the exact rationals of §5, unrounded, as conformance stores
  them (`"16/17"`). Python cannot add a `Decimal` to a `Fraction`; one is converted first,
  for example `Fraction(d)` or `float(f)`.

## 9. Algorithms (reference complexities)

`V = |V|`, `E = |E|` (the number of arcs, in a directed graph), `Δ` = maximum out-degree.
Circular sorting costs `O(E log Δ)` once.

| Problem | Linear scan (any `d`) | 2D with circular sorting | From 3D with the cone k-d tree |
|---|---|---|---|
| `A_V(b)` | `O(E)` | `O(V(1 + log(E/V)))` | `O(E)`; typically `O(V(1 + log(E/V)))` |
| Vertex kernel | `O(VE)` | `O(V²(1 + log(E/V)))` | `O(VE)`; typically `O(V²(1 + log(E/V)))` |
| Is `b` in the vertex kernel? | `O(E)`, stops at the first failing vertex (§6, result 3) | `O(V(1 + log(E/V)))`, same early exit | `O(E)`; typically `O(V(1 + log(E/V)))`; same early exit |

From 3D on, the cone k-d tree (§7) costs `O(E log² Δ)` to build once (a sort at every level
of every vertex's tree). A step then costs about `O(log deg u)` when the neighbors'
directions are spread out, and `O(deg u)` at worst, like the linear scan. So the table's
last column has the linear scan's worst cases, which are proven, and typical costs, which
are measured, not proven. The tree's
constant factor grows with the dimension, so it pays off only at larger degrees: about
`d·(d + 1)` neighbors in the C# and the Python measurements (`docs/CSHARP-API.md`,
`docs/PYTHON-API.md`).

**Components.** Graph searches find the components, `O(V + E)` for all of them (following
arcs either way, in a directed graph: weak components, M4). A graph that no longer changes
may find them once and keep them: the component of each vertex, and the vertices of each
component, ascending, `2V` numbers in all. Listing a component then costs `O(|C|)`, and
telling whether the graph is connected `O(1)`. So the components (§6) cost `O(V + E)` on a
graph that may still change, found on each call, and nothing on one that keeps them. A directed graph also keeps the vertices
**reached by all** of each component, those that every vertex of it reaches: its sink part
when it has just one (§6, result 5), ascending, and none when it has two or more. They are
the kernel algorithm's candidates (below), found by its three searches run on each
component, `O(V + E)` in all, and take at most `V` more numbers. An undirected graph keeps
no more numbers: every vertex of a component reaches every other, so all its vertices are
reached by all.

**Kernel algorithm.** A disconnected graph with two or more vertices has an empty kernel,
which is checked first, by a graph search, `O(V + E)`, or from the kept components. A
directed graph then keeps as candidates only its sink part (§6, result 5): the kept one, or
one found by three graph searches, `O(V + E)` in all:

1. Search backward (along arcs reversed) from each vertex not found yet, until every
   vertex is found. If the graph has a single sink part, the start of the last search is
   in it. Some search starts in it (a vertex of the part is found only by a search from a
   start it reaches, which is in the part too), and that search finds every vertex, since
   every vertex reaches the part, so none starts after it.
2. Search backward from that start. If it does not reach every vertex, there are two or
   more sink parts, and the kernel is empty.
3. Search forward from it: the vertices found are the sink part, the candidates.

Every candidate then gets the early-exit test, and the vertices are tried in a
**move-to-front** order: start with the vertices sorted by out-degree, fewest first (their
dead zones are the largest), and whenever a vertex fails for a candidate, move it to the
front of the list (§6, result 4). The order changes only the number of tests, never the
result. Confirming a kernel vertex always needs all `V − 1` tests, so the bounds above do
not change; the order helps when the kernel is small or empty. A single test of whether
`b` is in the vertex kernel uses the same fewest-first order and needs no connectivity
check: the vertex closest to `b` among those with no path to it (in another component, or,
in a directed graph, with no path of arcs to `b`) cannot step closer, so the test already
fails. With kept components, the test fails at once when the graph has two or more
components, or, in a directed graph, when `b` is not reached by all: every vertex that `b`
attracts reaches `b` (§6, result 5).

**Component kernel algorithm.** Find the component `C` by a graph search,
`O(|C| + E_C)` (following arcs either way, in a directed graph), or read it from the kept
components, `O(|C|)`, with the vertices reached by all of it in a directed graph, then run
the same algorithm on `C` (candidates and witnesses from `C` only). Its cost follows the
component, not the graph: `O(|C|·E_C)` by linear scan. The single test of whether `b` is in
the kernel of its component fails at once, with kept components, when `b` is not reached by
all of its component.

**Cover algorithm.** Each component `C` gets a minimum cover of its own (§6, result 6):

1. **One beacon.** Test the component's kernel candidates in ascending order with the
   early-exit test (§6, result 3). The first that passes is a minimum cover (result 7).
2. **Attracted sets.** Otherwise compute `A_V(b)` for every vertex `b` of `C`, one attraction
   tree each: `O(|C|·E_C)` by linear scan. Keeping them takes `|C|²` bits, and as many for
   each vertex's attractors.
3. **Reductions**, repeated until none applies. The beacons they choose, with a minimum
   cover of what they leave, always make a minimum cover:
   - **Forced beacon.** A vertex still to cover with a single candidate attractor can only
     be covered by it: choose it, and its attracted vertices are covered.
   - **Dominated beacon.** When every vertex still to cover that the candidate `b` attracts
     is also attracted by another candidate `b'`, drop `b`: in any cover, `b'` can take its
     place. Of two candidates that attract the same such vertices, drop the larger id.
   - **Dominated vertex.** When every candidate attractor of a vertex `v` still to cover also
     attracts another such vertex `w`, set `w` aside: whatever covers `v` covers `w`. Of two
     vertices with the same candidate attractors, set aside the larger id.
4. **Parts.** Split the vertices still to cover into groups that share no candidate
   attractor. The cover numbers of the groups add up.
5. **Search**, for each part, by branch and bound. The best cover starts as the greedy one
   (each time, the candidate that attracts the most uncovered vertices, the smallest id on
   ties), pruned and swapped as in steps 5 and 6 of the greedy cover algorithm below, with
   the part's candidates as the pool and its vertices as the ones to cover. A node takes the uncovered vertex with the fewest candidate attractors left: every
   cover holds one of them, so it branches on each, those that attract the most uncovered
   vertices first, and each later branch leaves out the ones tried before it. A node is cut
   when its beacons and a lower bound on those still needed cannot beat the best cover. The
   lower bound is the larger of two:
   - **volume:** the uncovered vertices divided by the most of them one beacon attracts,
     rounded up;
   - **packing:** uncovered vertices that share no attractor, which need a beacon each,
     picked greedily, the vertices with the fewest attractors first.

   The search stops when the best cover meets the part's lower bound at the start.
6. **Result.** The chosen beacons and each part's cover. A lower bound on the cover number
   adds up the chosen beacons and each part's bound (its cover number, when its search
   finished), and is at least 2 when the component has no kernel vertex.

Example: in the cut wheel (§6, result 9), each inner vertex is attracted by itself and its
rim vertex, which attracts it and more, so every inner vertex is dropped as a beacon. Each
inner vertex is then left with a single attractor, its rim vertex, which is forced. The rim
is a minimum cover, found with no search.

The search is exponential in the worst case. An implementation may stop it after a time
limit, and report the best cover found with the lower bound.

**Greedy cover algorithm.** For graphs too large for the exact algorithm, each component gets
a cover of its own (§6, result 6), built from only some of its attraction trees, chosen as it
goes. The **pool** holds the beacons whose trees have been computed; it starts empty. A vertex
is **covered** once a chosen beacon attracts it. For a component `C` of `n` vertices, with
`k = 16`:

1. **Small components.** A component of at most 256 vertices gets the exact algorithm's
   cover, which tests its kernel first. The steps below are for larger components.
2. **One beacon.** Test the component's kernel candidates in ascending order with the
   early-exit test, as in step 1 of the exact algorithm. The first that passes is the cover,
   minimum (§6, result 7), and the steps below are skipped.
3. **Seeds.** Order the vertices of `C` by out-degree, fewest first, the smaller id first on
   ties. A vertex with few out-neighbors tends to have few attractors, so the hardest come
   first.
4. **Rounds**, while some vertex is uncovered:
   1. The **seed** is the first uncovered vertex in that order.
   2. Its candidates are the seed, its out-neighbors (each attracts it, §6, result 8) and
      `k` vertices drawn at random (below). Each candidate outside the pool joins it, and its
      tree is computed. A vertex drawn twice, or already in the pool, adds nothing.
   3. Choose the beacon of the pool that attracts the most uncovered vertices, the smallest
      id on ties, and cover its vertices. It covers at least one, since the seed is in the
      pool. A seed left uncovered is the seed of the next round too.
5. **Prune.** Walk the chosen beacons from the last chosen to the first, and remove each one
   whose vertices are all attracted by the other beacons left.
6. **Swaps.** Walk the pool in ascending id, and take each beacon `p` outside the cover at
   that point. Add `p` to the cover. Then walk the beacons of the cover that attract a vertex
   `p` attracts, in ascending id, and remove each one whose vertices are all attracted by the
   other beacons left, `p` among them. If two or more were removed, the cover keeps `p`, one
   beacon smaller at least; otherwise it goes back to what it was. Repeat the walk until one
   changes nothing.
7. **Result.** The beacons left. No single beacon covers `C`, so the lower bound is 2, or the
   number of vertices of `C` that no arc leaves, if larger: such a vertex is attracted only
   by itself.

An implementation may stop the small components' searches after a time limit, as in the exact
algorithm, and keep the best covers found, with their lower bounds. Without a limit, the
greedy cover's size and lower bound are fixed: the small components' covers are minimum, and
every step of the larger ones' is specified, so conformance checks the size and the lower
bound. Which minimum cover a small component gets is not fixed, as in the exact algorithm.

**Random draws.** Each component has its own SplitMix64 generator (Steele, Lea and Flood,
2014), starting at state 0. A draw advances the generator and takes the vertex at position
`z mod n` of the component's vertices in ascending id, where `z` is the output. All
arithmetic is modulo `2⁶⁴`, `⊕` is exclusive or, and `>>` a logical right shift:

```
state ← state + 0x9E3779B97F4A7C15
z ← state
z ← (z ⊕ (z >> 30)) · 0xBF58476D1CE4E5B9
z ← (z ⊕ (z >> 27)) · 0x94D049BB133111EB
z ← z ⊕ (z >> 31)
```

From state 0, the first three outputs are `0xE220A8397B1DCDAF`, `0x6E789E6AA1B965F4` and
`0x06C45D188009454F`.

**Cost.** The kernel test costs one step per vertex for a passing candidate, and usually a
few for a failing one, which stops at its first failing vertex. Each tree is computed at most
once, so the trees cost at most what the exact
algorithm's attracted sets cost, `O(|C|·E_C)` by linear scan. A swap walk reads each tree of
the pool about once, and each swap makes the cover smaller, so there are at most as many
walks as chosen beacons, plus one; two or three in practice. The pool stays small: on the
families measured, its trees add up to 13 to 150 times `|C|` vertices, a multiple that at
most doubled from 2,000 to 128,000 vertices
([`research/cover-heuristics.md`](research/cover-heuristics.md)). The swaps need the pool's
trees, so they are kept until the end.

## 10. Relation to the thesis

The thesis, *Cobertura por Beacons en Gráficas Geométricas* (UNAM, 2017), is in UNAM's
university repository: [ru.dgb.unam.mx/items/b44ba5a9-7e0f-4080-9e20-f588691a2391](https://ru.dgb.unam.mx/items/b44ba5a9-7e0f-4080-9e20-f588691a2391).

| Thesis | This spec |
|---|---|
| `b ∈ H^u_{uv}` | `t ≤ 0` (P3) |
| `b ∈ B_{uv}` (band) | `0 < t < 1` |
| `b ∈ H^v_{uv}` | `t ≥ 1` |
| `∠uvb ≥ 90°` | `vb·vu ≤ 0` |
| Greedy direction (strictly smallest angle) | the steepest direction: P1 filter + P2 maximum, unique (R2) |
| Monotone greedy displacement | steepest steps: R1 + P1 + P2 + P3 |
| Punto muerto | dead vertex or dead point |
| `A_V`, `E_b`, `F_b`, `T_b` | same symbols (Section 6) |
| `K_V` | vertex kernel (Section 6) |
| Cobertura por Beacons, variante de vértices | minimum cover (Section 6); *cubrir* is attract |

**Beyond the thesis:**

- The early-exit kernel test (§6, result 3), a consequence of the forest theorem. The
  thesis computes `|A_V(b)|` for every `b` instead.
- Dead zones (§6, result 4) and the move-to-front order of the kernel algorithm (§9).
- Directed graphs (§2, M1): arcs, validity by segments (M2), steps along the arcs that
  leave a vertex (§4), and where a directed kernel can be (§6, result 5). The thesis
  treats undirected graphs only.
- Covers (§6, results 6 to 9; §9): the exact algorithm, by reductions and branch and bound
  (the thesis proves the problem NP-hard, and the bounds), the greedy algorithm for large
  graphs, and that the `⌊n/2⌋` bound does not hold for directed graphs.

## 11. Open questions

Remaining open items are listed in [`TODO.md`](../TODO.md).
