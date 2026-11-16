# TODO

Agreed decisions live in [`docs/MODEL.md`](docs/MODEL.md); the roadmap is in
[`PLAN.md`](PLAN.md). This file only tracks what is still open.

## Model edge cases

All edge cases needed for v1 are decided (MODEL.md §2 M2, §4, §8): collinear input is
allowed unless a vertex lies inside an edge; violations are rejected; coincident
positions are rejected; validation can be disabled; degenerate graphs follow the
definitions; ties and right angles follow R2, R3 and R9.

Possible variants for later:
- [ ] Crossings treated as junctions (instead of pass-through).
- [ ] Automatic edge splitting when a vertex lies inside an edge (instead of rejection).
- [ ] Faster validation than `O(V·E)`. v1 uses one linear scan (coincidence and vertex
      inside an edge) with an integer bounding-box filter before the exact collinearity
      test, behind an internal validator interface. No extra structures: they would
      duplicate the coordinates. Decide after the Phase 2
      benchmarks whether to add a spatial index for "which edges contain this point?" and
      "which vertices lie on this segment?": preferably an R-tree (any graph shape, any
      dimension, supports moves and edge removal); a uniform grid is the simpler
      alternative. A k-d tree is a poor fit (segments, updates). Spatial indexes do not
      help the greedy step, which is a query on neighbor directions, not positions.

## Scope (deferred)
- [ ] Edge attraction. The scope is vertex attraction only. If edges come back, restore
      from the thesis and commit `00805ba`:
      - `A_E(b)` (edges whose interior points all reach `b`), `A(b) = A_V(b) ∪ A_E(b)`,
        `K(G) = {b : A(b) = V ∪ E}`;
      - `uv ∈ A_E(b)` ⇔ `uv` reaches an endpoint (P3) that is in `A_V(b)`;
      - `b ∈ K(G)` ⇔ `b ∈ K_V(G)` and every edge reaches one of its endpoints;
      - a vertex inside the band of any edge (`0 < n < m`) is not in `K(G)`, which gives
        candidate elimination with at most `2d` survivors per vertex (4 in 2D);
      - `K(G)` in `O(V²(1 + log(E/V)))` in 2D, by counting reaching edges;
      - edge fates: "reaches `w`", or the edge's own dead point, reported in the order the
        caller names the edge (points approach it from both sides).

## API (deferred)
- [ ] `int? FindVertex(params coordinates)`: which vertex is at this position, if any.
      Lets users merge repeated points on purpose
      (`g.FindVertex(x, y) ?? g.AddVertex(x, y)`), while `AddVertex` keeps rejecting
      coincident vertices (a new vertex at an occupied position is a different, invalid
      vertex, unlike an existing edge). Linear scan in v1. Add only if needed.
- [ ] Dead point storage (decide when implementing the attraction results): store
      `DeadPointEnd` as its edge plus P3's integers `n` and `m`, and compute the exact
      point and its `decimal` coordinates only when asked. `ExactPoint` would then become a
      static helper. Today it holds the computed fraction (numerators over `m·10^k`, in
      `BigInteger`, because the numerators can exceed `Int128`).
- [ ] Vertex removal. If added: ids stay stable and are never reused (tombstones);
      `Freeze()` packs vertices and translates ids. Removing a vertex with edges:
      cascade or refuse, to decide then. See `docs/API.md`.

## Future (not v1)
- [ ] 3D neighbor index: extreme-point queries on the convex hull of the unit
      neighbor directions (Dobkin–Kirkpatrick), `O(log d)` per greedy step.
      Needs an exactness strategy (floating-point filter + exact P1/P2 verify).
- [ ] Prove/verify that the vertex-kernel bound `O(V²(1 + log(E/V)))` carries
      over to 3D with that index.
- [ ] 3D counting of reaching edges (`r·g ≤ 0`) is half-space range counting:
      no free `O(log d)` analog; evaluate if ever needed.

## Research
- [x] Vertex kernel, faster algorithms: [`docs/research/vertex-kernel.md`](docs/research/vertex-kernel.md).
      Decided: v1 uses the move-to-front order (MODEL.md §9) and dead zones are in the
      spec (MODEL.md §6, result 4). Not planned: the witness-side k-d tree search and the
      range-searching structures (complex, and no gain for dense graphs).
      Still open, for interest only: a reduction from Hopcroft's problem.

## Project (deferred)
- [x] Repository name: `beacon-attraction-geometric-graphs`.
- [ ] Package names (NuGet, PyPI) and license.
