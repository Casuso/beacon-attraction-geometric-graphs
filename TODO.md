# TODO

Agreed decisions live in [`docs/MODEL.md`](docs/MODEL.md); the roadmap is in
[`PLAN.md`](PLAN.md). This file only tracks what is still open.

## Model edge cases

All edge cases needed for v1 are decided (MODEL.md §2 M2, §4, §8): collinear input is
allowed unless a vertex lies inside a segment; violations are rejected; coincident
positions are rejected; validation can be disabled; degenerate graphs follow the
definitions; ties and right angles follow R2, R3 and R9.

## Future (not v1)
- [ ] Neighbor index thresholds and leaf sizes (`docs/CSHARP-API.md`, "Scanning small
      vertices"): measured on Arm64 (Apple M1 Pro) in `Int128` and `BigInteger`, from 2D to 6D
      (2026-11-24), and kept. Still to measure on x64, which needs a native x64 machine,
      such as the CI runners of Phase 4: Rosetta 2 on Apple Silicon translates x64 code, so
      it would time the translator.

## Python (deferred)

What the C# version has and the Python one does not yet.

- [ ] **Parallel queries:** an optional `workers` argument on the queries that gain from it,
      with the same results (`docs/PYTHON-API.md`, "Parallelism"). Threads first, which run
      truly in parallel only on free-threaded Python (`python3.14t`); processes only if
      needed, which pay only for the coarse loops (a tree or a kernel candidate per item).
      To measure first: the gain on free-threaded Python, and whether the default build's
      users need processes. C# gains 5 to 9× on forests with eight threads
      (`docs/PERFORMANCE.md`).
- [ ] **Precomputed steps:** `to_frozen` with an index argument, as C#'s
      `NeighborIndexKind.Precomputed` (`docs/PYTHON-API.md`, "Neighbor indexes", item 4).
      Estimated, not measured: a kernel about 10 to 15× faster (C#: 17 to 80×), because a
      table removes only the neighbor search and Python's own work per step remains (about
      0.2 µs against 3.7 µs for a whole step today). Filling the table costs about one full
      kernel (about 15 s at 2,000 vertices) and 4·V² bytes, so it pays only when one graph
      answers several costly kernel queries. To measure first: the kernel loop over a table,
      to confirm the per-step estimate.

## Possible features (low priority)

Ideas that could make queries faster, not planned.

- **Direction map** for 3D: cells of the directions `ub` can take, each keeping the few
  neighbors that can be the steepest in it, so a step never backs up
  (`docs/research/neighbor-index-dimensions.md`). By operation count, backing up is about
  70% of a cone k-d tree step, and a map would cut a step's multiplications 3 to 6 times.
  It needs a new predicate in MODEL.md (P2 for any sign), much more memory and a much
  slower `ToFrozen`; 3D forests would gain at most about 2×.
- **`|uv|²` stored** with each neighbor entry of the frozen copy, from 3D on: a step skips
  `d` multiplications for every neighbor that descends, in the cone k-d tree and the scan
  alike (about 19% fewer per 3D step, by operation count). It costs 16 bytes per link: a
  3D graph of a million vertices and average degree 16 goes from about 150 MB to about
  400 MB (a `long` where the coordinates allow it would halve that, with a second storage
  path).
- **Floating-point filter** in front of the exact predicates (MODEL.md §8.2): evaluate each
  decision in `double` with a proven error bound, and fall back to the exact path when the
  difference is within the bound (ties and right angles always are). Results never change.
  It pays mainly on the `BigInteger` path (coordinates past the `Int128` bound: over 31 bits
  in 2D, about 20 from 3D), where a step costs 3 to 5 times an `Int128` one; on the `Int128`
  path the gain is small or none. It needs a proven bound for every decision (P1, both P2
  forms, P3, the angular order, the face order and the half-space test), counting the
  rounding of coordinates above 2^53, property tests against the exact path, and a change
  to the CLAUDE.md rule on `double` (no decision from a `double` without a proven bound).
- **Beacon tree in parallel for large, narrow trees** (`docs/CSHARP-API.md`, "Parallel
  execution", "Strategies"): `AttractionBeaconTree` goes parallel only at a level of 256
  vertices, so a large tree whose levels stay narrow, such as a cycle's (two vertices per
  level), runs sequentially on any number of threads. Direction-optimizing search (Beamer, Asanović and Patterson,
  SC 2012): once about `V / cores` steps are spent with no wide level, compute every
  remaining vertex's step in parallel, as the forest does, and keep the vertices whose paths
  lead into the tree (4.3× on the cycle in the cost model). Same result, so MODEL.md does
  not change. It needs a large narrow scenario (such as a cycle of a million vertices),
  property tests against the sequential tree, and a measured trigger. It pays only for
  graphs with long chains (paths, cycles, polygons, spirals); the scenarios' large trees
  have wide levels and already gain 3.5 to 8.5×.

## Research
- [x] Vertex kernel, faster algorithms: [`docs/research/vertex-kernel.md`](docs/research/vertex-kernel.md).
      Decided: v1 uses the move-to-front order (MODEL.md §9) and dead zones are in the
      spec (MODEL.md §6, result 4). Not planned: the witness-side k-d tree search and the
      range-searching structures (complex, and no gain for dense graphs).
- [x] Cover heuristics: [`docs/research/cover-heuristics.md`](docs/research/cover-heuristics.md).
      Decided: `GreedyCover` is its pool greedy with pruning and swaps (MODEL.md §9). Not
      planned: dominating sets, picks by the hull or by depth, and local search over every
      attracted set.
- [ ] Possible future analysis: **farthest-first seeds** for the greedy cover, each round's
      seed the uncovered vertex farthest from the beacons chosen so far. In the research
      they gave better covers on denser random graphs (1.64 times the minimum against 2.31
      in 2D at degree 10), but with the early greedy, whose candidates were only the seed
      and its neighbors; the random candidates and the swaps of the current one may leave
      little to gain. It costs a pass over every vertex per round, to keep each one's
      distance to the nearest chosen beacon: about 400 million distances for the 417
      beacons of `random-geometric-2d-1m`. Worth it only if a measurement shows a clear gain.

## Project (deferred)
- [x] Repository name: `beacon-attraction-geometric-graphs`.
- [ ] Package names (NuGet, PyPI) and license.
