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
      (2026-11-24), and kept. Rust's are Arm64 only too (`docs/RUST-API.md`, "Measured").
      Still to measure on x64, which needs a native x64 machine,
      such as the CI runners of Phase 4: Rosetta 2 on Apple Silicon translates x64 code, so
      it would time the translator.

## Python (deferred)

What the C# version has and the Python one does not yet. (Precomputed steps: done,
`docs/PYTHON-API.md`, "Neighbor indexes", item 4.)

- **Parallel queries: decided against** in the pure-Python package (2026-11-28;
  `docs/PYTHON-API.md`, "Parallelism"). On free-threaded Python its loops ran only 1.6 to
  2.3 times faster on threads, at best (`docs/research/python-free-threading.md`). Parallel
  queries belong to the Rust-backed package (`PLAN.md`, "Later options"). To revisit only if
  a later Python scales the measurement (`python/benchmarks/free_threading.py`) much
  better.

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
  have wide levels and already gain 3.9 to 7.8×.

### Rust

What the measurements of phase 9 showed and left for later (`docs/PERFORMANCE.md`, "Rust";
`docs/RUST-API.md`, "Measured").

- **A parallel 2D tree whose threads stay awake between levels.** Rust's parallel 2D tree
  runs 1.1 to 1.7 times faster on eight threads on `king-grid-90k`, where C#'s runs 3.6
  times faster; the 3D trees gain 4 to 6 times, as C#'s. A timed copy of the search, since
  removed, showed (2026-11-29):
  - **The parallel passes are three quarters of the time** (11.6 of 15.3 ms on eight
    threads): one per level, 128 levels of a median of 695 vertices, about 100 µs of work
    each.
  - **The other threads join each pass about 45 µs after it starts** (90th percentile:
    62 µs). Rayon's idle workers go to sleep after 33 yields, a few microseconds here, and
    the merge between two levels alone takes about 15 µs. Wider levels absorb the delay: the
    passes gain 2.1 times at a median of 2,055 vertices (`king-grid-1m`), 4 times at 3,458
    (`grid-3d-64k`).
  - **Not the cause:** false sharing (claims and steps on cache lines of their own changed
    nothing), the list of children per vertex (a buffer per thread saved at most 5%), the
    final sort (0.6 ms) and the sequential start (1.1 ms).

  Rayon has no setting for when its workers sleep (`ROUNDS_UNTIL_SLEEPY`, a constant of
  rayon-core), and patching it would not reach the crate's users. The fix would be one
  parallel region for the whole phase, its threads spinning between levels. It is safe only
  if the calling thread never waits for a helper to start: a barrier that needs every thread
  can deadlock two queries sharing a pool. Left as is: about twice the code of today's phase,
  for about 10 ms on a 2D grid of 90,000 vertices. C#'s array of next vertices
  (`docs/research/parallel-benchmarks.md`, section 9, variant 2) alone would save 2 to 3 ms
  of the 15.
- **A query's hand-off costs about 13 µs** (`run_with` into the pool of `threads(n)`), so a
  `_with` query on a small graph is slower than the plain one. With
  `ParallelOptions::default()` there is no hand-off per query, but rayon hands off each
  parallel loop run from outside a pool on its own. To weigh: handing off at a query's first
  parallel loop only, and once per query for `default()` too.
- **Freezing takes 1.2 to 1.5 times C#'s time on one thread.** The angular sort and the tree
  arrangement build a direction vector on the heap for every neighbor; to measure, then try
  the directions in place. The component table is built from the source graph, a vector per
  vertex, where C#'s reads the frozen copy's packed arrays: it adds 160 ms to freezing
  `random-geometric-2d-1m`, C#'s 65 ms (2026-11-30).
- **An empty kernel where every vertex is a candidate takes 1.5 times C#'s time on one
  thread, 2.7 times on eight** (0.24 ms against 0.16 and 0.085 on `random-geometric-2d-2k`,
  2026-11-30). A frozen copy keeps its components, so its kernel makes no graph search, and
  a directed graph with no vertex reached by all tests no candidate (0.5 to 1 ms before,
  now none). What remains is where every vertex is a candidate, as in an undirected graph:
  each candidate makes a search of its own, and a Rust search allocates its buffers; one
  search per thread, retargeted for each candidate, would allocate once. To measure.
- **A mutable graph's component searches hash with SipHash**, std's default:
  `component_kernel` and `is_in_component_kernel` mark the vertices of the component in a
  `HashSet`. A multiplicative hasher, about fifteen lines in the crate and no new dependency,
  would hash a vertex with one multiplication. To measure.

## Web playground

- [x] **Show the components' kernels in the drawing** (done 2026-12-05: filled, with a dashed
      ring, while the graph's kernel has a solid one) when the graph's kernel is empty (for
      2026-12-04). Today the Kernel tab draws only the graph's kernel: its vertices filled and
      ringed (`web/site/js/canvas.js`, the kernel ring). When it is empty because the graph is
      disconnected, each component's own kernel appears only as text in the panel's component
      list ("kernel {…}"), so the drawing shows nothing to look at. To design first
      (docs/WEB.md, feature 6): mark each component's kernel on its vertices, in that component's
      color or with its own ring, with a legend entry ("component kernel") that says it is not
      the graph's; and whether hovering a component in the panel highlights its kernel too.
- [x] **Color a cover by the beacon each vertex reaches in the fewest steps.** Done 2026-12-05;
      the hovered or selected vertex's beacons show in the panel, not the status line, as the
      Attraction tab's path does. Today the engine
      colors a vertex by the smallest-id beacon that attracts it (`cover()` in
      `web/engine/src/playground.rs`), which means nothing and can paint a beacon in another's
      color: in the README's graph, cover {1, 4}, vertex 4 (a beacon) is filled with beacon 1's
      color inside its own ring, and the panel credits beacon 4 with 1 vertex instead of 3.
      Instead: the beacon whose attraction path from the vertex has the fewest steps, so a
      beacon is always its own color (0 steps); ties to the smaller id. Not the nearest beacon
      by Euclidean distance: it ignores the graph, and would draw the beacons' Voronoi diagram,
      which says nothing about attraction. With it, two additions that stay off the canvas:
      - **Hover:** the status line lists every beacon that attracts the vertex, and why it is
        drawn as one ("Vertex 4: attracted by beacons 1 and 4; drawn as 4, which it reaches in
        0 steps (1 in 1 step)").
      - **The panel:** each beacon's count is every vertex it attracts, and how many another
        beacon attracts too ("Beacon 4: 3 vertices, 2 shared"); a vertex no other beacon
        attracts is why that beacon is needed.
      No extra mark on the canvas for vertices that several beacons attract (decided against).
- [x] **The canvas hint runs into the drawing at narrower widths.** Done 2026-12-05: one line
      between the edge and the measured view controls, ending in "…" if it does not fit, with
      shorter texts (it fits at 1280 px in 2D and at 1440 px in 3D). At about 1280 px wide, the
      hint at the canvas's bottom (`.hint`, `web/site/style.css`) wraps onto two lines and
      covers the lowest vertex's label; at the designed 1440 px it fits on one. The view's fit
      keeps 64 px clear at the bottom (`fit` in `web/site/js/view.js`), enough for one line
      only: keep the hint to one line (shorter text, or truncated), or clear room for two.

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
- [x] Package names (NuGet, PyPI, crates.io) and license: PLAN.md, Phase 0.
