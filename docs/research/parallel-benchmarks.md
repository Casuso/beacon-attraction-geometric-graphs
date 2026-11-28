# Parallel benchmarks

Research note, November 2026. It is not part of the specification. It measures the parallel
versions (`docs/CSHARP-API.md`, "Parallel execution") to set their provisional thresholds,
choose between three designs of the parallel attracted tree, and report speedups.

**Status: decided (2026-11-21): all four decisions of section 6 are applied** (section 7).
Section 9 (2026-11-21) measures the parallel 2D tree; its three decisions are applied.

## 1. Setup

- **Machine:** Apple M1 Pro, 8 performance and 2 efficiency cores, .NET 10, Arm64, Release.
- **Tool:** BenchmarkDotNet, default job, in process (`--inProcess`). Timings are means. The
  counts and shares in sections 4 and 5 come from the program's `analyze` mode (stopwatch,
  median of 7 runs after 2 warm-ups), so they are approximate.
- **Arithmetic:** every family runs in `Int128`.
- **Garbage collector:** BenchmarkDotNet's default, the workstation collector, except where
  section 5 says server GC.
- **Code:** `dotnet/benchmarks/BeaconAttraction.Benchmarks/Tuning` (`TuningGraphs`,
  `ParallelOverheadBenchmarks`, `Analysis`), and the query benchmarks
  `AttractionTreeBenchmarks`, `ForestBenchmarks`, `ToFrozenBenchmarks` and
  `KernelBenchmarks` as of commit `a3374b7`: they ran on these families then, and run on the
  shared scenarios (`scenarios/`) now. Graphs are built without validation; the generators
  avoid what validation would reject (a vertex inside an edge).

**Graph families** (the beacon is the vertex nearest the middle):

| Family | Vertices | Edges | Mean degree | Index | Beacon tree | Levels | Widest level | Levels ≥ 64 |
|---|---|---|---|---|---|---|---|---|
| `grid2d`: 300 × 300 king's grid, jittered | 90,000 | 358,089 | 8.0 | circular | 89,975 | 157 | 1,185 | 146 |
| `grid3d`: 40³ grid, 26 neighbors | 64,000 | 789,516 | 24.7 | cone k-d tree | 64,000 | 20 | 8,666 | 19 |
| `rgg-dense`: random geometric graph | 100,000 | 496,121 | 9.9 | circular | 5,596 | 159 | 84 | 15 |
| `rgg-sparse`: random geometric graph | 100,000 | 149,415 | 3.0 | circular | 9 | 7 | 2 | 0 |
| `cycle`: points on a circle | 100,000 | 100,000 | 2.0 | circular | 99,511 | 49,755 | 2 | 0 |
| `line`: points on a line (kernels only) | 2,000 | 1,999 | 2.0 | circular | 2,000 | 1,000 | 2 | 0 |

The trees cover the cases that matter: huge and wide (`grid2d`, `grid3d`), medium with
narrow levels (`rgg-dense`), tiny (`rgg-sparse`), and huge but narrow (`cycle`).

## 2. Phase 1: when a parallel loop pays off

`ParallelLoop.For` forced to go parallel, on all cores, against the same loop run
sequentially. Each item costs 1, 8 or 64 steepest steps (a step on `grid2d` takes about
150 ns). Time of the parallel loop divided by the sequential one:

| Items | 1 step each | 8 steps each | 64 steps each |
|---|---|---|---|
| 8 | 4.14 | 1.06 | 0.45 |
| 16 | 3.42 | 0.77 | 0.27 |
| 32 | 1.81 | 0.54 | 0.25 |
| 64 | 1.15 | 0.35 | 0.21 |
| 128 | 0.73 | 0.26 | 0.20 |
| 256 | 0.48 | 0.21 | 0.18 |
| 512 | 0.32 | 0.19 | 0.16 |
| 1,024 | 0.23 | 0.15 | 0.14 |
| 2,048 | 0.18 | 0.14 | 0.13 |

Starting a parallel loop costs about 5–8 µs, so it pays off once the loop holds about
10 µs of work, and clearly from about 20 µs. For the thresholds:

- **`ParallelLoop.MinParallelCount` (1,024), loops of single steps (forest, `ToFrozen`):**
  at 1,024 items the parallel loop is already 4.3 times faster. At 256 it is twice as fast,
  at 128 1.4 times. **Lower it to 256.**
- **Kernels' `MinParallelCount` (64):** a failing candidate costs 1 to 2 steps on the random
  graphs (section 4), where 64 items are 1.15 times slower in parallel: about 1.5 µs lost.
  A candidate that tests many witnesses costs hundreds of steps, where parallel wins from 8
  items. The loss is negligible and the gain large. **Keep 64.**
- **`SequentialWitnesses` (128):** see section 4. **Keep 128.**
- **`Attraction.MinParallelLevel` (64):** a tree vertex costs about one step per neighbor,
  where parallel wins from about 16 items. But the hand-off has its own costs (section 3).
  **Raise it to 256**, with the tree design of section 6.

## 3. Phase 2: three designs of the parallel attracted tree

The central beacon's tree. Time in ms, and speedup over `main`'s sequential time:

| Design | Threads | `grid2d` | `grid3d` | `rgg-dense` | `rgg-sparse` | `cycle` |
|---|---|---|---|---|---|---|
| `main`: `ConcurrentDictionary` from the first level of 64 | 1 | 38.9 | 68.3 | 2.71 | 0.002 | 39.8 |
| | 2 | 49.1 (0.79×) | 53.1 (1.29×) | 3.20 (0.85×) | 0.002 | 40.1 (0.99×) |
| | 4 | 47.5 (0.82×) | 41.8 (1.63×) | 3.44 (0.79×) | 0.002 | 40.0 (0.99×) |
| | 8 | 50.5 (0.77×) | 38.0 (1.80×) | 3.49 (0.78×) | 0.002 | 39.8 (1.00×) |
| Sol1: arrays of the graph's size from the start | 1 | 36.2 (1.08×) | 64.0 (1.07×) | 2.60 (1.04×) | **0.028 (0.08×)** | 38.3 (1.04×) |
| | 2 | 29.3 (1.33×) | 38.7 (1.76×) | 2.87 (0.94×) | 0.028 | 37.6 (1.06×) |
| | 4 | 27.1 (1.44×) | 27.2 (2.51×) | 3.10 (0.87×) | 0.028 | 37.6 (1.06×) |
| | 8 | 31.0 (1.26×) | 21.3 (3.21×) | 3.16 (0.86×) | 0.028 | 37.6 (1.06×) |
| Sol2: shared work pool | 1 | 39.4 (0.99×) | 67.9 (1.01×) | 2.69 (1.01×) | 0.002 | 41.9 (0.95×) |
| | 2 | 60.8 (0.64×) | 75.2 (0.91×) | 2.75 (0.98×) | 0.002 | 42.3 (0.94×) |
| | 4 | 65.4 (0.60×) | 69.3 (0.99×) | 2.95 (0.92×) | 0.002 | 42.1 (0.94×) |
| | 8 | 70.1 (0.56×) | 64.3 (1.06×) | 4.33 (0.63×) | 0.002 | 42.2 (0.94×) |

- **`main`'s parallel phase makes the 2D trees slower,** about 0.8 times. Its shared
  `ConcurrentDictionary` adds an allocated entry per step and costlier lookups.
- **Sol1's arrays are the fastest parallel phase:** 1.44 times on `grid2d` and 3.21 times on
  `grid3d`. Its price is the small trees: arrays of the whole graph's size for a 9-vertex
  tree make it 14 times slower (28 µs instead of 2 µs).
- **Sol2's work pool loses everywhere,** down to 0.56 times: the shared queue and the idle
  workers' spinning cost more than they balance.
- **Medium trees with narrow levels (`rgg-dense`) lose in every design.** Their levels
  barely reach 64 vertices (at most 84), and the hand-off costs more than they gain.
- **The narrow tree (`cycle`) never goes parallel,** as expected.

The best combination is `main`'s sequential start (a `Dictionary`, so small trees stay
cheap), handing off later, at the first level of 256 or more vertices, to Sol1's parallel
phase (arrays with an atomic claim per step, two passes per level). Section 5 shows the
order holds with the server garbage collector too.

## 4. Phase 3: dead points, and where kernel candidates fail

**Dead points in the forest** (central beacon):

| Family | Trees | Dead points | Forest, sequential | Forest, 8 threads | Dead points' time | Share of 8 threads |
|---|---|---|---|---|---|---|
| `grid2d` | 4 | 0 | 39.7 ms | 28.9 ms | 0 | 0% |
| `grid3d` | 1 | 0 | 58.4 ms | 19.5 ms | 0 | 0% |
| `rgg-dense` | 708 | 27 | 53.7 ms | 33.4 ms | 0.06 ms | 0.2% |
| `rgg-sparse` | 22,412 | 112 | 51.2 ms | 52.0 ms | 0.28 ms | 0.5% |
| `cycle` | 128 | 0 | 34.3 ms | 23.8 ms | 0 | 0% |

Dead points take at most 0.5% of the forest. **Moving them into the parallel phase is not
worth it.**

**Where failing kernel candidates fail**, in the order `IsInKernel` tries witnesses (fewest
edges first), on graphs of about 2,000 vertices:

| Family | In kernel | Failing: median position | 90% | 99% | Failing after 128 |
|---|---|---|---|---|---|
| `grid2d` | 1,413 of 1,764 | 884 | 1,536 | 1,740 | 329 of 351 |
| `rgg-dense` | 0 of 2,000 | 0 | 0 | 0 | 0 |
| `rgg-sparse` | 0 of 2,000 | 0 | 0 | 0 | 0 |
| `cycle` | 1,376 of 2,000 | 1,000 | 1,797 | 1,981 | 583 of 624 |
| `line` | 2,000 of 2,000 | — | — | — | — |

Candidates either fail at the first or second witness (the random graphs) or test hundreds
of witnesses (the grid, the cycle, and every kernel member). The first 128 witnesses
(`SequentialWitnesses`) cost about 20 µs, twice to three times a parallel loop's start, and
catch every early failure. **Keep 128.**

## 5. Phase 4: speedups, and the garbage collector

Speedup over the sequential run of the same method, on 8 threads (`main`):

| Method | `grid2d` | `grid3d` | `rgg-dense` | `rgg-sparse` | `cycle` | `line` |
|---|---|---|---|---|---|---|
| `Kernel` (about 2,000 vertices) | 7.17× (419 → 58 ms) | | 1.03× (0.07 ms) | | | 7.37× (236 → 32 ms) |
| `IsInKernel` (about 2,000 vertices) | 2.96× | | 1.01× | | | 2.42× |
| `ToFrozen` | 3.62× (21.3 → 5.9 ms) | 2.85× (68.0 → 23.9 ms) | 4.42× (47.2 → 10.7 ms) | | | |
| `AttractionForest` | 1.44× (33.6 → 23.4 ms) | 2.91× (57.6 → 19.8 ms) | 1.53× | 1.30× | 1.19× | |
| `AttractionBeaconTree` | 0.77× | 1.80× | 0.78× | 1.0× | 1.0× | |

On the random graphs the kernels are fast in any mode: every candidate fails at once.

**The steps scale; the result objects do not.** Where the forest's time goes (`analyze`,
stopwatch):

| Family | Steps only, 1 → 8 threads | Forest, 1 → 8 threads (workstation GC) | Forest, 1 → 8 threads (server GC) |
|---|---|---|---|
| `grid2d` | 15.7 → 2.2 ms (7.1×) | 36.2 → 22.4 ms (1.6×) | 22.9 → 8.7 ms (2.6×) |
| `grid3d` | 42.4 → 5.7 ms (7.4×) | 57.0 → 20.0 ms (2.9×) | 46.5 → 10.0 ms (4.7×) |
| `rgg-dense` | 20.4 → 2.7 ms (7.6×) | 50.2 → 33.6 ms (1.5×) | 31.6 → 13.4 ms (2.4×) |
| `rgg-sparse` | 14.3 → 2.0 ms (7.2×) | 52.6 → 42.5 ms (1.2×) | 26.7 → 14.1 ms (1.9×) |
| `cycle` | 7.1 → 1.0 ms (7.1×) | 27.2 → 22.2 ms (1.2×) | 14.2 → 7.3 ms (1.9×) |

- **Steps alone scale about 7 times on 8 threads.**
- **Building the result costs more than the steps:** a node object and a child list per
  vertex, linked, then counted (the tree's constructor walks every node). With the
  workstation collector, a forest also triggers one or two generation-2 collections,
  which stop every thread.
- **Server GC (`<ServerGarbageCollector>true</ServerGarbageCollector>` in the application)
  roughly halves the forest's time,** sequential and parallel, and lifts its speedup. The
  library cannot choose the collector, but the documentation can recommend it.
- **Trees, server GC (`analyze`, 8 threads):** `main` 31.8 → 26.6 ms on `grid2d` (1.20×) and
  59.3 → 18.2 ms on `grid3d` (3.26×); Sol1 29.2 → 15.4 ms (1.90×) and 55.0 → 13.5 ms (4.07×).
  Sol1's parallel phase stays ahead.

## 6. Decisions for the author

1. **`ParallelLoop.MinParallelCount`: 1,024 → 256.** Keep the kernels' 64 and
   `SequentialWitnesses` 128.
2. **Attracted tree:** keep `main`'s sequential start, raise `MinParallelLevel` to 256, and
   replace the `ConcurrentDictionary` phase with Sol1's array phase (an atomic claim per
   step, two passes per level). Then delete both experiment branches (Sol2 loses everywhere,
   and Sol1's useful part is merged).
3. **Documentation:** recommend server GC for large graphs in parallel (CSHARP-API.md, "Parallel
   execution").
4. **Later, in TODO.md: the cost of building results.** It now dominates the forest and the
   trees. Cheap options: count a tree's vertices while building it, instead of walking it in
   the constructor; size each child list from the steps. A larger one: results backed by
   arrays (a parent per vertex), with node objects made on demand. That is an API decision.

Caveats: one machine (Arm64), `Int128` only, graphs of up to 100,000 vertices, and the
benchmark's default garbage collector. The numbers set thresholds and choose designs; they
are not a performance promise.

## 7. Applied

All four decisions were applied. The combined tree design (`main`'s sequential start, a
hand-off at the first level of 256 vertices, the arrays' parallel phase) checked with
`analyze` (stopwatch, 8 threads):

| Collector | `grid2d` | `grid3d` | `rgg-dense` | `rgg-sparse` | `cycle` |
|---|---|---|---|---|---|
| Workstation | 41.3 → 34.1 ms (1.21×) | 66.6 → 26.2 ms (2.54×) | 2.71 → 2.71 ms (1.00×) | 1.00× | 1.09× |
| Server | 31.6 → 16.5 ms (1.91×) | 59.7 → 19.4 ms (3.07×) | 1.0× | 1.0× | 1.04× |

The 2D trees now gain instead of losing, and medium trees no longer lose. `grid3d` gains a
little less than Sol1 alone, because its first levels (fewer than 256 vertices) run
sequentially. The experiment branches were deleted.

## 8. After the results became arrays

The cost of building results (section 5) led to a new result design: no node objects, but
each vertex's next vertex and end, in arrays (a path: its vertices in travel order and its
end; `docs/CSHARP-API.md`, "Attraction"). Measured again with `analyze` (stopwatch, central
beacon):

| Family | Forest, sequential | Forest, 8 threads | GCs per forest | Beacon tree, sequential → 8 threads |
|---|---|---|---|---|
| `grid2d` | 16.4 ms (was 36.2) | 2.8 ms (was 22.4): 5.9× | 0/0/0 (was 3/1/0) | 27.1 → 21.4 ms (1.27×; was 41.3 → 34.1) |
| `grid3d` | 41.7 ms (was 57.0) | 5.9 ms (was 20.0): 7.1× | 0/0/0 | 59.1 → 15.1 ms (3.91×; was 66.6 → 26.2) |
| `rgg-dense` | 22.4 ms (was 50.2) | 4.1 ms (was 33.6): 5.5× | 0/0/0 | 2.33 → 2.32 ms (stays sequential) |
| `rgg-sparse` | 17.0 ms (was 52.6) | 4.0 ms (was 42.5): 4.3× | 0/0/0 | (9 vertices) |
| `cycle` | 7.7 ms (was 27.2) | 1.7 ms (was 22.2): 4.5× | 0/0/0 | 13.7 → 14.4 ms (narrow, stays sequential) |

- **The forest now costs about what its steps cost** (steps alone: 15.8 ms sequential and
  2.2 ms on 8 threads on `grid2d`), and it causes no garbage collections.
- **The server collector no longer changes anything:** the same table with
  `DOTNET_gcServer=1` gives the same times within noise (`grid2d` forest: 16.6 and 3.6 ms).
  So the recommendation of decision 3 was withdrawn from `docs/CSHARP-API.md`.
- **The 2D tree still gains little in parallel** (1.27×): its sequential start (levels below
  256), the hand-off, the per-level merge and the final sort remain. Section 9 measures them.


## 9. Where the 2D tree's parallel time goes

Section 8 left open which part keeps the parallel 2D tree slow. Measured with the `tree`
mode of the benchmarks program (`TreeBreakdown`; `dotnet run -c Release --project
benchmarks/BeaconAttraction.Benchmarks -- tree`). It runs a copy of `ReverseSearch` and
`ReverseSearchInParallel` (beacon tree, `Int128`) with a stopwatch around each phase, and
variants of the parallel phase. Every run of every variant is checked against the library's
tree. Times are stopwatch medians of 9 runs after 2 warm-ups. The copy takes the library's
time within about 5%, and times move by about 5% between runs.

In this run the library's `grid2d` tree takes 25.4 ms sequentially and 13.6 ms on 8 threads
(1.87×; section 8 measured 1.27×, also with stopwatch medians).

**Where the time goes** (`grid2d`, the library's design, ms):

| Threads | Sequential start | Hand-off | Pass 1: claims and steps | Pass 2: children | Merge | Sort | Total |
|---|---|---|---|---|---|---|---|
| 1 | 1.12 | 0.27 | 17.24 | 3.56 | 2.26 | 3.20 | 27.66 |
| 2 | 1.03 | 0.03 | 9.33 | 2.23 | 2.44 | 3.22 | 18.29 |
| 4 | 1.06 | 0.02 | 5.74 | 1.81 | 2.36 | 3.13 | 14.12 |
| 8 | 1.07 | 0.03 | 4.75 | 2.82 | 2.44 | 3.20 | 14.31 |

- **The merge and the sort dominate the sequential parts:** 5.6 ms, 40% of the time on 8
  threads, the same at every thread count. The sort orders all 89,975 vertices of the tree
  with their next vertices; the merge appends each level's children to the result lists.
- **Pass 2 allocates a list for each vertex with children,** about 90,000 lists, and those
  cause the generation-0 collections a tree run triggers (1 or 2 per run).
- **Pass 1 does an atomic exchange for each neighbor visit,** and 87% of the visits find a
  vertex already claimed (about 90,000 claims in 716,000 visits).
- **The sequential start** (32 levels below 256 vertices, 4% of the tree) costs 1.1 ms.

**Variants of the parallel phase**, each adding to the previous one:

1. **Read before claiming:** a claim is read first, and the atomic exchange is tried only
   when it reads 0.
2. **An array of next vertices:** each vertex's next vertex goes into an array of the
   graph's size, the next level is collected in per-thread buffers, and the result is read
   off the array in vertex order (an `O(V)` scan, already ascending). No merge into result
   lists, no sort, no list per vertex.
3. **One pass per level:** the thread that claims a vertex computes its step and, if the
   step moves to a vertex of the current level, adds the vertex to the next level. A vertex
   claimed in an earlier level already has its step, and is added by the thread of the
   vertex it moves to. Claims and joins record their level, so each thread knows which case
   it is in. Each vertex is added exactly once, with no lock.
4. **Every step at once** (a bound, not a design): after the sequential start, the steps
   of every vertex not yet known in one parallel loop, as the forest does, then a
   sequential reverse search that only reads them. It also computes steps outside the tree,
   so it suits only trees that cover the graph, which is its best case here.

On 8 threads (ms):

| Variant | `grid2d` | `grid3d` |
|---|---|---|
| The library's design | 13.28 | 15.68 |
| 1 | 13.35 | 14.59 |
| 1 + 2 | 8.33 | 9.44 |
| 1 + 2 + 3 | 6.49 | 8.65 |
| 4 (bound) | 5.40 | 9.56 |

Speedup over the library's sequential tree (`grid2d` 25.44 ms, `grid3d` 61.81 ms):

| Threads | `grid2d`, library | `grid2d`, 1 + 2 + 3 | `grid3d`, library | `grid3d`, 1 + 2 + 3 |
|---|---|---|---|---|
| 2 | 18.86 ms (1.35×) | 11.14 ms (2.28×) | 34.40 ms (1.80×) | 27.92 ms (2.21×) |
| 4 | 14.86 ms (1.71×) | 7.76 ms (3.28×) | 21.87 ms (2.83×) | 14.78 ms (4.18×) |
| 8 | 13.58 ms (1.87×) | 6.72 ms (3.79×) | 15.61 ms (3.96×) | 8.45 ms (7.31×) |

- **Variant 2 is the main gain** (`grid2d`: 13.35 → 8.33 ms): it removes the merge and the
  sort, and with the lists per vertex, the collections.
- **Variant 3 halves the parallel loops** (238 → 126 on `grid2d`) and drops the second
  reading of every neighbor's step.
- **Variant 1** helps most on one thread (pass 1: 19.9 → 16.9 ms); on 8 threads it is
  within noise.
- **What remains** (`grid2d`, 8 threads, 1 + 2 + 3): pass 1 takes 78%, over 126 levels,
  each a parallel loop with a start of 5–8 µs (section 2) and a wait for its slowest
  thread; the sequential start takes 15%. The level-free bound gains only 1.1 ms more on
  `grid2d`, its best case, and loses on `grid3d`, whose sequential finish costs more than
  its levels save. Choosing between the two by a heuristic is not worth it.
- **The other families are unchanged:** `cycle` and `rgg-dense` never hand off (their
  levels stay below 256 vertices), and the variants change only the parallel phase.

**Decisions for the author:**

1. **Apply variants 1, 2 and 3 to `ReverseSearchInParallel`.** The trees are unchanged
   (the result is read off the array in vertex order, so the order levels are collected in
   does not matter), and the parallel property tests cover the phase. Memory: four arrays
   of the graph's size (20 bytes per vertex) instead of two (12 bytes), paid only after a
   hand-off.
2. **Keep the sort in the sequential path.** A tree that never hands off may be tiny (9
   vertices in `rgg-sparse`), and an array of the graph's size would make it slow
   (section 3). Reading large sequential trees off an array (`cycle`: the sort is 2.2 of
   11.5 ms) would need a size rule; not proposed now.
3. **Keep `MinParallelLevel` at 256.** The sequential start costs 1.1 ms on `grid2d`, and a
   lower threshold would hand off medium trees, which lose (section 3).

**Applied (2026-11-21):** all three decisions. The library's beacon tree, measured again with
the same tool (sequential, then 2, 4 and 8 threads):

| Family | Sequential | 2 threads | 4 threads | 8 threads |
|---|---|---|---|---|
| `grid2d` | 26.67 ms | 11.92 ms (2.24×) | 7.62 ms (3.50×) | 6.86 ms (3.89×) |
| `grid3d` | 63.48 ms | 28.62 ms (2.22×) | 15.13 ms (4.20×) | 8.57 ms (7.41×) |

`cycle` and `rgg-dense` are unchanged: they never hand off. The parallel property tests
pass, and each of three planted bugs in the joining rules (a vertex claimed in an earlier
level never joining, a vertex claimed in its level never joining, a joining vertex left
without its level) makes them fail.
