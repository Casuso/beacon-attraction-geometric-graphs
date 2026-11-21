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
      help the steepest step, which is a query on neighbor directions, not positions.

## API (deferred)
- [ ] `int? FindVertex(params coordinates)`: which vertex is at this position, if any.
      Lets users merge repeated points on purpose
      (`g.FindVertex(x, y) ?? g.AddVertex(x, y)`), while `AddVertex` keeps rejecting
      coincident vertices (a new vertex at an occupied position is a different, invalid
      vertex, unlike an existing edge). Linear scan in v1. Add only if needed.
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
- [ ] The cost of building results (`docs/research/parallel-benchmarks.md`, section 5): a node
      object and a child list per vertex cost more than the steps in the forest and the
      attracted trees, and cause garbage collections that limit their parallel speedup. Cheap
      options: count a tree's vertices while building it (the constructor walks every node),
      and size each child list from the steps. A larger one, an API decision: results backed
      by arrays (a parent per vertex), with node objects made on demand.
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
