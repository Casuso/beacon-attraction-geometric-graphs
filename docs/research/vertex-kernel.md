# Vertex kernel: can it be computed faster?

Research note, November 2026. It is not part of the specification.

**Decision (November 2026).** Adopted: the move-to-front order (MODEL.md §9) and dead
zones as result 4 of MODEL.md §6. Not adopted: the witness-side search of section 6 and
the range-searching structures of section 5.

## The question

The vertex kernel is the set of vertices that attract every vertex. Today it is
computed by testing every candidate beacon against every other vertex, in
`O(V²(1 + log(E/V)))` time in 2D (MODEL.md §9). Can that bound be lowered? Three ideas
were on the table:

1. Use what is known about one candidate to decide another.
2. Use a spatial data structure to discard candidates globally.
3. For each vertex, precompute the half-space with no edges: a beacon there cannot
   attract it.

Every claim below carries one of these marks:

| Mark | Meaning |
|---|---|
| **[Proved]** | A proof is given in this note. |
| **[Checked]** | Verified by the scripts in `tools/research/`, with exact arithmetic, against the reference implementation. |
| **[Known]** | A published result, cited in section 9. |
| **[Measured]** | Observed in the measurements of section 6. Not proved. |
| **[Open]** | Not established. |

## 1. Summary

The short answer: **yes, the bound can be lowered in theory, for every graph that is not
dense, and there is a practical algorithm that is much faster on the graphs where today's
test is slowest.**

- **One object answers the three ideas: the dead zone.** Every vertex `v` has a region,
  its dead zone, where a beacon leaves `v` stuck at its first step. The kernel is exactly
  the set of vertices that lie in no other vertex's dead zone (sections 2 and 3).
  **[Proved, Checked]**
- **Idea 3 is right, with a correction.** The beacons that certainly fail are those at
  90° or more from *every* edge of `v` (the dead cone), which is a smaller region than a
  half-plane with no edges. In sparse graphs the dead cones alone eliminate every
  candidate. In triangulations they eliminate none (section 4.1). **[Proved, Measured]**
- **Idea 1: not directly.** Whether a vertex is in the kernel says nothing about its
  neighbors. What carries over is the witness: one stuck vertex eliminates every
  candidate in its dead zone. In sparse graphs 2 to 8 witnesses eliminate everybody
  (section 4.2). **[Checked, Measured]**
- **Idea 2 is the one that lowers the bound.** With known data structures the kernel
  takes about `V·√E` time with linear space, and about `(V·E)^(2/3)` with more space:
  `V^1.5` and `V^(4/3)` for sparse graphs, against `V²` today (section 5). They are
  heavy, and I do not recommend implementing them. **[Known techniques, applied here]**
- **Large kernels are common, and they are today's slow case [Measured].** A king's grid
  keeps every vertex in the kernel and a Delaunay triangulation about 65%, at every size
  up to 16,000 vertices. Testing candidates one by one is then quadratic in any order:
  52 million pair tests for a Delaunay triangulation with 8,000 vertices.
- **A witness-side search with a k-d tree avoids that cost [Measured].** On the same
  graph it needs 43 thousand pair tests and 1.7 million tree steps. Its cost grows as
  `V^1.1` where today's grows as `V^2.0` (section 6).
- **When the kernel is empty, the order of the witnesses decides the cost [Measured].**
  Moving each successful witness to the front brings the cost down from as many as 730
  pair tests for each candidate to fewer than 2.

Recommendation (section 8): change the witness order now, which is a few lines of code
and works in any dimension; add the witness-side search to the 2D frozen copy later;
leave the theoretical data structures out.

## 2. The dead zone of a vertex

### 2.1 Terms

- A **candidate** is a vertex `b` being tested for membership in the kernel.
- A **witness** against `b` is a vertex `v ≠ b` whose first steepest step fails under `b`:
  `v` is a dead vertex, or it stops at a dead point inside its steepest edge. By result 3
  of MODEL.md §6, `b` is in the vertex kernel exactly when it has no witness.
- A **pair test** decides whether one vertex `v` is a witness against one candidate `b`.
  It costs `O(deg v)` by linear scan, or `O(log deg v)` in 2D with the circular order.

### 2.2 Definition and theorem

The **dead zone** `D(v)` of a vertex `v` is the set of positions `p ≠ v`, anywhere in the
plane or in space, such that the first steepest step of `v` fails when a beacon is at `p`.

**Theorem 1 [Proved].** Let `v` have at least one edge, and let `p ≠ v`. The first step
of `v` under a beacon at `p` succeeds if and only if some neighbor `w` satisfies both
conditions (directions as in MODEL.md: `vw = w − v`):

- **(a)** `w` is strictly steepest: the angle between `vw` and `vp` is strictly smaller
  than the angle between `vu` and `vp`, for every other neighbor `u`.
- **(b)** `p` is not short of the perpendicular through `w`: `vw·wp ≥ 0`.

*Proof.* By rules R1–R3, the step is taken along the edge that is strictly steepest among
those that pass P1 (`vw·vp > 0`). If none passes P1, or two tie, `v` is a dead vertex. By
P3, the step along `vw` reaches `w` when `n ≥ m`, that is, `vp·vw ≥ |vw|²`, which is the
same inequality as (b), since `vp − vw = wp`. Conversely, (b) gives `vw·vp ≥ |vw|² > 0`,
so `w` passes P1. An edge that fails P1 makes an angle of 90° or more with `vp`, so
"strictly steepest among all edges" and "strictly steepest among those that pass P1"
agree. ∎

So the positions outside the dead zone form one **piece** per edge of `v`:

```
Q(v, w) = { p : conditions (a) and (b) hold for w }
```

Three properties follow **[Proved]**:

1. **The pieces of one vertex are disjoint.** Two neighbors cannot both be strictly
   steepest.
2. **Each piece is convex, in any dimension.** Condition (b) is a half-space. Condition
   (a), for one other neighbor `u`, is `(vw/|vw| − vu/|vu|)·vp > 0`: a half-space
   through `v`.
3. **The dead zone is star-shaped around `v`.** Along a ray from `v` the direction of `vp`
   does not change, so the steepest edge does not change. Either no edge is strictly
   steepest and the whole ray is dead, or the dead positions are those with
   `|vp|·cos θ < |vw|`: the first stretch of the ray. In words: *in every direction, a
   beacon has to be far enough from `v`.*

**[Checked]** On 5,090 random valid graphs (78,640 witness–candidate pairs), three
implementations agree on every pair: the reference of MODEL.md, an integer linear scan,
and the geometric form of section 2.3. Property 3 held on 14,440 rays.

### 2.3 The shape in 2D

Sort the neighbors of `v` by angle. Two consecutive neighbors `w_i` and `w_{i+1}` bound a
**sector** of angle `γ`. Inside that sector **[Proved]**, from Theorem 1:

| Part of the sector | Dead positions |
|---|---|
| On the bisector | all of them (a tie when `γ < 180°`, no descending edge otherwise) |
| Between `w_i` and the bisector | those short of the perpendicular through `w_i` |
| Between the bisector and `w_{i+1}` | those short of the perpendicular through `w_{i+1}` |

This gives three cases:

- **Narrow sector (`γ < 180°`).** The dead part is two right triangles, `v w_i c` and
  `v w_{i+1} c′`, where `c` and `c′` lie on the bisector at distances `|vw_i| / cos(γ/2)`
  and `|vw_{i+1}| / cos(γ/2)` from `v`. The rest of the bisector is also dead: the
  **tie ray**.
- **Wide sector (`γ ≥ 180°`).** The dead part is unbounded: the sector minus the two
  half-planes beyond `w_i` and `w_{i+1}`. It contains the dead cone of section 4.1.
- **A single edge.** The dead zone is the open half-plane short of the perpendicular
  through the only neighbor.

**Tie rays rarely matter [Proved].** A beacon at an integer point `b` can tie two edges
`vw_i` and `vw_j` only if `|vw_i|²·|vw_j|²` is a perfect square. A tie means
`(vw_i·vb)·|vw_j| = (vw_j·vb)·|vw_i|` with both dot products positive integers, so
`|vw_j| / |vw_i|` is rational. In every other case the bisector has an irrational slope and
no vertex can lie on it. The same holds for scaled decimal coordinates.

### 2.4 A worked example

`v = (0,0)` with neighbors `w₁ = (4,0)`, `w₂ = (0,3)` and `w₃ = (−3,2)`.

![The dead zone of a vertex with three edges](figures/dead-zone.svg)

*Figure 1. The dead zone of `v`, computed by the prototype. The sectors `w₁–w₂` (90°) and
`w₂–w₃` (56.3°) are narrow: two triangles each, and a tie ray. The sector `w₃–w₁`
(213.7°) is wide: its dead part is unbounded and contains the dead cone.*

| Beacon `b` | Steepest edge (`vw·vb` divided by `|vw|`) | P3: `n` against `m` | Result |
|---|---|---|---|
| `(3, 2)` | `w₁`: 12/4 = 3, against `w₂`: 6/3 = 2 | `12 < 16` | dead: short of the perpendicular |
| `(6, 3)` | `w₁`: 24/4 = 6, against `w₂`: 9/3 = 3 | `24 ≥ 16` | safe |
| `(5, 5)` | `w₁`: 20/4 = 5 and `w₂`: 15/3 = 5 | | dead: a tie |
| `(−2, −5)` | none: `vw·vb` is −8, −15 and −4 | | dead: in the dead cone |
| `(−4, −2)` | `w₃`: `vw·vb = 8` (the only positive one) | `8 < 13` | dead: short of the perpendicular |
| `(−5, −1)` | `w₃`: `vw·vb = 13` | `13 ≥ 13` | safe: exactly on the perpendicular (R9) |

The tie ray of `w₁–w₂` is the diagonal `y = x`: `|vw₁|²·|vw₂|² = 16·9 = 144 = 12²`, so
vertices can lie on it. For `w₂–w₃` the product is `9·13 = 117`, not a square, so no
vertex can ever tie those two edges.

## 3. The kernel is the set of vertices outside every other dead zone

**Corollary 2 [Proved].** The vertex kernel is `{ b ∈ V : b ∉ D(v) for every vertex v ≠ b }`.

It follows from Theorem 1 and result 3 of MODEL.md §6 (`b` is in the kernel exactly when
every other vertex has a first step that reaches its neighbor).

**Counting form [Proved].** The pieces of one vertex are disjoint, so each `v ≠ b`
contributes at most one piece that contains `b`, and exactly one when `b ∉ D(v)`. So `b`
is in the kernel exactly when `V − 1` pieces contain it.

**[Checked]** On the same 5,090 graphs, the vertices outside every other dead zone are
exactly the kernel computed from the definition (2,729 non-empty kernels, 5,846 kernel
vertices).

This view explains at a glance two families that matter in section 6.

![The dead zone of an interior vertex of a king's grid](figures/kings-grid.svg)

*Figure 2. A king's grid joins every grid point to its eight neighbors. The dead zone of
a vertex is small, and its neighbors sit on the boundary, which is safe.*

- **King's grid: every vertex is in the kernel [Proved].** Take a vertex `v` and a beacon
  at a grid offset `(Δx, Δy)`. The bisectors of the eight directions have irrational
  slopes, so there is never a tie. If the nearest direction is an axis, say east, then
  `Δx ≥ 1`, so `n = Δx ≥ m = 1`. If it is a diagonal, say north-east, then `Δx ≥ 1` and
  `Δy ≥ 1`, so `n = Δx + Δy ≥ m = 2`. In both cases the neighbor exists, because it is
  no farther than the beacon. **[Checked]** with the reference for `k × k` grids,
  `k = 2…7`, and with the prototype up to 15,876 vertices.
- **Sparse graphs: the kernel is usually empty.** A leaf or a vertex with all its edges
  on one side has an unbounded dead zone, which covers a large share of the candidates
  (section 4.1).

## 4. The three ideas

### 4.1 Idea 3: the half-space with no edges

The idea: if all the edges of `v` point into one half-plane, a beacon in the opposite
half-plane cannot attract `v`.

**The exact statement [Proved].** Define the **dead cone** of `v`:

```
C(v) = { p : vw·vp ≤ 0 for every neighbor w of v }
```

These are the positions at 90° or more from every edge of `v`. For a beacon there no edge
passes P1, so `v` is a dead vertex (R3). The dead cone is the part of the dead zone that
comes from "no descending edge".

- In 2D the dead cone is larger than the point `v` exactly when some sector has
  `γ ≥ 180°`, and its angle is `γ − 180°`. In Figure 1, `γ = 213.7°` and the cone spans
  33.7°.
- In any dimension it is the polar cone of the edge directions. It is larger than `v`
  exactly when all the edges fit in a closed half-space.

**The correction [Checked].** A half-plane with no edges is usually larger than the dead
cone, and a beacon in the difference can attract `v`:

- `v = (0,0)` has one edge, to `w = (10,−1)`. No edge points into the half-plane `y > 0`.
- The beacon `b = (50,10)` is in that half-plane, and it is joined to `w`.
- P1: `vw·vb = 10·50 + (−1)·10 = 490 > 0`. P3: `n = 490 ≥ m = 101`. So `v` reaches `w`,
  which is adjacent to `b`. The beacon attracts `v`.

The dead cone of this `v` is the half-plane `10x − y ≤ 0`: the one perpendicular to the
edge, behind `v`. Its full dead zone is larger: `10x − y < 101`, everything short of the
perpendicular through `w`.

**How much the dead cones eliminate [Measured].** For graphs of about 1,000 vertices,
every witness–candidate pair was classified by the reason the witness fails:

| Family | V | Failing pairs | No descent (dead cone) | Short of the perpendicular | Tie | Candidates outside the kernel | Of those, in some dead cone |
|---|---|---|---|---|---|---|---|
| `delaunay` | 1,000 | 421 | 0% | 100% | 0% | 342 | 0 |
| `circle` | 1,458 | 650 | 0% | 99% | 0.9% | 650 | 0 |
| `rgg-14` | 1,024 | 3,572 | 68% | 32% | 0% | 987 | 939 |
| `gabriel` | 1,000 | 9,527 | 67% | 33% | 0% | 1,000 | 1,000 |
| `rgg-6` | 990 | 49,378 | 83% | 17% | 0% | 990 | 990 |
| `emst` | 1,000 | 189,679 | 91% | 9% | 0% | 1,000 | 1,000 |

The families are described in section 6.2. The two king's grids are left out: they have
no failing pair at all.

- In sparse graphs (trees, Gabriel graphs, sparse random geometric graphs) the dead
  cones alone eliminate every candidate.
- In triangulations they eliminate none. Only convex-hull vertices have a dead cone
  there, and it points outward. **[Proved]** A hull vertex joined to both its hull
  neighbors has no vertex in its dead cone: every other vertex lies inside the hull
  angle at `v`, which is less than 180°, so it is within 90° of one of the two hull
  edges.

**How to use it.** A pair test already covers the dead cone at the same cost, so a
separate cone test saves nothing by itself. The value of the idea is in *choosing the
witnesses*: vertices with a wide dead cone (few edges, or all edges on one side) should
be tried first. Section 6 measures this as the `degree` order.

### 4.2 Idea 1: what one candidate says about another

**Membership of a vertex says nothing about its neighbors [Checked].** All three patterns
below occur on a path of three vertices `a – m – c`:

| `a`, `m`, `c` in the kernel? | Vertices | Edges | Kernel |
|---|---|---|---|
| yes, **no**, yes | `a = (0,0)`, `m = (10,1)`, `c = (30,−10)`, and a leaf `d = (0,10)` | `d–a`, `a–m`, `m–c` | `{a, c}` |
| no, **yes**, no | `a = (0,0)`, `m = (2,3)`, `c = (4,0)` | `a–m`, `m–c` | `{m}` |
| yes, yes, yes | `a = (0,0)`, `m = (3,1)`, `c = (6,0)` | `a–m`, `m–c` | `{a, m, c}` |

![Two kernel vertices separated by a vertex outside the kernel](figures/neighbors-independent.svg)

*Figure 3. The first row. The leaf `d` moves along `d–a`, so its dead zone is the open
half-plane above `a`. It contains `m` (P3 gives `90 < 100`, so `d` stops at a dead point),
but not `c`.*

So there is no rule of the form "if `b` is in the kernel, its neighbor is" (or "is
not"), and the kernel need not be connected.

**What does transfer is the witness [Proved].** If `v` is a witness against `b`, it is a
witness against every candidate inside `D(v)`. One stuck vertex eliminates a whole
region.

**A special case: leaves [Proved].** If `v` is a leaf with neighbor `w`, every kernel
vertex other than `v` lies in the closed half-plane beyond `w` (perpendicular to `vw`).
So the kernel, apart from the leaves themselves, lies inside a convex polygon: the
intersection of the half-planes of all leaves.

**How far witnesses transfer [Measured].** For graphs of about 1,000 vertices: `f` is the
number of witnesses against a candidate, and the last four columns say how few witnesses
are enough to eliminate that share of the candidates outside the kernel.

| Family | V | Kernel | Median `f` | Smallest `f` | Candidates with `f = 1` | 50% | 90% | 99% | 100% |
|---|---|---|---|---|---|---|---|---|---|
| `delaunay` | 1,000 | 658 | 1 | 1 | 271 | 83 | 220 | 251 | 254 |
| `circle` | 1,458 | 808 | 1 | 1 | 650 | 130 | 374 | 433 | 439 |
| `rgg-14` | 1,024 | 37 | 4 | 1 | 140 | 1 | 2 | 4 | 8 |
| `gabriel` | 1,000 | 0 | 9 | 3 | 0 | 2 | 4 | 6 | 7 |
| `rgg-6` | 990 | 0 | 50 | 42 | 0 | 1 | 1 | 2 | 2 |
| `emst` | 1,000 | 0 | 189 | 169 | 0 | 1 | 1 | 2 | 2 |

`f` is taken over the candidates outside the kernel.

- In sparse graphs a handful of witnesses eliminates everybody: each candidate has
  several witnesses, often dozens, and each witness covers a large region.
- In triangulations and in the circle family the opposite happens: most eliminated
  candidates have **exactly one** witness, and each witness eliminates only one or two
  candidates. Finding that single witness by trying vertices one by one is the slow
  case.

### 4.3 Idea 2: a spatial data structure

With dead zones, the kernel problem takes a standard geometric form:

> Given `V` points and `V` regions (the dead zones, `O(E)` convex pieces in total), find
> the points that lie in no region other than their own.

A spatial structure can be used in two ways:

- **Index the regions, query with the points.** This is the form the theoretical results
  of section 5 use.
- **Index the points, query with the regions.** This is what the prototype of section 6
  does, with a k-d tree.

## 5. Lower bounds in theory

**The limit of testing candidates one by one [Proved].** Certifying by pair tests that
`b` is in the kernel takes `V − 1` of them. So any method that works candidate by
candidate needs at least (kernel size)·`(V − 1)` pair tests, which is quadratic whenever the
kernel is a constant share of the vertices. Section 6 shows that this is common.

**Proposition 3 [Known techniques, applied here; not implemented].** In 2D:

- there are `2E` pieces `Q(v, w)`, each the intersection of at most three half-planes;
- `b` is in the kernel exactly when `V − 1` pieces contain it (section 3);
- counting the triangles that contain a query point is a studied problem, called *point
  intersection searching* or *simplex stabbing*.

With `n = 2E` pieces and `V` queries:

| Data structure | Space | Time for one query | Total for the kernel |
|---|---|---|---|
| Chan and Zheng [CZ23] | `O(n)` | `O(√n)` | about `V·√E` |
| Table 7 of the survey [AE99] | `m`, between `n` and `n²` | `(n / √m)·log³ n` | about `(V·E)^(2/3)`, with `m ≈ (V·E)^(2/3)` |

"About" hides polylogarithmic factors and the preprocessing time, which I did not verify
in detail. By density:

| Graph density | Current bound | Linear space | Balanced space |
|---|---|---|---|
| `E ≈ V` | `V²` | `V^1.5` | `V^(4/3)` |
| `E ≈ V^1.5` | `V² log V` | `V^1.75` | `V^(5/3)` |
| `E ≈ V²` | `V² log V` | `V²` | `V²` |

So the asymptotic bound can be lowered for every graph that is not dense. Two caveats:

1. These structures are built from partition trees and cuttings, in the real-RAM model.
   The bisectors have irrational coefficients, so every layer would need exact sign tests
   of the P2 kind. I know of no practical exact implementation.
2. The gain is in the exponent of very large inputs. Section 6 reaches near-linear cost
   on every family tried with a much simpler structure.

I do not recommend implementing them.

**A probable barrier [Open].** *Hopcroft's problem* asks: given `n` points and `n` lines,
does any point lie on a line? The best algorithm takes `O(n^(4/3))` time [CZ22], and
`Ω(n^(4/3))` is a lower bound in a restricted model of computation ([AE99], citing
Erickson). Dead zones can imitate lines: a vertex `v` in the middle of two short opposite
edges `a – v – c` has a thin strip as its dead zone, the open strip between the
perpendiculars through `a` and `c`. I expect that kernels of sparse graphs cannot
be computed much faster than `V^(4/3)` without progress on that problem. I did not build
the reduction: we agreed to skip that step.

**Related work [Known].**

- For polygons, the beacon kernel (a region, not a set of vertices) has a quadratic
  algorithm by Biro and a sub-quadratic one, `O(n^1.5 log² n)` for simple polygons, by
  Bhattacharya, Mozafari and Shermer [BMS23]. The exponent 1.5 matches the linear-space
  row above. I could read only its abstract, so I cannot say whether the technique is
  the same.
- I found no earlier work on beacon attraction in geometric graphs. The closest model I
  found is "chasing puppies" on embedded graphs [OOS25], where a point on the graph
  moves to locally minimize its distance to a moving target.

## 6. A practical algorithm, and measurements

### 6.1 Two kinds of algorithm

**Candidate-side: what the library does today.** For each candidate, try witnesses one
after another until one fails. The variants differ only in the order of the witnesses:

| Name | Order of the witnesses |
|---|---|
| `id` | by vertex id: the current algorithm |
| `degree` | fewest edges first, because those have the widest dead zones (section 4.1) |
| `mtf` | `degree`, and a witness that eliminates a candidate moves to the front (section 4.2) |

All of them need `V − 1` pair tests for each kernel vertex (section 5).

**Witness-side, with a spatial index: new.**

1. If the graph is disconnected, the kernel is empty.
2. Build a k-d tree over all the vertices: they are the candidates. Each node stores the
   bounding box of its points and how many of them are still alive.
3. For each witness `v`, fewest edges first, and for each convex piece of its dead zone:
   walk down the tree, skipping the nodes with no alive candidate and the nodes whose box
   misses the piece. In the leaves, run the pair test for the candidates inside the
   piece, and eliminate those that fail.
4. The candidates still alive are the kernel.

Tie rays with a rational slope (section 2.3) are handed to the tree as segments. Every
elimination is decided by the exact pair test, so the tree only needs regions that
*contain* the dead zone. A candidate is eliminated at most once, and candidates far from
a dead zone are never looked at.

### 6.2 The graphs

| Family | Description | Typical kernel |
|---|---|---|
| `kings` | `k × k` king's grid | every vertex |
| `kings-jitter` | the same, each vertex moved by up to 12.5% of the spacing | every vertex |
| `delaunay` | Delaunay triangulation of random points | about two thirds |
| `circle` | lattice points on a circle, one of each antipodal pair, joined as a cycle | about half |
| `rgg-14` | random geometric graph, average degree about 14 | shrinks as `V` grows |
| `gabriel` | Gabriel graph of random points (a sparser plane graph) | empty or tiny |
| `rgg-6` | random geometric graph, average degree about 6, largest component | empty |
| `emst` | Euclidean minimum spanning tree of random points | empty |

Random points have integer coordinates below 2²⁰, and their ids carry no geometric
information. Every graph is valid (M2).

### 6.3 Results

The cost unit is the pair test. For the witness-side search the table also gives the
*tree work*: tree nodes visited plus point-in-piece checks in the leaves, each a few
arithmetic operations. "Best possible" is the least any candidate-side order can do:
one test for each eliminated candidate and `V − 1` for each kernel vertex.

Graphs of about 4,000 vertices (1,458 for `circle`, its largest size):

| Family | V | Kernel | `id` | `degree` | `mtf` | Best possible | Witness-side: pair tests | Witness-side: tree work |
|---|---|---|---|---|---|---|---|---|
| `kings` | 3,969 | 3,969 | 15,748,992 | 15,748,992 | 15,748,992 | 15,748,992 | 31,000 | 1,129,461 |
| `kings-jitter` | 3,969 | 3,969 | 15,748,992 | 15,748,992 | 15,748,992 | 15,748,992 | 31,000 | 1,047,669 |
| `delaunay` | 4,000 | 2,639 | 13,154,027 | 13,263,737 | 12,990,213 | 10,554,722 | 21,342 | 776,795 |
| `circle` | 1,458 | 808 | 1,639,355 | 1,639,355 | 1,536,289 | 1,177,906 | 2,957 | 122,493 |
| `rgg-14` | 4,084 | 0 | 3,703,569 | 67,498 | 7,285 | 4,084 | 4,162 | 11,844 |
| `gabriel` | 4,000 | 0 | 463,772 | 27,419 | 6,931 | 4,000 | 4,005 | 6,811 |
| `rgg-6` | 3,969 | 0 | 70,515 | 10,603 | 4,450 | 3,969 | 3,972 | 5,822 |
| `emst` | 4,000 | 0 | 15,430 | 6,312 | 5,661 | 4,000 | 4,001 | 5,416 |

The same costs divided by `V`, at the largest size measured with all four methods:

| Family | V | Kernel share | `id` | `degree` | `mtf` | Witness-side: pair tests | Witness-side: tree work |
|---|---|---|---|---|---|---|---|
| `kings` | 7,921 | 100% | 7,920 | 7,920 | 7,920 | 7.9 | 303 |
| `kings-jitter` | 7,921 | 100% | 7,920 | 7,920 | 7,920 | 7.9 | 281 |
| `delaunay` | 8,000 | 66% | 6,560 | 6,656 | 6,528 | 5.4 | 207 |
| `circle` | 1,458 | 55% | 1,124 | 1,124 | 1,054 | 2.0 | 84.0 |
| `rgg-14` | 16,322 | 0% | 730 | 27.8 | 1.8 | 1.0 | 2.2 |
| `gabriel` | 16,000 | 0% | 232 | 1.5 | 1.2 | 1.0 | 1.3 |
| `rgg-6` | 16,023 | 0% | 52.2 | 1.8 | 1.1 | 1.0 | 1.3 |
| `emst` | 16,000 | 0% | 4.4 | 1.4 | 1.3 | 1.0 | 1.3 |

How the cost grows with `V` on the families with large kernels: the exponent `p` in
cost ≈ `V^p`, fitted between the smallest and the largest size measured. For the
witness-side search the cost is pair tests plus tree work.

| Family | Sizes | `id`: exponent | Witness-side: exponent |
|---|---|---|---|
| `kings` | 484 to 15,876 | 2.00 | 1.13 |
| `kings-jitter` | 484 to 15,876 | 2.00 | 1.13 |
| `delaunay` | 500 to 16,000 | 2.00 | 1.11 |
| `circle` | 486 to 1,458 | 2.03 | 1.13 |

The `id` column stops at about 8,000 vertices; beyond that it was not run.

The full table is in the appendix.

### 6.4 Reading the results

1. **Large kernels are common, and then the order of the witnesses does not help.**
   King's grids (jittered or not), Delaunay triangulations and the circle family keep a
   constant share of their vertices in the kernel: 100%, 65% and 55%. For Delaunay
   triangulations the share stayed between 62% and 66% at every size from 500 to 16,000.
   On these graphs the three candidate-side orders cost the same to within 7%, between
   (kernel size)·`V` and `V²`, and grow as `V^2.0`.
2. **The witness-side search removes that cost.** On the same graphs it needs 2 to 8 pair
   tests for each vertex and 80 to 320 tree steps for each vertex, and it grows as
   `V^1.1`: the `V log V` of walking a tree. For the Delaunay triangulation with 8,000
   vertices that is 42,805 pair tests and 1.7 million tree steps, where `id` needs 52
   million pair tests. In the Python prototype it is 1.2 seconds against 50.
3. **When the kernel is empty, the order of the witnesses decides the cost.** With the
   `id` order a candidate waits until one of its witnesses comes up: 730 pair tests for
   each candidate in `rgg-14` with 16,322 vertices. With `mtf` it takes 1.8. On the four
   sparse families at about 16,000 vertices, `mtf` stays within a factor of 2 of the best
   possible, which is one test for each candidate.
4. **`degree` alone is uneven.** In `rgg-14` it needs 15,880 pair tests with 8,159
   vertices but 454,192 with 16,322. A few candidates have only witnesses with many
   edges, and `degree` reaches those last. `mtf` repairs that.
5. **On sparse graphs the witness-side search matches the best possible.** It needs one
   pair test and one or two tree steps for each vertex: the first few witnesses eliminate
   almost everybody, and the search stops when no candidate is left. In all 41 graphs
   where both ran, it needed fewer pair tests than `mtf`. Its tree work comes on top, but
   a tree step is a few arithmetic operations, where a pair test scans the edges of a
   vertex.

**Why triangulations keep large kernels [Measured, with a heuristic explanation].** An
interior vertex of a triangulation is surrounded by its neighbors, so all its sectors are
narrow and its dead zone is a ring of small triangles around it (Figure 2 is the extreme
case). In a Delaunay triangulation those triangles lie inside the circumcircles of the
faces around the vertex, which contain no other vertex, except for a thin sliver that
sticks out when the two edges of a sector have different lengths. A candidate is
eliminated only when it falls in such a sliver. The expected number of slivers that
contain a given candidate does not grow with `V`, which fits the constant 65%.

### 6.5 Limits of the prototype

- **Pruning uses floating point** with a safety margin. It never decides anything, and
  the result was equal to the plain early-exit kernel on every graph above and on the
  5,090 random graphs of section 2. A library version needs exact conservative pruning
  with integers. That is feasible: every piece fits in a wedge between two edge rays,
  cut by a perpendicular and by a ball whose squared radius has an integer upper bound.
  It is design work, not research.
- **The worst case is still quadratic.** A k-d tree gives no guarantee when long thin
  dead zones cross all the candidates.
- **The timings are Python timings.** Only the counts should be compared.

## 7. Three dimensions and higher

- **Theorem 1 and Corollary 2 hold in any dimension [Proved].** Their proofs do not use
  the plane. The pair test does not change.
- **Pieces.** A piece is a convex cone with apex `v`, cut by one hyperplane. The cones
  are the cells of the Voronoi diagram of the edge directions on the unit sphere. That
  diagram is the dual of the convex hull of the unit direction vectors, the structure
  already planned for the 3D neighbor index ([`TODO.md`](../../TODO.md)).
- **Dead cone.** It is the polar cone of the edge directions (section 4.1). In 3D it is
  an intersection of `deg v` half-spaces through `v`, computable in
  `O(deg v · log deg v)`.
- **Ties.** The perfect-square condition of section 2.3 does not depend on the dimension
  **[Proved]**.
- **Witness order.** The `degree` and `mtf` orders work unchanged in any dimension.
- **Witness-side search.** A k-d tree works in any dimension, but testing a box against
  a cone is harder than in the plane **[Open]**: it is design work for a later version.
- **Theory.** Simplex stabbing in 3D takes `O(n^(2/3))` for one query with linear space
  [CZ23], which gives about `V·E^(2/3)`: `V^(5/3)` for sparse graphs, still below `V²`.
  Not implemented, and not recommended.

## 8. Recommendation

In order of value for the effort:

1. **Now, for v1, in any dimension: keep the early-exit test and change the order of the
   witnesses to `mtf`.**
   - Start with the vertices sorted by number of edges, fewest first. When a witness
     eliminates a candidate, move it to the front.
   - It is one list and a few lines of code. It changes only the order of the pair
     tests, never the result.
   - Before anything else, check connectivity in `O(V + E)`: a disconnected graph has an
     empty kernel.
   - `IsInVertexKernel(b)` tests a single candidate, so it has no history to learn from:
     it uses the `degree` order.
   - Expected gain: none when the kernel is large; up to several hundred times fewer
     pair tests when it is empty or small.
2. **Later, for the 2D frozen copy: the witness-side search of section 6.1.**
   - It is the only improvement that helps when the kernel is large, which is the case
     for grids and triangulations.
   - It needs the circular order of neighbors (already planned for the frozen copy), a
     k-d tree over the vertices, and exact conservative pruning (section 6.5).
   - I suggest deciding after the Phase 2 benchmarks show how much kernel time matters.
3. **Not recommended: the range-searching structures of section 5.** They lower the
   exponent on paper, but they are far from a practical exact implementation.

If you agree, these are the changes to the documents. None of them is made yet:

| Document | Change |
|---|---|
| `MODEL.md` §6 | Add Theorem 1 and Corollary 2 (dead zones) as result 4, because the property tests and both algorithms rely on them. |
| `MODEL.md` §9 | Note that candidate-side methods need `V − 1` pair tests for each kernel vertex, and describe the `mtf` order. |
| `MODEL.md` §10 | List dead zones under "Beyond the thesis" (then named "Additions to the thesis"). |
| `PLAN.md`, Phase 2 | Kernel with the `mtf` order and the connectivity check. Property test: the pair test against the 2D sector form of section 2.3, on every pair. |
| `PLAN.md`, later options | The witness-side search for the 2D frozen copy. |

One more use of dead zones, outside the kernel **[Proved]**: if `b` lies in `D(v)`, then
`b` does not attract `v`. That is a quick necessary test for attraction, and it may help
the coverage phase.

Open questions:

- **[Open]** The reduction from Hopcroft's problem (section 5): is `V^(4/3)` a real
  barrier for sparse graphs?
- **[Open]** Exact integer pruning for the witness-side search, in 2D and in 3D.
- **[Open]** Why about 65%? The expected share of a Delaunay triangulation that lies in
  the kernel.
- **[Open]** A worst-case bound for the witness-side search. A k-d tree gives none.

## 9. References

- **[AE99]** P. K. Agarwal and J. Erickson. *Geometric range searching and its
  relatives.* Contemporary Mathematics 223, AMS, 1999, pages 1–56.
  <https://jeffe.cs.illinois.edu/pubs/survey.html>. Used here: section 4 (simplex range
  counting with size `m` in time `O((n / m^(1/d))·log^(d+1)(m/n))`, due to Matoušek);
  section 6.1 and Table 7 (point intersection searching; triangles in the plane: size
  `m`, query time `(n / √m)·log³ n`); and the paragraph on Hopcroft's problem (Erickson's
  lower bound `Ω(n log m + n^(2/3) m^(2/3) + m log n)` in the partition-graph model).
- **[CZ22]** T. M. Chan and D. W. Zheng. *Hopcroft's problem, log-star shaving, 2D
  fractional cascading, and decision trees.* SODA 2022; ACM Transactions on Algorithms,
  doi:10.1145/3591357. <https://arxiv.org/abs/2111.03744>. Counts the incidences between
  `n` points and `n` lines in `O(n^(4/3))` time.
- **[CZ23]** T. M. Chan and D. W. Zheng. *Simplex range searching revisited: how to shave
  logs in multi-level data structures.* SODA 2023. <https://arxiv.org/abs/2210.10172>.
  Simplex stabbing counting for `n` simplices in dimension `d`: `O(n)` space and
  `O(n^(1−1/d))` query time.
- **[BMS23]** B. Bhattacharya, A. Mozafari and T. C. Shermer. *A sub-quadratic time
  algorithm for computing the beacon kernel of simple polygons.* COCOON 2023 (Springer,
  2024).
  <https://doi.org/10.1007/978-3-031-49193-1_6>. I read only the abstract: an
  `O(n^1.5 log² n)` algorithm, after Biro's quadratic one. A seminar abstract by
  B. Kouhestani (<https://cglab.ca/seminar/bahram-routing.html>) mentions an
  `O(n log n)` algorithm for the beacon kernel of a simple polygon; I could not
  reconcile the two claims.
- **[OOS25]** J. Ockenfels, Y. Okamoto and P. Schnider. *Chasing puppies on orthogonal
  straight-line plane graphs.* 2025. <https://arxiv.org/abs/2503.05216>.

## 10. Reproducing the results

From the repository root:

```
python3 tools/research/check_regions.py               # sections 2 to 4: theorems and examples
python3 tools/research/measure.py --reasons 1000      # table of section 4.1
python3 tools/research/measure.py --witnesses 1000    # table of section 4.2
python3 tools/research/measure.py --sizes 500 1000 2000 4000 8000 16000 --slow-limit 70000000
python3 tools/research/figures.py                     # the three figures
```

`check_regions.py` needs only the standard library. `measure.py` needs NumPy and SciPy to
generate the graphs. The prototype is `tools/research/kernel_lab.py`.

## Appendix: all measurements

Times are for the Python prototype. A dash means the candidate-side methods were not
run, because they needed more than 70 million pair tests.

| Family | V | E | Kernel | `id` | `degree` | `mtf` | Best possible | Witness-side: pair tests | Witness-side: tree work | `id` (s) | Witness-side (s) |
|---|---|---|---|---|---|---|---|---|---|---|---|
| `kings` | 484 | 1,806 | 484 | 233,772 | 233,772 | 233,772 | 233,772 | 3,612 | 98,126 | 0.17 | 0.11 |
| `kings` | 1,024 | 3,906 | 1,024 | 1,047,552 | 1,047,552 | 1,047,552 | 1,047,552 | 7,812 | 213,658 | 0.75 | 0.17 |
| `kings` | 2,025 | 7,832 | 2,025 | 4,098,600 | 4,098,600 | 4,098,600 | 4,098,600 | 15,664 | 543,431 | 2.93 | 0.37 |
| `kings` | 3,969 | 15,500 | 3,969 | 15,748,992 | 15,748,992 | 15,748,992 | 15,748,992 | 31,000 | 1,129,461 | 11.04 | 0.74 |
| `kings` | 7,921 | 31,152 | 7,921 | 62,734,320 | 62,734,320 | 62,734,320 | 62,734,320 | 62,304 | 2,403,952 | 44.14 | 1.55 |
| `kings` | 15,876 | 62,750 | 15,876 | – | – | – | 252,031,500 | 125,500 | 5,107,417 | – | 3.22 |
| `kings-jitter` | 484 | 1,806 | 484 | 233,772 | 233,772 | 233,772 | 233,772 | 3,612 | 93,248 | 0.19 | 0.07 |
| `kings-jitter` | 1,024 | 3,906 | 1,024 | 1,047,552 | 1,047,552 | 1,047,552 | 1,047,552 | 7,812 | 212,693 | 0.84 | 0.17 |
| `kings-jitter` | 2,025 | 7,832 | 2,025 | 4,098,600 | 4,098,600 | 4,098,600 | 4,098,600 | 15,664 | 490,270 | 3.27 | 0.35 |
| `kings-jitter` | 3,969 | 15,500 | 3,969 | 15,748,992 | 15,748,992 | 15,748,992 | 15,748,992 | 31,000 | 1,047,669 | 12.73 | 0.72 |
| `kings-jitter` | 7,921 | 31,152 | 7,921 | 62,734,320 | 62,734,320 | 62,734,320 | 62,734,320 | 62,304 | 2,226,683 | 51.42 | 1.51 |
| `kings-jitter` | 15,876 | 62,750 | 15,876 | – | – | – | 252,031,500 | 125,500 | 4,796,839 | – | 3.18 |
| `delaunay` | 500 | 1,485 | 323 | 202,504 | 203,576 | 200,338 | 161,354 | 2,638 | 73,797 | 0.19 | 0.06 |
| `delaunay` | 1,000 | 2,984 | 658 | 807,801 | 837,168 | 817,708 | 657,684 | 5,368 | 165,473 | 0.77 | 0.13 |
| `delaunay` | 2,000 | 5,972 | 1,250 | 3,200,690 | 3,274,342 | 3,181,069 | 2,499,500 | 10,515 | 359,349 | 3.02 | 0.27 |
| `delaunay` | 4,000 | 11,974 | 2,639 | 13,154,027 | 13,263,737 | 12,990,213 | 10,554,722 | 21,342 | 776,795 | 12.31 | 0.56 |
| `delaunay` | 8,000 | 23,970 | 5,300 | 52,476,924 | 53,244,229 | 52,222,364 | 42,397,400 | 42,805 | 1,656,503 | 50.34 | 1.21 |
| `delaunay` | 16,000 | 47,969 | 10,455 | – | – | – | 167,275,090 | 85,216 | 3,520,014 | – | 2.44 |
| `circle` | 486 | 486 | 268 | 176,824 | 176,824 | 165,774 | 130,198 | 950 | 35,116 | 0.05 | 0.02 |
| `circle` | 1,458 | 1,458 | 808 | 1,639,355 | 1,639,355 | 1,536,289 | 1,177,906 | 2,957 | 122,493 | 0.44 | 0.08 |
| `rgg-14` | 514 | 3,336 | 157 | 149,643 | 92,481 | 87,150 | 80,898 | 2,733 | 103,971 | 0.29 | 0.12 |
| `rgg-14` | 1,024 | 6,954 | 37 | 526,649 | 52,379 | 41,397 | 38,838 | 1,614 | 96,213 | 1.09 | 0.21 |
| `rgg-14` | 2,044 | 13,803 | 166 | 1,324,670 | 718,676 | 372,471 | 341,016 | 5,883 | 390,509 | 2.79 | 0.49 |
| `rgg-14` | 4,084 | 28,066 | 0 | 3,703,569 | 67,498 | 7,285 | 4,084 | 4,162 | 11,844 | 7.53 | 0.02 |
| `rgg-14` | 8,159 | 56,201 | 0 | 11,543,301 | 15,880 | 13,293 | 8,159 | 8,163 | 11,433 | 22.97 | 0.03 |
| `rgg-14` | 16,322 | 112,162 | 0 | 11,916,069 | 454,192 | 29,861 | 16,322 | 16,406 | 36,311 | 24.21 | 0.11 |
| `gabriel` | 500 | 936 | 3 | 65,678 | 24,314 | 9,269 | 1,994 | 620 | 15,700 | 0.04 | 0.03 |
| `gabriel` | 1,000 | 1,931 | 0 | 117,588 | 15,019 | 3,578 | 1,000 | 1,020 | 6,911 | 0.07 | 0.01 |
| `gabriel` | 2,000 | 3,849 | 0 | 174,805 | 16,212 | 4,077 | 2,000 | 2,013 | 4,958 | 0.11 | 0.01 |
| `gabriel` | 4,000 | 7,808 | 0 | 463,772 | 27,419 | 6,931 | 4,000 | 4,005 | 6,811 | 0.29 | 0.01 |
| `gabriel` | 8,000 | 15,820 | 0 | 829,248 | 39,894 | 8,670 | 8,000 | 8,004 | 11,555 | 0.51 | 0.03 |
| `gabriel` | 16,000 | 31,912 | 0 | 3,708,496 | 24,466 | 19,204 | 16,000 | 16,002 | 21,109 | 2.31 | 0.06 |
| `rgg-6` | 489 | 1,456 | 0 | 3,029 | 1,013 | 689 | 489 | 492 | 829 | 0.00 | 0.00 |
| `rgg-6` | 990 | 2,932 | 0 | 14,808 | 1,356 | 1,072 | 990 | 991 | 1,393 | 0.01 | 0.00 |
| `rgg-6` | 1,937 | 5,805 | 0 | 46,232 | 9,058 | 2,938 | 1,937 | 1,942 | 3,318 | 0.04 | 0.01 |
| `rgg-6` | 3,969 | 11,836 | 0 | 70,515 | 10,603 | 4,450 | 3,969 | 3,972 | 5,822 | 0.06 | 0.01 |
| `rgg-6` | 7,963 | 23,761 | 0 | 162,566 | 11,162 | 11,437 | 7,963 | 7,964 | 10,736 | 0.14 | 0.03 |
| `rgg-6` | 16,023 | 48,266 | 0 | 835,789 | 29,173 | 17,622 | 16,023 | 16,025 | 21,254 | 0.76 | 0.06 |
| `emst` | 500 | 499 | 0 | 4,874 | 1,834 | 676 | 500 | 502 | 1,038 | 0.00 | 0.00 |
| `emst` | 1,000 | 999 | 0 | 7,058 | 2,535 | 1,239 | 1,000 | 1,002 | 1,588 | 0.00 | 0.00 |
| `emst` | 2,000 | 1,999 | 0 | 6,609 | 5,201 | 2,453 | 2,000 | 2,004 | 3,283 | 0.00 | 0.01 |
| `emst` | 4,000 | 3,999 | 0 | 15,430 | 6,312 | 5,661 | 4,000 | 4,001 | 5,416 | 0.01 | 0.01 |
| `emst` | 8,000 | 7,999 | 0 | 25,184 | 14,563 | 11,806 | 8,000 | 8,002 | 10,969 | 0.01 | 0.03 |
| `emst` | 16,000 | 15,999 | 0 | 69,852 | 22,505 | 20,463 | 16,000 | 16,001 | 20,741 | 0.02 | 0.06 |
