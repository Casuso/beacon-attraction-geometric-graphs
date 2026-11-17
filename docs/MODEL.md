# Beacon Attraction Model — Specification

**Spec version:** 0.1 (draft)
**Status:** agreed in design discussions; open edge cases are tracked in [`TODO.md`](../TODO.md).

This document is the language-neutral reference for every implementation in this
repository (C# first, Python later, possibly Rust). Each implementation states the spec
version it implements and must pass the shared conformance suite in `conformance/`.
When behavior changes, this document changes first.

The model follows the author's MSc thesis, *Cobertura por Beacons en Gráficas
Geométricas* (UNAM, 2017), restated with vector algebra instead of half-plane case
analysis. Section 10 maps the two notations.

---

## 1. Scope

The library answers, for a geometric graph:

- **Attraction:** where does every vertex end up when a single beacon is active? Which
  vertices are attracted?
- **Kernel:** which vertices attract every vertex of the graph on their own?
- *(Later)* **Coverage:** small sets of beacons that together attract every vertex.

The scope is **vertex attraction** only. Attraction of edges (whether every interior point
of an edge reaches the beacon), the sets `A_E(b)` and `A(b)`, and the kernel `K(G)` are out
of scope for now; see `TODO.md`.

Routing problems are out of scope.

## 2. Domain

**M1. Graph.** `G = (V, E)` is a simple, undirected graph: no loops, no parallel edges.
Each vertex is a point in ℚᵈ. Each edge is the closed straight segment between its
endpoints. The core is dimension-agnostic; the plane (`d = 2`) is the primary case.

**M2. Validity.** A graph is valid when:

1. **Distinct positions:** no two vertices share a position.
2. **No vertex inside an edge:** no vertex lies in the interior of an edge it is not an
   endpoint of. Vertex `w` lies in the interior of edge `uv` exactly when, with
   `r = v − u` and `s = w − u`:
   - `w` is collinear with `u` and `v`: `r × s = 0` in 2D, or `|r|²·|s|² = (r·s)²` in any
     dimension (equivalently, every 2×2 minor `rᵢsⱼ − rⱼsᵢ` is zero, which needs only
     products of two coordinates); and
   - `w` is strictly between them: `0 < s·r < r·r`.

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
the graph is left unchanged, so a graph is always valid. Edges are never split
automatically.

| Operation | Checks | Cost |
|---|---|---|
| Add vertex `w` | precision; `w` against every position; `w` against every edge | `O(V + E)` |
| Add edge `uv` | self-loop; every vertex against `uv` | `O(V)` |
| Move vertex `w` | as adding `w`, plus every vertex against each edge at `w` | `O(V + E + deg(w)·V)` |
| Remove edge | none: removing an edge cannot create a violation | `O(deg)` |

Adding an edge that already exists (in either order) and removing an edge that does not
exist are not errors: they change nothing, and the operation reports that nothing changed,
like adding to or removing from a set.

A vertex whose coordinates exceed the precision is rejected for that reason alone (its
position cannot be represented), and a self-loop is rejected without further checks.
Building a graph of `V` vertices and `E` edges this way costs `O(V·E)` in total.
Implementations may use any index to find candidate vertices and edges faster, as long
as every decision is made by the exact tests above.

Validation can be disabled for trusted input. That skips the geometric checks (distinct
positions, no vertex inside an edge), and results on a graph that breaks them are
unspecified. Two checks always run: the precision and size of every coordinate (it must
be stored exactly) and self-loops (cheap, and a self-loop would corrupt the neighbor
lists). Existing edges are always detected, since that decides whether anything changes.

**Degenerate graphs** need no special cases. The empty graph has an empty kernel. A single
vertex `v` is its own vertex kernel, `{v}`. Two or more vertices with no edges form a disconnected
graph, so its kernel is empty (M4).

**M3. Crossings.** Edges may cross. A crossing point is **not** a junction: an object on
an edge passes straight through it.

**M4. Disconnected graphs** are allowed. Attraction never leaves a connected component,
so the kernel of a disconnected graph is empty.

**M5. Beacon.** A beacon is a vertex `b ∈ V`. One beacon is active at a time.

**M6. Object.** A memoryless, momentum-free point located either at a vertex or in the
interior of an edge.

## 3. Principle

> An object moves, among the directions available to it, in the direction along which its
> distance to the beacon decreases fastest. It moves only while that rate is strictly
> positive. It has no memory and no momentum.

For an object at `p` moving along a unit direction `r̂`, the distance to `b` changes at
rate `−cos θ`, where `θ = ∠(r̂, b − p)`. Fastest descent is therefore smallest angle.

## 4. Rules

**Available directions.** At a vertex `u`: one direction toward each neighbor. At an
interior point of edge `uv`: exactly two directions, toward `u` and toward `v`.

| Rule | Statement |
|---|---|
| **R1** Greedy first, monotone second | At a vertex, the object commits to the steepest available direction, even if that edge leads to a dead point inside it while a less steep edge would have reached `b`. |
| **R2** Tie means stuck | If two or more available directions are equally steepest, there is no greedy direction and the object does not move. |
| **R3** Zero rate means stuck | If the steepest available direction has `θ ≥ 90°`, the object does not move. |
| **R4** Edge interiors | An interior point moves toward the endpoint with `θ < 90°`. It stays put only at the foot of the perpendicular from `b`. |
| **R5** Re-evaluation | On arriving at a vertex, the object applies the rules again from scratch. |
| **R6** Stopping inside an edge | An object that leaves `u` along `uv` and stops at the foot of the perpendicular stays there (R4: both directions have `θ = 90°`). |
| **R7** Absorption | An object at `b` stays there. An object starting at `b` is attracted. |
| **R8** Neighborhood of `b` *(consequence)* | Every edge incident to `b`, and every neighbor of `b`, is attracted. |
| **R9** Closed boundary *(consequence)* | If `∠uvb = 90°` exactly, the interior points of `uv` reach `v`. |

**Termination.** The distance to `b` strictly decreases from vertex to vertex, so every
trajectory is a finite simple path. Every object ends in exactly one of three places:
at `b`, at a dead vertex, or at a dead point inside an edge.

## 5. Predicates

All decisions reduce to three exact predicates. For an object at `p`:

- `g = b − p` is the direction toward the beacon;
- `r = q − p` is the direction of a possible move toward `q`.

Neither vector is normalized.

### P1. Does moving along `r` decrease the distance?

```
r · g > 0
```

**Why.** Moving to `p + s·r` gives squared distance `D(s) = |g|² − 2s(r·g) + s²|r|²`, whose
slope at `s = 0` is `−2(r·g)`. Geometrically, `r·g = |r||g|cos θ`, which is positive exactly
when `θ < 90°`.

### P2. Is `r₁` strictly steeper than `r₂`?

P2 is defined only for candidates that pass P1 (`r₁·g > 0` and `r₂·g > 0`). Without that
filter, squaring loses the sign and a direction pointing straight away from `b` would win.
P2 is a strict weak order (transitive, with transitive ties), so a single linear scan that
keeps the current best and a tie flag finds the greedy direction.

**Meaning:** `∠(r₁, g) < ∠(r₂, g)`. Two exact forms implement it:

| Form | Dimension | Test (`r₁` steeper ⇔ …) | Degree |
|---|---|---|---|
| Tangent | 2 only | `|r₁ × g|·(r₂·g) < |r₂ × g|·(r₁·g)`, with `r × g = rₓg_y − r_yg_x` | 4 |
| Cosine | any | `(r₁·g)²·|r₂|² > (r₂·g)²·|r₁|²` | 6 |

Equality in either form is an exact tie (R2). Implementations must use the tangent form in
2D and the cosine form otherwise. Tests check that both forms agree on every 2D input.

### P3. Where does an edge take you?

For an edge from `u` to `v`, project `b` onto the line through them:

```
t = ((b − u)·(v − u)) / |v − u|²        foot of the perpendicular: f = u + t(v − u)
```

| `t` | Interior points of `uv` |
|---|---|
| `t ≤ 0` | reach `u` |
| `0 < t < 1` | stop at the dead point `f` |
| `t ≥ 1` | reach `v` |

An object leaving vertex `u` along its greedy edge `uv` has `t > 0` (by P1). It reaches
`v` if `t ≥ 1`, and otherwise stops at `f`.

**Exact form.** `t` explains the geometry, but it is never computed as a fraction. With the
integers `n = (b − u)·(v − u)` and `m = |v − u|²` (`m > 0`):

| Integer test | Same as | Interior points of `uv` |
|---|---|---|
| `n ≤ 0` | `t ≤ 0` | reach `u` |
| `0 < n < m` | `0 < t < 1` | stop at `f` |
| `n ≥ m` | `t ≥ 1` | reach `v` |

The dead point is the exact rational point `f = (m·u + n·(v − u)) / m`: integer
numerators over one common denominator. Example: `u = (0,0)`, `v = (4,1)`, `b = (1,0)`
gives `n = 4`, `m = 17`, so `0 < 4 < 17` and `f = (16, 4)/17`.

`t` is not part of any result. It depends on the orientation of the edge (reversing it
turns `t` into `1 − t`), while the dead point does not.

P1 and P3 are the same parabola `D(s)`: P1 is its slope at the start, and `t` is the
location of its minimum.

## 6. Ends, paths, attraction trees, kernel

**End.** An object that starts at a vertex under beacon `b` follows greedy steps until it
stops. Where it stops is its **end**, one of:

| End | Meaning |
|---|---|
| `beacon` | it reaches `b` (the vertex is **attracted**) |
| `dead_vertex` | it stops at a vertex, with reason `tie` (R2) or `no_descent` (R3) |
| `dead_point` | it stops inside an edge, at an exact rational point (P3) |

**Path.** The path of vertex `v` is read **from its end back to `v`**, like a branch of an
attraction tree read from the root: first the end, then the vertices the object visits, in
reverse order, ending with `v`. A `beacon` or `dead_vertex` end is itself a vertex and is
not repeated; after a `dead_point` end comes the vertex the object left to slide into it.
So the direction of travel into a dead point is given by the vertex that follows it, and
the dead point's edge is always written with the smaller vertex id first.

Example: edge `{0, 1}` with `v0 = (0,0)`, `v1 = (4,1)`, beacon `b = (1,0)`. If each vertex's
only move is along this edge, the path of `v0` is `dead_point {0, 1}, 0` and the path of
`v1` is `dead_point {0, 1}, 1`, both at `(16/17, 4/17)`: `v0` slid from 0, `v1` from 1.

**Attraction trees.** Vertices with the same end form one **attraction tree**. Its root
is the end: the vertex `b`, the dead vertex, or the dead point. Its other nodes are
vertices, and the parent of a vertex is the next vertex on its path (or the root, when the
path ends there). A dead point is identified by its edge, so only the two endpoints of that
edge can slide into it: a dead-point root has one or two children. Two dead points at the
same coordinates on different (crossing) edges are different ends (M3). The path of a
vertex is the branch of its tree from the root down to it.

**Attraction forest.** The attraction trees of `b`, one per distinct end, cover every
vertex exactly once. The tree of `b` comes first; the order of the others is not
specified.

Example (beacon `0`; vertices `0 (0,0)`, `1 (2,0)`, `2 (4,1)`, `3 (−2,4)`, `4 (2,4)`,
`5 (−4,6)`, `6 (6,−4)`, `7 (8,−2)`; edges `{0,1} {1,2} {3,4} {5,3} {6,7}`):

```
 beacon 0          dead_point (0,4) on (3,4)      dead_vertex 6 (no_descent)
   0                 ✕                              6
   └─ 1              ├─ 3                           └─ 7
      └─ 2           │  └─ 5
                     └─ 4
```

The path of `5` is `dead_point {3, 4} at (0, 4), 3, 5`: vertex 5 moves to 3, which slides
into edge `{3, 4}`. The path of `2` is `beacon 0, 1, 2`.

The attraction forest is the structure of `F_b` (thesis): its trees are the trees of
`F_b` with their edges reversed, except that the trees of `F_b` whose roots slide into the
same dead point are joined under that point.

| Symbol or name | Definition |
|---|---|
| `A_V(b)` | vertices whose end is `beacon` (including `b` itself): the vertices of the tree of `b` |
| `F_b` | spanning subgraph of edges that are monotone-greedy in some direction |
| `T_b` | the tree of `F_b` containing `b` |
| **vertex kernel** | `{b : A_V(b) = V}` |
| **component kernel** of a connected component `C` | `{b ∈ C : A_V(b) = C}` |

**Component kernels.** An object only moves along edges, so attraction never leaves a
connected component: `A_V(b) ⊆ C` for `b ∈ C`. Within `C` everything behaves as if `C` were
a graph of its own (crossings with other components' edges are pass-through, M3, and a
subgraph of a valid graph is valid). So the component kernel of `C` is the vertex kernel of that subgraph, and
the results below hold for it with `C` in place of `V`. In a connected graph, the vertex
kernel is the component kernel of `V`; a disconnected graph has an empty vertex kernel,
while its components can have non-empty kernels. Example: two separate triangles have an
empty vertex kernel, and each triangle can be its own component kernel.

Thesis results that implementations rely on, and that property tests check:

1. `F_b` is a forest, with at most one outgoing greedy edge per vertex.
2. `A_V(b) = V(T_b)`.

The tree of `b` in the attraction forest is `T_b` with its edges reversed.

A consequence used to compute the kernel (not stated in the thesis):

3. `b` is in the vertex kernel ⇔ every vertex `v ≠ b` has a greedy step that reaches its neighbor (it is
   neither a dead vertex nor stops at a dead point).

   *Proof.* In `F_b` every vertex has at most one outgoing edge, and each tree has exactly
   one vertex without one (its root), so the number of trees equals the number of vertices
   without an outgoing edge. `b` has none. If it is the only one, `F_b` is a single tree,
   which is `T_b`, so `A_V(b) = V` by result 2. Conversely, if `A_V(b) = V`, every `v ≠ b`
   moves along its path toward `b`, so its first greedy step reaches a neighbor.

   Testing `b` can therefore stop at the first vertex that fails, without building any
   tree. Example (MODEL.md §6 forest example, `b = 0`): vertex 1 steps to 0, vertex 2 to 1,
   vertex 3 stops at a dead point on `(3, 4)`, so 0 is not in the vertex kernel and vertices 4–7 are never
   examined.

4. **Dead zones.** The dead zone `D(v)` of a vertex `v` is the set of positions `x ≠ v`
   such that the first greedy step of `v` fails when the beacon is at `x`. Then the
   vertex kernel is `{ b : b ∉ D(v) for every vertex v ≠ b }`.

   *Proof.* By result 3, `b` is in the vertex kernel exactly when no `v ≠ b` fails its first step under
   `b`, that is, when `b ∉ D(v)` for every `v ≠ b`. ∎

   The shape of `D(v)` follows from R1–R3 and P3. Outside `D(v)` the positions form one
   convex piece per edge `vw`: those where `vw` is strictly steepest and that are not short
   of the perpendicular through `w` (`(x − w)·(w − v) ≥ 0`). So `D(v)` is star-shaped
   around `v`: along any ray from `v`, the dead positions are a first stretch of the ray,
   or the whole ray. It contains the **dead cone** of `v`, the positions at 90° or more
   from every edge of `v` (no descending edge, R3).

   Example: `v = (0,0)` with neighbors `(4,0)`, `(0,3)`, `(−3,2)`. A beacon at `(3,2)` is
   in `D(v)` (steepest edge to `(4,0)`, `n = 12 < m = 16`); at `(6,3)` it is not
   (`24 ≥ 16`); at `(5,5)` it is (a tie); at `(−2,−5)` it is (dead cone).

   Consequence used by the kernel algorithm (§9): a vertex `v` that eliminates one
   candidate eliminates every candidate inside `D(v)`, so it is worth testing first.
   Details and measurements: [`research/vertex-kernel.md`](research/vertex-kernel.md).

## 7. Dimensions

| Works in any dimension | Planar only |
|---|---|
| The model, P1, P3, P2 (cosine form) | P2 tangent form |
| Paths, attraction forest, `F_b`, kernel by linear scan | Circular sorting of neighbors and binary-search algorithms |

Acceleration structures sit behind a **neighbor index** abstraction (linear scan in any
dimension; circular-sorted in 2D; a 3D convex-hull index is a future option). The exact
interface is decided during class design.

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
- The arithmetic is chosen once per query from `b`, the bit length of the largest
  coordinate difference in the graph (largest `max − min` over the axes, tracked as
  vertices are added or moved). Every difference vector a predicate uses has components
  below `2ᵇ`. The query computes in `Int128` when the most demanding predicate it uses is
  safe, otherwise in `BigInteger`. Stored values never change.

| Predicate | Largest intermediate value | `Int128` safe when |
|---|---|---|
| P1, P3 | `d · 2²ᵇ` | `b ≤ 62` |
| P2 tangent form (2D) | `2⁴ᵇ⁺²` | `b ≤ 31` |
| P2 cosine form (`d ≤ 5`) | `d³ · 2⁶ᵇ` | `b ≤ 20` (in general: `d³ · 2⁶ᵇ ≤ 2¹²⁷`) |

A 2D query uses the tangent form, so it runs in `Int128` when `b ≤ 31`. A query in any
other dimension uses the cosine form.

In 2D, if every scaled coordinate lies within `±2³⁰`, every predicate runs in `Int128`.

- The `Int128` path runs in **checked** arithmetic: an overflow throws instead of wrapping.
- A **reference mode** forces `BigInteger` everywhere. It is internal (for tests), not a
  public option. Property tests compare both modes.
- Planned later optimization: a floating-point filter (double plus a proven error bound)
  in front of the exact evaluation. Ties and right angles always reach the exact path.

### 8.3 Python (later)

Python integers are unbounded, so the Python implementation stores plain `int` values
(`value × 10ᵏ`) and needs no size tiers, bounds or checked mode. `float` input is read as
`Decimal(repr(x))`.

## 9. Algorithms (reference complexities)

`V = |V|`, `E = |E|`, `Δ` = maximum degree. Circular sorting costs `O(E log Δ)` once.

| Problem | Linear scan (any `d`) | 2D with circular sorting |
|---|---|---|
| `A_V(b)` | `O(E)` | `O(V(1 + log(E/V)))` |
| Vertex kernel | `O(VE)` | `O(V²(1 + log(E/V)))` |
| Is `b` in the vertex kernel? | `O(E)`, stops at the first failing vertex (§6, result 3) | `O(V(1 + log(E/V)))`, same early exit |

**Kernel algorithm.** A disconnected graph with two or more vertices has an empty kernel,
which is checked first in `O(V + E)`. Otherwise every candidate gets the early-exit test,
and the vertices are tried in a **move-to-front** order: start with the vertices sorted by
number of edges, fewest first (their dead zones are the largest), and whenever a vertex
fails for a candidate, move it to the front of the list (§6, result 4). The order changes
only the number of tests, never the result. Confirming a kernel vertex always needs all
`V − 1` tests, so the bounds above do not change; the order helps when the kernel is
small or empty. A single test of whether `b` is in the vertex kernel uses the fewest-edges-first order and needs no
connectivity check: in a disconnected graph, the vertex of another component closest to `b`
cannot step closer, so the test already fails.

**Component kernel algorithm.** Find the component `C` by a breadth-first search,
`O(|C| + E_C)`, then run the same algorithm on `C` (witnesses from `C` only). Its cost
follows the component, not the graph: `O(|C|·E_C)` by linear scan.

## 10. Correspondence with the thesis

| Thesis | This spec |
|---|---|
| `b ∈ H^u_{uv}` | `t ≤ 0` (P3) |
| `b ∈ B_{uv}` (band) | `0 < t < 1` |
| `b ∈ H^v_{uv}` | `t ≥ 1` |
| `∠uvb ≥ 90°` | `(b − v)·(u − v) ≤ 0` |
| Greedy direction (strictly smallest angle) | P1 filter + P2 maximum, unique (R2) |
| Monotone greedy displacement | R1 + P1 + P2 + P3 |
| Punto muerto | dead vertex or dead point |
| Edges reaching `u`: `v ∈ H^u_{ub}` | `(v − u)·(b − u) ≤ 0` |
| `A_V`, `E_b`, `F_b`, `T_b` | same symbols (Section 6) |
| `K_V` | vertex kernel (Section 6) |
| `A_E`, `A`, `K` (edge attraction) | out of scope for now (Section 1) |

**Corrections to the thesis:**

- The Chapter 4 conjecture (circular sorting in `O(E log(E/V))`) is false: a star graph is
  a counterexample. The tight bound is `O(E log Δ) ⊆ O(E log V)`.
- Binary-search bounds should read `O(V(1 + log(E/V)))`.

**Additions to the thesis:**

- The early-exit kernel test (§6, result 3), a consequence of the forest theorem. The
  thesis computes `|A_V(b)|` for every `b` instead.
- Dead zones (§6, result 4) and the move-to-front order of the kernel algorithm (§9).

## 11. Open questions

Remaining open items, such as crossings treated as junctions or automatic edge
splitting, are listed in [`TODO.md`](../TODO.md).
