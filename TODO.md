# TODO

Agreed decisions live in [`docs/MODEL.md`](docs/MODEL.md); the roadmap is in
[`PLAN.md`](PLAN.md). This file only tracks what is still open.

## Model edge cases

All edge cases needed for v1 are decided (MODEL.md §2 M2, §4, §8): collinear input is
allowed unless a vertex lies inside a segment; violations are rejected; coincident
positions are rejected; validation can be disabled; degenerate graphs follow the
definitions; ties and right angles follow R2, R3 and R9.

## Future (not v1)
- [ ] Neighbor index thresholds and leaf sizes (`docs/API.md`, "Scanning small vertices"):
      measured on Arm64 (Apple M1 Pro) in `Int128` and `BigInteger`, from 2D to 6D
      (2026-11-24), and kept. Still to measure on x64, which needs a native x64 machine,
      such as the CI runners of Phase 4: Rosetta 2 on Apple Silicon translates x64 code, so
      it would time the translator.

## Covers

Open questions from the heuristics research
([`docs/research/cover-heuristics.md`](docs/research/cover-heuristics.md), section 5).

- [ ] **Kernels in the greedy cover.** When kernel vertices are rare (about 1% of them on 2D
      random geometric graphs of degree 14), `GreedyCover` can return two beacons where one
      is enough. A kernel test with a budget, such as the steps the greedy spent, would close
      the gap. It would also make it faster where kernel vertices are common: on `line-2k`
      and `king-grid-2k`, `MinimumCover` finds one in 0.3 to 0.6 ms with the early-exit test,
      while `GreedyCover` takes 8 to 17 ms, since its first round computes about twenty
      whole trees. It could come with the hybrid of PLAN.md, Phase 5: the exact path for the
      components small enough.
- [ ] **`MinimumCover`'s starting cover.** The greedy cover its search starts from is neither
      pruned nor swapped. Both would tighten the search, and improve the result whenever the
      time limit stops it.
- [ ] **Sparse attracted sets in `MinimumCover`.** On graphs with small basins (trees, sparse
      random graphs), the `n²` bits of the sets limit it, not the trees: sorted lists would
      let it go much further.
- [ ] **Farthest-first seeds** for the greedy: better on denser random graphs, but they need
      the distances to every chosen beacon.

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
- **Beacon tree in parallel for large, narrow trees** (`docs/API.md`, "Parallel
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

## Project (deferred)
- [x] Repository name: `beacon-attraction-geometric-graphs`.
- [ ] Package names (NuGet, PyPI) and license.
