# Neighbor indexes in 3D and higher dimensions

Research note, November 2026. It is not part of the specification.

**Status: decided (2026-11-20): the cone k-d tree, not the direction map.** The note below
is kept as written; its recommendation of the direction map was superseded in the
discussion that followed:

- **Cone k-d tree** (now MODEL.md §7, `KDTreeIndex` / `KDTreeSearch<T>`). It uses the same
  cube faces and cuts by planes through `u` as the map, but partitions the neighbors instead
  of the query directions. It stores each neighbor once (the tree is implied by the order
  of the neighbor run), builds by sorting, and searches by going down toward `ub` and back
  up, skipping each part ruled out by one new exact predicate, the half-space test. That
  test works unchanged in any dimension, and its bound stays within the P2 cosine form's
  (MODEL.md §8.2), so no graph moves to `BigInteger` because of it.
- **Cuts go through the middle neighbor's own direction,** not through dyadic values: the
  tree stays exactly balanced and needs no stored nodes, at no cost in bit length.
- **Above 3D too:** benchmarks (2026-11-20) showed the tree pays off from about `d·(d + 1)`
  neighbors (12, 22, 35 and 52 from 3D to 6D), so the frozen copy uses it in every
  dimension from 3 and scans the vertices below that degree (`docs/CSHARP-API.md`).
- **The direction map** stays an option if benchmarks show that backing up dominates a step.
- An interactive comparison of the k-d tree and the quadtree on the sphere is in
  [`cone-trees.html`](cone-trees.html).

## The question

A steepest step at vertex `u`, with beacon `b`, picks the neighbor `v` whose direction `uv`
makes the smallest angle with `ub` (P1 filter, P2 maximum, ties exact). The linear scan
does this in `O(deg u)` in any dimension. In 2D the circular index does it in
`O(log deg u)` (MODEL.md §7). What should the frozen copy use in 3D, and in higher
dimensions?

| Mark | Meaning |
|---|---|
| **[Proved]** | A proof is given in this note. |
| **[Known]** | A published result, cited in section 8. |
| **[Estimated]** | An operation count or size estimate, not measured. |
| **[Open]** | Not established. |

Notation as in MODEL.md: a direction is named by its two points, start first
(`uv = v − u`). Directions that are not between two points of the graph (cell corners,
below) are called `c`.

## 1. Summary

- **In 2D the problem was easy for a reason that does not carry over.** The circular index
  only needs to know which neighbors lie on either side of `ub`, and that is a sign of a
  cross product, which does not depend on the lengths of the directions. In 3D the
  structure that answers the question (the spherical Voronoi diagram of the directions,
  equivalently the convex hull of the normalized directions) depends on the lengths:
  the boundary between two neighbors' regions involves `|uv|` and `|uw|`, which are square
  roots. **[Proved, section 2]**
- **The convex-hull approach in `TODO.md` needs a new exact predicate:** the sign of a sum
  of four square roots, `Σ ±|uvₘ|·Dₘ` with integer `Dₘ`, at construction time. It is
  computable by repeated squaring, but it is new numeric machinery, the hull must handle
  the exact degeneracies that integer grids produce all the time, and a floating-point hull
  with exact verification is not safe. **[Section 3]**
- **Proposed instead: a direction map.** Cover the sphere of directions with cells (the
  six faces of a cube, subdivided like a quadtree). For each cell, keep only the neighbors
  that can be the steepest somewhere in it. A neighbor is dropped only when an exact test
  at the cell's corners proves it never can. A step locates the cell of `ub` with integer
  comparisons and considers the few neighbors kept there. **[Section 4]**
  - Every decision is exact, and it uses only P1, P2 and one extension of P2 to
    directions of any sign. No square roots, no new kind of arithmetic.
  - Ties, flat neighborhoods and integer-grid degeneracies need no special handling.
  - Any refinement is correct; refinement only changes speed and memory. So the knobs
    (degree threshold, candidates per cell, depth, memory budget) can be tuned by
    benchmarks without risk.
  - Worked example (section 4.6): degree 5, 39 multiplications by linear scan, 16 with the
    map. **[Estimated]**
- **Higher dimensions:** exact sublinear structures stop paying off. The hull of `d` points
  on a 4D sphere can have every pair of points as an edge, and the map's cells multiply
  with the dimension. Proposed: the same direction map code, enabled in 3D and possibly
  4D after benchmarks; the linear scan beyond, with two exact constant-factor
  improvements. The larger gain in high dimensions is parallelism. **[Section 5]**

## 2. The question in geometric terms

Write `n = uv/|uv|` for the unit direction of each neighbor. The steepest neighbor
maximizes `n·ub`: it is the **extreme point** of the normalized directions in the direction
`ub`, equivalently the normalized direction **nearest** to `ub/|ub|` on the unit sphere.
All normalized directions lie on the sphere, so every one of them is a vertex of their
convex hull. **[Known]**

**2D.** The hull of points on a circle is the polygon in angular order. Finding the extreme
point is a binary search for the two neighbors on either side of `ub`, and the nearest is
one of the two. Both steps are exact without normalizing: the angular order uses the sign
of `uv × uw` (MODEL.md §7), which does not change when a direction is scaled, and the final
comparison is P2.

**3D.** The analogue of "the two neighbors on either side" is the spherical triangle of the
hull that contains `ub`, but the nearest neighbor is not always a corner of that triangle
(already in the plane, the nearest site to a point need not be a vertex of the Delaunay
triangle containing it). What decides the answer is the **bisector** of two neighbors `v`
and `w`: the directions `c` from which both are equally steep,

```
c · (uv/|uv| − uw/|uw|) = 0
```

a plane through `u` whose normal involves `|uv|` and `|uw|`. Unless `|uv|²·|uw|²` is a
perfect square, that normal is irrational. So the Voronoi regions on the sphere, and the
hull edges that separate them, are not described by integer tests of the directions alone.
**[Proved]**

A query against such a structure is still exact: deciding which side of the bisector a
direction `c` lies on is the comparison `(uv·c)/|uv|` against `(uw·c)/|uw|`, which is P2
(squared, with signs). The difficulty is only in **building** the structure.

## 3. Options for 3D

| Option | Query | Build (exact?) | New predicates | Degeneracies |
|---|---|---|---|---|
| A. Linear scan (today) | `O(d)` | nothing | none | none |
| B. Exact hull + greedy walk | `O(walk)`, worst `O(d)` | hull of normalized directions | sign of a sum of 4 square roots | coplanar faces; flat neighborhoods |
| C. Exact hull + Dobkin–Kirkpatrick | `O(log d)` | hull + hierarchy | same as B | same as B |
| D. Floating-point hull + exact verify | — | not safe | — | — |
| **E. Direction map (proposed)** | locate + small candidate list | exact, conservative | P2 for any sign | none |

`d` is the degree of `u`.

**B and C, the exact hull.** The hull's facets are decided by the orientation of four
normalized directions. Multiplying each row by `|uvₘ|` gives

```
sign det [ uv₁/|uv₁|  1 ]   =  sign  Σₘ ±|uvₘ| · Dₘ
         [   ...        ]
```

where the `Dₘ` are integer 3×3 determinants of the directions. That is a sign of a sum of
four square roots. With four terms it is decidable by squaring three times (integers of
roughly 30 times the coordinate bit length), so it can be exact. **[Known]** (For many terms
the "sum of square roots" problem is a famous open question; for four it is routine.) The
costs:

- New numeric machinery outside P1–P3, with its own conformance cases.
- Integer data makes this predicate exactly zero all the time. The four axis directions
  `(±1, 0, 0)`, `(0, ±1, 0)` are coplanar after normalizing; so is any ring of grid
  neighbors. The hull code must handle coplanar faces and flat neighborhoods (all
  neighbors in one plane through `u`, common when a planar structure sits in 3D).
- A greedy walk on the hull is correct (on a convex polytope, a vertex that is not the
  maximum has a strictly better neighbor; all maximizers form a face, so a tie partner is
  a hull neighbor of the found maximum) **[Known]**, but its worst case is `O(d)`. A
  guaranteed `O(log d)` needs the Dobkin–Kirkpatrick hierarchy on top, which is a
  substantial piece of code. **[Known]**
- For typical 3D degrees (a 3D Delaunay graph averages about 15 neighbors), a walk examines
  about six hull neighbors per step, which is not cheaper than the scan. **[Estimated]**

**D, a floating-point hull with exact verification.** The walk's correctness depends on the
hull's combinatorics (which neighbors are adjacent), not only on the comparisons. A
floating-point hull of exactly degenerate input (the grid rings above) can be inconsistent,
and a missing edge can leave the walk at a false maximum. There is no cheap certificate
that the result is the global maximum. This breaks the project's exactness rule.

## 4. Proposal: the direction map

### 4.1 Cells

Every nonzero direction `c` belongs to at least one of the six **faces** of the cube: the
face `x+` holds the directions with `cₓ ≥ |c_y|` and `cₓ ≥ |c_z|`, and so on. On the face
`x+`, a direction has two **face coordinates** `(c_y/cₓ, c_z/cₓ)` in the square
`[−1, 1]²`. A **cell** is a rectangle of face coordinates with dyadic ends, `m/2ᵏ`; a cell
is split into four by halving both ranges, like a quadtree.

A cell is a closed convex cone: the directions it contains are exactly the nonnegative
combinations of its four **corner directions**, which are integer vectors. The cell
`[0, 1] × [0, 1]` on the face `x+` has the corners `(1, 0, 0)`, `(1, 1, 0)`, `(1, 0, 1)`
and `(1, 1, 1)`; at depth `k` the corners are `(2ᵏ, m₁, m₂)`.

### 4.2 Which neighbors a cell keeps

A cell keeps every neighbor except those that provably can never be the answer for a
direction `ub` inside it. Two exact tests, both at the corners only:

1. **Never descends.** If `uv·c ≤ 0` at every corner `c`, drop `v`.
2. **Dominated.** If some neighbor `w` is strictly steeper than `v` at every corner, drop
   `v`. "Strictly steeper at corner `c`" is the comparison of `∠(uw, c)` and `∠(uv, c)`,
   P2 with `c` in place of `ub`. At a corner the dot products can be zero or negative, so
   this needs P2 for any sign (section 4.7).

**Claim [Proved].** For every direction `ub` in the cell, every neighbor that descends and
is steepest (alone or tied) is kept.

*Proof.* Any `ub` in the cell is `Σ λₖ cₖ` with `λₖ ≥ 0`, not all zero. Test 1: `uv·ub =
Σ λₖ (uv·cₖ) ≤ 0`, so `v` fails P1 for every `ub` in the cell. Test 2: `w` strictly steeper
than `v` at `cₖ` means `(uw/|uw| − uv/|uv|)·cₖ > 0`. Combining with the `λₖ` gives the same
strict inequality at `ub`, so `w` is strictly steeper there and `v` is neither the steepest
nor tied for it. Strict steepness is transitive, so dropping by a dominator that is itself
dropped later is still safe. ∎

**Ties need nothing more.** Two neighbors that tie for some `ub` in the cell are equally
steep there, so neither is strictly steeper than the other at every corner: both are kept.
A cell whose boundary is exactly a bisector keeps both neighbors too, because at the
corners on that boundary they are equal, not strictly ordered.

### 4.3 A step

1. Find the face of `ub`: the axis with the largest `|ub|` component, and its sign (integer
   comparisons; on a tie either face is right, since cells are closed).
2. Walk down the face's tree: at depth `k`, compare a face coordinate with a split value
   `m/2ᵏ`, as `ub_y·2ᵏ` against `m·ubₓ` (one multiplication, no division).
3. `Consider` every neighbor kept in the leaf. `NeighborSearch` does P1, P2, ties and P3 as
   today.

If the leaf keeps nothing, no neighbor descends anywhere in the cell: the step is
`NoDescent`.

### 4.4 Building the map (in `ToFrozen`)

For each vertex with at least `T` neighbors (lower-degree vertices keep the linear scan):

1. Start with the six faces, each keeping all neighbors that pass test 1.
2. In each cell, find the steepest neighbor at the cell's center direction (an exact scan)
   and drop everything it dominates (test 2). Optionally repeat with the next best.
3. Split a cell into four while it keeps more than `K` neighbors, its depth is below
   `maxDepth`, and the vertex's cell budget is not spent.

A cell that cannot be split further keeps its list; it is slower, never wrong. Exact
multi-way ties (many neighbors equally steep from one direction, as on symmetric grids)
stop the refinement at `maxDepth` there, and are answered correctly by `Consider`.

### 4.5 Data layout and fit with the indexes

- `DirectionMapIndex` (shared, immutable, per graph): for each mapped vertex, its six face
  trees as one node array (children offset or leaf range), and the kept neighbors of all
  leaves as positions in the vertex's neighbor run. Memory is bounded by the per-vertex
  cell budget (for example, proportional to the degree), so the whole map is `O(E)`.
- `DirectionMapSearch<T>` (per beacon and thread): `FindSteepest(u)` locates the leaf of
  `ub` and calls `Consider` on its neighbors, or on all neighbors when `u` has no map. No
  scratch beyond the base class.
- `ToFrozen()` chooses by dimension: circular in 2D, the map in 3D, the linear scan
  otherwise (section 5). Building is independent per vertex, so it can run in parallel
  with the rest of the parallel work.

### 4.6 Worked example

`u = (0, 0, 0)` with five neighbors, directions and squared lengths:

| Neighbor | `uv` | `\|uv\|²` |
|---|---|---|
| `v₁` | `(2, 0, 0)` | 4 |
| `v₂` | `(0, 3, 0)` | 9 |
| `v₃` | `(0, 0, 1)` | 1 |
| `v₄` | `(1, 1, 1)` | 3 |
| `v₅` | `(−1, 0, 0)` | 1 |

**The cell** `[0, 1] × [0, 1]` on the face `x+`, corners `c₁ = (1, 0, 0)`,
`c₂ = (1, 1, 0)`, `c₃ = (1, 0, 1)`, `c₄ = (1, 1, 1)`. The dot products `uv·c`:

| | `c₁` | `c₂` | `c₃` | `c₄` |
|---|---|---|---|---|
| `v₁` | 2 | 2 | 2 | 2 |
| `v₂` | 0 | 3 | 0 | 3 |
| `v₃` | 0 | 0 | 1 | 1 |
| `v₄` | 1 | 2 | 2 | 3 |
| `v₅` | −1 | −1 | −1 | −1 |

- `v₅`: `uv·c ≤ 0` at every corner, so it never descends in this cell. Dropped (test 1).
- `v₂` against `v₄`: at `c₁` and `c₃`, `v₄` has a positive dot and `v₂` zero, so `v₄` is
  steeper. At `c₂`: `2²·9 = 36 > 3²·3 = 27`. At `c₄`: `3²·9 = 81 > 3²·3 = 27`. So `v₄` is
  strictly steeper at every corner: `v₂` dropped (test 2).
- `v₃` against `v₄`: positive against zero at `c₁` and `c₂`; at `c₃`, `2²·1 = 4 > 1²·3 = 3`;
  at `c₄`, `3²·1 = 9 > 1²·3 = 3`. `v₃` dropped.
- `v₁` against `v₄`: at `c₁`, `v₁` wins (`2²·3 = 12 > 1²·4 = 4`); at `c₄`, `v₄` wins
  (`3²·4 = 36 > 2²·3 = 12`). Neither dominates: both kept.

The cell keeps `{v₁, v₄}`.

**A step** with `b = (4, 3, 2)`, so `ub = (4, 3, 2)`: the largest component is `x`,
positive, so the face is `x+`; the face coordinates `(3/4, 2/4)` are in `[0, 1]²` (tested
as `0 ≤ 3 ≤ 4` and `0 ≤ 2 ≤ 4`). `Consider(v₁)`: `uv·ub = 8`. `Consider(v₄)`: `uv·ub = 9`,
and P2 gives `9²·4 = 324 > 8²·3 = 192`, so `v₄` is steeper. P3: `n = 9 ≥ m = 3`, the
object reaches `v₄`. The linear scan agrees (`v₂`: `9²/9 = 9`, `v₃`: `2²/1 = 4`,
`v₁`: `8²/4 = 16`, `v₄`: `9²/3 = 27`, `v₅` fails P1).

**Cost [Estimated]**, counting multiplications as in CSHARP-API.md (cosine form, each direction
measured once): the linear scan spends 3 per neighbor on `uv·ub`, 3 more on `|uv|²` for
each that descends, and 4 per P2 comparison: `6 + 10 + 10 + 10 + 3 = 39`. The map spends
nothing to locate this cell (depth 1 compares against 0 and 1) and `6 + 10 = 16` on the
two kept neighbors. The gap grows with the degree: the scan costs 3 to 10 per neighbor,
the map about `depth + 10 × (neighbors kept)`.

### 4.7 Arithmetic and the one new predicate

**P2 for any sign.** Compare `∠(pq, c)` and `∠(pr, c)` for any nonzero `c`, without the P1
precondition. With `dq = pq·c` and `dr = pr·c`:

| Signs | `pq` strictly steeper ⇔ |
|---|---|
| `dq > 0 ≥ dr`, or `dq = 0 > dr` | always |
| both positive | `dq²·\|pr\|² > dr²·\|pq\|²` (P2, cosine form) |
| both negative | `dq²·\|pr\|² < dr²·\|pq\|²` |
| both zero | never (equal) |

It is degree 6, like the cosine form. It is only used to **build** the map; steps still
use P1 and P2 through `Consider`. It needs a place in MODEL.md (§7, with the map) and its
own conformance cases.

**Bounds.** A step's locate compares `ub_y·2ᵏ` with `m·ubₓ`: below `2^(bits + k)`, so it fits
in `Int128` whenever the step itself does. Building compares at corners whose components
reach `2ᵏ`: `(uv·c)²·|uw|² < D³·2^(4·bits + 2k)`. In 3D with `bits ≤ 20` and `k ≤ 18`
that is below `2¹²¹`, so `Int128`; otherwise `BigInteger` (building happens once).

### 4.8 What is not known yet

- How many cells a typical neighborhood needs for a given `K`, and so the right `T`, `K`,
  `maxDepth` and budget. **[Open, needs benchmarks]**
- The speedup on real 3D families (Delaunay, k-nearest-neighbor, grids, hubs).
  **[Open, needs benchmarks]**
- A proven bound for the vertex kernel in 3D. The map's worst case per step is
  `O(maxDepth + d)` (a cell that cannot be refined), so it does not give `O(log d)` in the
  worst case, as `TODO.md` hoped for the hull. **[Open]**

## 5. Higher dimensions

**The hull stops helping.** In 4D there are `d` points on the sphere whose hull has every
pair of points as an edge: points on Carathéodory's trigonometric moment curve form a
neighborly (cyclic) polytope, and that curve lies on a sphere. **[Known]** A walk on that hull
examines every neighbor at every step. In dimension `D` the hull of `d` points can have
`Θ(d^⌊D/2⌋)` facets (upper bound theorem), and so can the Voronoi diagram on the sphere;
a guaranteed `O(log d)` structure would need that much space. **[Known]** The exactness
problem of section 3 also grows: `D + 1` square roots per orientation.

**The direction map degrades gracefully.** The same construction works in any dimension:
`2D` faces, cells with `2^(D−1)` corners, the same two tests, the same proof. But to
separate neighbors it needs cells small enough near every bisector, and their number grows
roughly like the cell resolution to the power `D − 2`. With a memory budget proportional to
the degree, cells stay coarse in high dimensions and keep many neighbors, so the gain
shrinks. Expected: worthwhile in 3D, perhaps in 4D, not beyond. **[Estimated]**

**Degrees do not grow with the dimension.** In the graphs people build in high dimensions
(k-nearest-neighbor graphs above all), the degree is about `2k` whatever `D` is. A
sublinear index only matters at high-degree vertices.

**Proposed for `D ≥ 5`, and for `D = 4` unless benchmarks favor the map:** the linear scan,
with two exact constant-factor improvements in the frozen copy, to adopt only if measured:

1. **Precomputed squared lengths.** `|uv|²` does not depend on the beacon. Storing it per
   neighbor entry saves `D` multiplications per descending neighbor (in 3D, 10 become 7).
   It fits in `Int128` whenever the step does; the `BigInteger` path computes it.
2. **Precomputed directions.** Storing `uv` per neighbor entry, contiguously, replaces two
   coordinate lookups and `D` subtractions per neighbor with one sequential read.

And the larger lever: steps of different vertices and beacons are independent, so the
parallel versions scale with the cores in every dimension.

## 6. Proposed path

1. **Spec and numerics.** MODEL.md §7: the direction map (cells, the two tests, the claim
   and its proof, the worked example) and P2 for any sign; §8.2 the bounds. Conformance:
   `predicates/p2-any-sign.json`. `Predicates`: the any-sign comparison, with property
   tests (agrees with P2 when both pass P1; antisymmetric; `Int128` against `BigInteger`).
2. **3D index.** `DirectionMapIndex` and `DirectionMapSearch<T>`, written for any dimension
   and enabled in 3D by `ToFrozen()`, with conservative constants. Tests: the worked
   example; a property test against the linear scan on 3D graphs with dense
   neighborhoods, on integer grids (ties) and at a `BigInteger` scale; a test that every
   leaf keeps at least the true answer for its corners and center.
3. **Benchmarks** (when asked): tune `T`, `K`, `maxDepth` and the budget; decide 4D.
4. **Linear-scan improvements** for `D ≥ 4` (section 5), if benchmarks show a gain.
5. **Parallel build** of the map and of the 2D sort, with the parallel work.

`TODO.md`'s convex-hull item would be replaced by this note's decision, and its open
question about the kernel bound in 3D kept (section 4.8).

## 7. Decisions for the author

1. Adopt the direction map for 3D instead of the convex hull and Dobkin–Kirkpatrick?
2. Add P2 for any sign to MODEL.md §7 (used to build indexes only), with conformance cases?
3. Per-vertex choice: map only for vertices with at least `T` neighbors, linear scan for the
   rest?
4. Higher dimensions: linear scan for `D ≥ 5`; 4D decided by benchmarks?

## 8. References

- D. P. Dobkin and D. G. Kirkpatrick. Fast detection of polyhedral intersection.
  *Theoretical Computer Science* 27 (1983); and the hierarchical representation for
  extreme-point queries in `O(log n)` that followed.
- G. M. Ziegler. *Lectures on Polytopes*. Springer, 1995. Cyclic and neighborly polytopes,
  the upper bound theorem, the trigonometric moment curve.
- The sign of a sum of square roots: decidable by repeated squaring for a fixed number of
  terms; its complexity for many terms is a long-standing open problem (see, for example,
  the discussion in E. D. Demaine, J. S. B. Mitchell and J. O'Rourke, *The Open Problems
  Project*, problem 33).
