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
- [ ] Faster validation of a vertex against every edge. A coincident vertex is found by a
      hash set of the vertex ids by position, and the vertices that can lie inside a new
      or moved edge by looking up its lattice points (MODEL.md §2, "Validation"). The
      check of an added or moved vertex against every edge still scans, `O(E)`, with an
      integer bounding-box filter before the exact test. It costs when vertices are added
      after edges (a graph grown vertex by vertex) and when vertices move. Add an index
      only if a real need appears; then a multilevel grid with power-of-two cells: an edge
      goes on the smallest level whose cell size covers its longest extent, in at most
      `2^d` cells, and a point is looked up in one cell per level (exact shifts on
      `Int128`, a dictionary per level). It suits 2D and 3D; in higher dimensions the
      scan is better. Not chosen: an R-tree (much more code, and its split heuristics
      compare box areas, products of `d` extents, which need `BigInteger`) and a k-d tree
      (segments, updates). Spatial indexes do not help the steepest step, which is a
      query on neighbor directions, not positions.

## API (deferred)
- [ ] `int? FindVertex(params coordinates)`: which vertex is at this position, if any.
      Lets users merge repeated points on purpose
      (`g.FindVertex(x, y) ?? g.AddVertex(x, y)`), while `AddVertex` keeps rejecting
      coincident vertices (a new vertex at an occupied position is a different, invalid
      vertex, unlike an existing edge). On a validated graph, the validator's position set
      answers it in expected `O(1)`; without validation, a linear scan. Add only if needed.
- [ ] Vertex removal. If added: ids stay stable and are never reused (tombstones);
      `ToFrozen()` packs vertices and translates ids. Removing a vertex with edges:
      cascade or refuse, to decide then. See `docs/API.md`.

## Future (not v1)
- [ ] Neighbor index thresholds (`docs/API.md`, "Scanning small vertices"): measured only
      on Arm64 (Apple M1 Pro), in `Int128`, from 2D to 6D. Measure again on x64 and in
      `BigInteger`, and above 6D, where `d·(d + 1)` is an extrapolation.
- [ ] If backing up turns out to dominate a step of the cone k-d tree, consider the
      direction map (candidate lists per cell, decided when it is built); see
      `docs/research/neighbor-index-dimensions.md`.
- [ ] The parallel attracted tree on 2D graphs gains only about 1.3× on 8 threads
      (`docs/research/parallel-benchmarks.md`, section 8): its sequential start, the hand-off,
      the per-level merge and the final sort remain sequential. Measure which dominates before
      changing anything; 3D trees, whose steps cost more, gain about 3.9×.
- [ ] The vertex-kernel bound `O(V²(1 + log(E/V)))` assumes a logarithmic step. The cone
      k-d tree is logarithmic when directions are spread out, `O(deg u)` at worst: decide
      whether MODEL.md §9 states a 3D bound.

## Research
- [x] Vertex kernel, faster algorithms: [`docs/research/vertex-kernel.md`](docs/research/vertex-kernel.md).
      Decided: v1 uses the move-to-front order (MODEL.md §9) and dead zones are in the
      spec (MODEL.md §6, result 4). Not planned: the witness-side k-d tree search and the
      range-searching structures (complex, and no gain for dense graphs).
      Still open, for interest only: a reduction from Hopcroft's problem.

## Project (deferred)
- [x] Repository name: `beacon-attraction-geometric-graphs`.
- [ ] Package names (NuGet, PyPI) and license.
