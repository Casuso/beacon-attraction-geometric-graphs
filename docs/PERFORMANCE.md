# Performance

What the library's calls cost on the shared benchmark scenarios
([`scenarios/`](../scenarios/README.md)), from 2,000 to a million vertices, in each
implementation: C#, Python and Rust. These are measurements on one machine, not guarantees: times
depend on the machine, the graph and the beacon. Every implementation runs the same calls on the
same scenarios, on the same machine, so their numbers can be set side by side.

## Setup

- Apple M1 Pro (8 performance and 2 efficiency cores), 32 GB of memory, macOS 26.7.
- Queries run on the frozen copy, with the index chosen by dimension (the circular order in 2D,
  the cone k-d tree from 3D), from the scenario's central beacon.
- Each time is the median of several runs after a warm-up, measured with a stopwatch: five runs,
  or three on the graphs of a million vertices, and more for the calls that take microseconds.
  Building a graph is timed once. The covers run three times, or once on the graphs of a
  million vertices.
- All three ran on 2026-11-30, one after the other, after the frozen copies began keeping
  their components (MODEL.md §9, "Components"): freezing builds the component table, and the
  kernel queries and the covers' kernel tests read it instead of searching the graph. The last
  bullet of each language's section compares with its run before (C#: 2026-11-24, and
  2026-11-27 for the covers; Python: 2026-11-27 and 2026-11-28; Rust: 2026-11-28). In C# and
  Rust no other change has touched freezing or the kernels since.
- **C#:** .NET 10.0.6, Release build. "1 / 8 threads": sequential (no `ParallelOptions`), then
  `new ParallelOptions { MaxDegreeOfParallelism = 8 }`. Some times vary from run to run with no
  change in the code: in the run of 2026-11-24 the 2D forests took up to 19% longer on one
  thread, and `king-grid-90k`'s 1.8 times as long.
- **Python:** CPython 3.14.7, one thread: the pure-Python package is sequential
  ([`PYTHON-API.md`](PYTHON-API.md), "Parallelism"; why:
  [`research/python-free-threading.md`](research/python-free-threading.md)). The runs of one measurement stop once they
  add up to ten seconds, and a call of a second or more is its own warm-up, so the slowest calls
  ran once or twice.
- **Rust:** Rust 1.100.1, the bench profile (Cargo's release settings). "1 / 8 threads": the
  plain call, which is sequential, then its `_with` twin with `ParallelOptions::threads(8)`.
  As in Python's report, a call of a second or more is its own warm-up. The neighbor indexes'
  scan out-degrees and leaf sizes and the parallel thresholds are Rust's own, measured on the
  same machine ([`RUST-API.md`](RUST-API.md), "Measured").

To reproduce, from the repository root:

```
python3 tools/scenarios/build.py
cd dotnet
dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- report
cd ../python
uv run python benchmarks/report.py
cd ../rust
cargo bench --bench report
```

The generator takes about three minutes. The C# report takes about fifteen minutes, twelve of
them for the greedy covers of the largest graphs; the Python report takes about an hour, more
than half of it for those same two covers; the Rust report takes about seven minutes. Each
report takes scenario names to run only those. For BenchmarkDotNet's finer statistics on the scenarios of about 100,000 vertices, on 1,
2, 4 and 8 threads, run the C# query benchmarks instead: `-- --filter '*ForestBenchmarks*'`, or `AttractionTreeBenchmarks`,
`ToFrozenBenchmarks`, `KernelBenchmarks` and `GreedyCoverBenchmarks`.

## Side by side

On one thread: C# / Rust / Python.

| Scenario | Build, validated | Freeze | Forest | Beacon tree | Greedy cover |
|---|--:|--:|--:|--:|--:|
| `king-grid-90k` | 112 ms / 122 ms / 1.35 s | 23.7 ms / 34.2 ms / 658 ms | 14.1 ms / 12.6 ms / 412 ms | 24.3 ms / 29.4 ms / 507 ms | 26.8 ms / 13.0 ms / 517 ms |
| `random-geometric-2d-100k` | 352 ms / 312 ms / 2.95 s | 54.5 ms / 63.8 ms / 1.27 s | 20.7 ms / 17.9 ms / 589 ms | 11.3 ms / 9.5 ms / 157 ms | 5.14 s / 4.97 s / 96.83 s |
| `random-geometric-3d-50k` | 167 ms / 158 ms / 1.54 s | 44.9 ms / 62.6 ms / 919 ms | 36.7 ms / 21.8 ms / 742 ms | 44.6 ms / 31.3 ms / 832 ms | 2.44 s / 1.75 s / 45.10 s |
| `grid-3d-64k` | 127 ms / 194 ms / 2.09 s | 70.7 ms / 92.6 ms / 2.03 s | 42.1 ms / 23.6 ms / 926 ms | 65.6 ms / 47.7 ms / 1.14 s | 43.0 ms / 21.7 ms / 919 ms |
| `directed-random-geometric-2d-100k` | 422 ms / 374 ms / 3.33 s | 46.9 ms / 57.6 ms / 1.10 s | 19.8 ms / 16.3 ms / 540 ms | 412 µs / 187 µs / 3.4 ms | 5.19 s / 4.42 s / 76.28 s |
| `king-grid-1m` | 1.84 s / 2.12 s / 16.25 s | 281 ms / 402 ms / 7.54 s | 157 ms / 136 ms / 5.08 s | 290 ms / 362 ms / 6.40 s | 302 ms / 160 ms / 6.00 s |
| `random-geometric-2d-1m` | 7.34 s / 3.64 s / 33.15 s | 834 ms / 1.01 s / 14.87 s | 421 ms / 451 ms / 7.39 s | 18.5 ms / 19.1 ms / 200 ms | 82.30 s / 81.40 s / 1,197.32 s |
| `grid-3d-216k` | 497 ms / 857 ms / 6.94 s | 243 ms / 324 ms / 7.05 s | 143 ms / 78.1 ms / 3.22 s | 210 ms / 184 ms / 4.02 s | 148 ms / 74.3 ms / 3.19 s |
| `directed-random-geometric-2d-1m` | 9.42 s / 4.03 s / 35.25 s | 834 ms / 973 ms / 13.27 s | 442 ms / 377 ms / 7.23 s | 476 µs / 148 µs / 2.6 ms | 105.52 s / 98.31 s / 891.71 s |

- **Same answers.** Every beacon tree, kernel and greedy cover has the same size in all
  three, from the same algorithms and the same random draws (MODEL.md §9). Only a minimum
  cover stopped by its time limit can differ: the limit stops each search wherever it is.
- **On one thread, Rust's queries mostly take less time than C#'s:** the 3D forests 1.7 to 1.8
  times less and the 2D ones up to 1.2 times less, most beacon trees 1.1 to 1.4 times less and
  the directed graphs' small ones 2.2 to 3.2 times less, paths 2 to 13 times less, and greedy
  covers up to 2 times less (the grids', whose kernel test dominates). The 2D king's grids'
  trees take 20 to 25% longer, and `random-geometric-2d-1m`'s forest and tree 3 to 7% longer.
  **Building and validating** takes from 1.7 times longer (the 3D grids) to 2.3 times less (the
  random graphs of a million vertices), and **freezing** 1.2 to 1.5 times longer.
- **On eight threads C# gains more** (the tables below): its forests run 5 to 7 times faster
  than on one thread, Rust's 3 to 5. C#'s 2D forests then take up to 40% less than Rust's,
  and Rust's 3D ones up to 30% less than C#'s. Rust's parallel loops cost more to start on this
  machine ([`RUST-API.md`](RUST-API.md), "Measured"), which shows most in the 2D grids' trees:
  1.8 to 3.3 times faster on eight threads, where C#'s are 3.9 to 5.8.
- **Python takes 16 to 36 times longer than C# to query** a frozen graph: forests, the beacon
  trees that hold most of the graph, and kernels. A beacon tree that holds a small part of the
  graph, as in the random graphs, takes 5 to 14 times longer, and a greedy cover 8 to 22
  times. Building and validating takes only 4 to 17 times longer, and freezing 16 to 29 times:
  the exact angular sort and the tree arrangement are pure Python. Against the eight threads
  of C#, Python's forests take 100 to 170 times longer.

## C#

### Building and querying

| Scenario | Vertices | Links | Build, validated | ToFrozen 1 / 8 threads | Forest 1 / 8 | Beacon tree 1 / 8 | Tree size | Path | IsInKernel | Forest, mutable |
|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| `king-grid-90k` | 90,000 | 358,102 | 112 ms | 23.7 ms / 12.1 ms | 14.1 ms / 2.5 ms | 24.3 ms / 6.2 ms | 90,000 | 35 µs | 14.0 ms | 25.0 ms |
| `random-geometric-2d-100k` | 100,000 | 497,421 | 352 ms | 54.5 ms / 17.0 ms | 20.7 ms / 4.4 ms | 11.3 ms / 9.1 ms | 18,997 | 12 µs | 0.6 µs | 51.2 ms |
| `random-geometric-3d-50k` | 50,000 | 381,989 | 167 ms | 44.9 ms / 14.8 ms | 36.7 ms / 5.5 ms | 44.6 ms / 8.3 ms | 41,858 | 12 µs | 0.7 µs | 48.4 ms |
| `grid-3d-64k` | 64,000 | 789,516 | 127 ms | 70.7 ms / 25.2 ms | 42.1 ms / 6.0 ms | 65.6 ms / 9.0 ms | 64,000 | 17 µs | 43.1 ms | 71.1 ms |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | 422 ms | 46.9 ms / 23.4 ms | 19.8 ms / 4.0 ms | 412 µs / 371 µs | 479 | 11 µs | 1.3 µs | 48.8 ms |
| `king-grid-1m` | 1,000,000 | 3,992,906 | 1.84 s | 281 ms / 107 ms | 157 ms / 29.8 ms | 290 ms / 49.8 ms | 999,161 | 102 µs | 63.2 ms | 281 ms |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | 7.34 s | 834 ms / 257 ms | 421 ms / 65.5 ms | 18.5 ms / 17.3 ms | 22,414 | 25 µs | 0.2 µs | 1.34 s |
| `grid-3d-216k` | 216,000 | 2,711,876 | 497 ms | 243 ms / 85.6 ms | 143 ms / 20.2 ms | 210 ms / 26.9 ms | 216,000 | 29 µs | 147 ms | 240 ms |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | 9.42 s | 834 ms / 476 ms | 442 ms / 69.5 ms | 476 µs / 484 µs | 361 | 34 µs | 1.4 µs | 1.03 s |

- **Build, validated:** `AddVertex` for every vertex, then `AddEdge` or `AddArc` for every
  link, with validation on (MODEL.md §2). The vertices go first: a vertex added before any
  link has no segment to be checked against.
- **ToFrozen:** the immutable copy, its index and its components.
- **Forest:** `AttractionForest(b)`, the end of every vertex.
- **Beacon tree:** `AttractionBeaconTree(b)`, the attracted set, whose size is in **Tree size**.
- **Path:** `AttractionPath(b, v)` for one vertex.
- **IsInKernel:** `IsInKernel(b)`, which answers at once when the kept components show that
  some vertex cannot reach `b`, and otherwise stops at the first vertex that fails.
- **Forest, mutable:** the forest on the mutable graph, which scans every neighbor of every
  vertex instead of searching an index.

### Kernels

A kernel costs up to V² steps (MODEL.md §9), so these scenarios have about 2,000 vertices.

| Scenario | Vertices | Links | Kernel 1 / 8 threads | Kernel size | IsInKernel | Precomputed: ToFrozen 8 threads | Precomputed: Kernel 1 / 8 |
|---|--:|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 251 ms / 34.3 ms | 2,000 | 134 µs | 49.4 ms | 16.9 ms / 2.4 ms |
| `king-grid-2k` | 2,025 | 7,831 | 539 ms / 75.3 ms | 1,610 | 322 µs | 102 ms | 7.9 ms / 1.1 ms |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 158 µs / 85 µs | 0 | 0.5 µs | 105 ms | 56 µs / 42 µs |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 0.1 µs / 0.1 µs | 0 | 0.0 µs | 95.6 ms | 0.1 µs / 0.1 µs |

- **Kernel:** `Kernel()`, and the number of vertices in it.
- **IsInKernel:** for the central beacon.
- **Precomputed:** `ToFrozen(NeighborIndexKind.Precomputed)` computes every vertex's step
  toward every beacon once (4·V² bytes), and the kernel then looks them up.

### Covers

`MinimumCover` computes a beacon tree for every vertex of a component without a kernel vertex,
then searches (MODEL.md §9). So it runs only on the scenarios of about 2,000 vertices, with its
search stopped at 10 s. `GreedyCover` runs on all of them. Like `MinimumCover`, it first
tests each component's kernel, and it covers components of at most 256 vertices exactly; the
scenarios' largest components are all larger, so they take its greedy.

| Scenario | Vertices | Links | MinimumCover 1 / 8 threads | Minimum | GreedyCover 1 / 8 threads | Greedy |
|---|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 150 µs / 93 µs | 1 | 141 µs / 93 µs | 1 |
| `king-grid-2k` | 2,025 | 7,831 | 318 µs / 118 µs | 1 | 317 µs / 127 µs | 1 |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 1.13 s / 405 ms | 4 | 49.2 ms / 10.6 ms | 5 |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 10.00 s / 10.00 s | 15 (≥ 12) | 47.4 ms / 13.1 ms | 19 |
| `king-grid-90k` | 90,000 | 358,102 | — | — | 26.8 ms / 3.3 ms | 1 |
| `random-geometric-2d-100k` | 100,000 | 497,421 | — | — | 5.14 s / 1.05 s | 59 |
| `random-geometric-3d-50k` | 50,000 | 381,989 | — | — | 2.44 s / 485 ms | 3 |
| `grid-3d-64k` | 64,000 | 789,516 | — | — | 43.0 ms / 6.2 ms | 1 |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | — | — | 5.19 s / 1.29 s | 494 |
| `king-grid-1m` | 1,000,000 | 3,992,906 | — | — | 302 ms / 40.2 ms | 1 |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | — | — | 82.30 s / 18.84 s | 417 |
| `grid-3d-216k` | 216,000 | 2,711,876 | — | — | 148 ms / 20.9 ms | 1 |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | — | — | 105.52 s / 26.68 s | 4,569 |

- **MinimumCover:** `MinimumCover(TimeSpan.FromSeconds(10))`. "15 (≥ 12)": the search stopped
  at the limit with a cover of 15 beacons, and a minimum cover has at least 12.
- **Runs:** the median of three, or a single run on the graphs of a million vertices.
- **Minimum, Greedy:** the number of beacons.

### What the numbers say

- **A million vertices is routine.** Building and validating a graph of a million vertices
  takes 2 to 9 seconds, with 4 to 6.7 million links. Freezing it takes 0.3 to 0.85 s on one
  thread, 0.1 to 0.5 s on eight. Its forest then takes 0.15 to 0.45 s on one thread, and
  under 0.07 s on eight.
- **Freeze a graph before querying it often.** The frozen copy's forest is 1.3 to 3.2 times
  faster than the mutable graph's, and freezing on one thread costs what one to four forests
  save.
- **Forests parallelize well:** 5 to 7 times faster on eight threads.
- **A beacon tree gains from threads when it holds most of the graph.** The grids' trees and
  the 3D random graph's, 84% of their graph or more, run 3.9 to 7.8 times faster on eight
  threads. The other trees, a fifth of their graph or less, gain little or nothing, and take
  under 20 ms anyway.
- **A path costs 11 to 102 µs.** `IsInKernel(b)` takes about a microsecond in the random
  graphs: it answers at once when the kept components show that some vertex cannot reach `b`
  (the 2D ones), and otherwise stops at the first vertex that `b` does not attract (the 3D
  one). When `b` attracts most of the graph, as at a grid's center, it walks from nearly every
  vertex: 14 to 147 ms on the grids.
- **Kernels grow with V².** At 2,000 vertices, a kernel that holds most of the graph takes
  0.25 to 0.54 s on one thread, or 34 to 75 ms on eight. An empty kernel comes back in
  0.16 ms where every vertex is a candidate and each fails at its first witnesses (the 2D
  random graph), and at once where no vertex is reached by all (its directed copy).
- **Precomputed steps make such a kernel 15 to 68 times faster.** Building them takes 49 to
  102 ms on eight threads, more than one kernel costs there, so they pay off when a graph
  with a costly kernel answers several kernel queries.
- **A kernel vertex makes either cover quick.** Both covers start with the early-exit test, so
  the line and the grid of 2,000 vertices take under a third of a millisecond, and the grids of
  up to a million vertices take 3 to 40 ms on eight threads with `GreedyCover`, for their
  single beacon: 7 to 8 times faster than on one thread.
- **Without a kernel vertex, the minimum cover is costly.** On the 2D random graph of 2,000
  vertices, `MinimumCover` computes 2,000 trees and then searches: 1.1 s for 4 beacons, where
  `GreedyCover` takes 49 ms for 5. On its directed copy the search had not finished after
  10 s (15 beacons found, at least 12 needed); the greedy cover has 19, in 47 ms.
- **The greedy cover reaches a million vertices.** The random graphs, which have no kernel
  vertex, need from 3 to 4,569 beacons: 0.5 to 1.3 s at 50,000 to 100,000 vertices on eight
  threads, and 19 to 27 s at a million. Eight threads make it 4 to 5 times faster than one
  there.
- **Kept components, against the run before them.** Freezing builds the component table on one
  thread ([`CSHARP-API.md`](CSHARP-API.md), "Components"). An undirected freeze takes up to 10%
  longer on one thread. A directed one takes 50 to 70% longer, as its table also finds the
  vertices reached by all of each component, by three more graph searches: 834 ms instead of
  495 for `directed-random-geometric-2d-1m`, and on eight threads 2.2 to 2.8 times as long
  (476 ms instead of 170). In return, the kernel queries make no graph search, and answer at
  once where the table leaves no candidate: the directed random graph's kernel went from
  0.38 ms to under a microsecond, and the 2D one's from 0.24 ms to 0.16. The covers' kernel
  tests read the table too, where they searched the graph on one thread: `GreedyCover` on the
  grids takes 9 to 32% less on one thread than before, and 2.3 to 3.3 times less on eight.

## Python

The calls are those of the C# tables, under their Python names.

### Building and querying

| Scenario | Vertices | Links | Build, validated | to_frozen | Forest | Beacon tree | Tree size | Path | is_in_kernel | Forest, mutable |
|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| `king-grid-90k` | 90,000 | 358,102 | 1.35 s | 658 ms | 412 ms | 507 ms | 90,000 | 571 µs | 392 ms | 680 ms |
| `random-geometric-2d-100k` | 100,000 | 497,421 | 2.95 s | 1.27 s | 589 ms | 157 ms | 18,997 | 71 µs | 0.2 µs | 1.18 s |
| `random-geometric-3d-50k` | 50,000 | 381,989 | 1.54 s | 919 ms | 742 ms | 832 ms | 41,858 | 183 µs | 7.1 µs | 964 ms |
| `grid-3d-64k` | 64,000 | 789,516 | 2.09 s | 2.03 s | 926 ms | 1.14 s | 64,000 | 249 µs | 910 ms | 1.55 s |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | 3.33 s | 1.10 s | 540 ms | 3.4 ms | 479 | 60 µs | 0.2 µs | 857 ms |
| `king-grid-1m` | 1,000,000 | 3,992,906 | 16.25 s | 7.54 s | 5.08 s | 6.40 s | 999,161 | 1.6 ms | 1.39 s | 7.97 s |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | 33.15 s | 14.87 s | 7.39 s | 200 ms | 22,414 | 72 µs | 0.2 µs | 13.77 s |
| `grid-3d-216k` | 216,000 | 2,711,876 | 6.94 s | 7.05 s | 3.22 s | 4.02 s | 216,000 | 191 µs | 3.17 s | 5.37 s |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | 35.25 s | 13.27 s | 7.23 s | 2.6 ms | 361 | 88 µs | 0.3 µs | 10.83 s |

### Kernels

| Scenario | Vertices | Links | kernel | Kernel size | is_in_kernel | Precomputed: to_frozen | Precomputed: kernel |
|---|--:|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 8.95 s | 2,000 | 4.3 ms | 8.90 s | 455 ms |
| `king-grid-2k` | 2,025 | 7,831 | 15.51 s | 1,610 | 8.7 ms | 17.93 s | 402 ms |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 4.0 ms | 0 | 2.0 µs | 19.86 s | 809 µs |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 121 µs | 0 | 0.3 µs | 18.08 s | 121 µs |

- **Precomputed:** `to_frozen(index=NeighborIndexKind.PRECOMPUTED)` computes every vertex's
  step toward every beacon once (4·V² bytes, one run), and the kernel then looks them up.

### Covers

| Scenario | Vertices | Links | minimum_cover | Minimum | greedy_cover | Greedy |
|---|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 4.4 ms | 1 | 4.7 ms | 1 |
| `king-grid-2k` | 2,025 | 7,831 | 8.5 ms | 1 | 8.5 ms | 1 |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 20.03 s | 4 (≥ 2) | 760 ms | 5 |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 10.00 s | 16 (≥ 12) | 821 ms | 19 |
| `king-grid-90k` | 90,000 | 358,102 | — | — | 517 ms | 1 |
| `random-geometric-2d-100k` | 100,000 | 497,421 | — | — | 96.83 s | 59 |
| `random-geometric-3d-50k` | 50,000 | 381,989 | — | — | 45.10 s | 3 |
| `grid-3d-64k` | 64,000 | 789,516 | — | — | 919 ms | 1 |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | — | — | 76.28 s | 494 |
| `king-grid-1m` | 1,000,000 | 3,992,906 | — | — | 6.00 s | 1 |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | — | — | 1,197.32 s | 417 |
| `grid-3d-216k` | 216,000 | 2,711,876 | — | — | 3.19 s | 1 |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | — | — | 891.71 s | 4,569 |

- **minimum_cover:** `minimum_cover(time_limit=10)`. "4 (≥ 2)": the search stopped at the
  limit with a cover of 4 beacons, and a minimum cover has at least 2. On
  `random-geometric-2d-2k`, the 2,000 attracted sets take 15.6 s and the reductions 3.9 s, so
  the limit has passed before the search begins: the call returns the search's starting cover
  after about 20 s. Without a limit, the search then takes 0.35 s and proves 4 minimum.

### What the numbers say

- **A million vertices works, at Python's pace.** Building and validating a graph of a million
  vertices takes 16 to 35 seconds, freezing it 7.5 to 15 s, and its forest 5 to 7.4 s.
- **Freeze a graph before querying it often.** The frozen copy's forest is 1.3 to 2.0 times
  faster than the mutable graph's, and freezing costs what two to four forests save.
- **A path costs 60 µs to 1.6 ms.** `is_in_kernel(b)` takes 0.2 or 0.3 µs in the 2D random
  graphs, where the kept components show that some vertex cannot reach `b`, 7 µs in the 3D
  one, where it stops at the first vertex that `b` does not attract, and 0.4 to 3.2 s on the
  grids, where `b` attracts nearly every vertex.
- **Kernels grow with V².** At 2,000 vertices, a kernel that holds most of the graph takes 9 to
  16 s. An empty one takes 4 ms where every vertex is a candidate and each fails at its first
  witnesses (the 2D random graph), and 0.12 ms where no vertex is reached by all (its directed
  copy): the witnesses' order is built, and no candidate tested.
- **Precomputed steps make such a kernel 20 to 39 times faster:** 0.4 to 0.46 s instead of 9 to
  16 s. Building them takes 9 to 20 s, about what one such kernel costs, so they pay off from
  the second kernel query on the same graph. Where the kernel is empty, as in the random
  graphs, it takes at most 4 ms on either copy, and the 18 to 20 s of building are lost.
- **A kernel vertex makes either cover quick:** 4 to 9 ms at 2,000 vertices, and 0.5 to 6 s
  with `greedy_cover` on the grids of up to a million vertices, for their single beacon.
- **Without a kernel vertex, the minimum cover is costly** even before its search: 20 s on
  the 2D random graph of 2,000 vertices, where `greedy_cover` takes 0.76 s for 5 beacons. On
  its directed copy the search had not finished after 10 s (16 beacons found, at least 12
  needed); the greedy cover has 19, in 0.82 s.
- **The greedy cover reaches a million vertices, slowly.** The random graphs need from 3 to
  4,569 beacons: 45 to 97 s at 50,000 to 100,000 vertices, and 15 to 20 minutes at a million.
- **Kept components, against the run before them.** `to_frozen()` builds the component table
  ([`PYTHON-API.md`](PYTHON-API.md), "Kernel"): an undirected freeze takes 3 to 8% longer, a
  directed one 25 to 39% longer, as its table also finds the vertices reached by all of each
  component, by three more graph searches (13.3 s instead of 9.6 for
  `directed-random-geometric-2d-1m`). The precomputed steps also changed `to_frozen()` between
  the two runs, so a part of the few percent may be theirs. In return, the kernel queries make no graph search: the
  directed random graph's kernel went from 2.0 ms to 0.12, and `is_in_kernel` answers at once
  where the table shows that some vertex cannot reach `b`.

## Rust

The calls are those of the C# tables, under their Rust names: "1 / 8 threads" is the plain call,
then its `_with` twin with `ParallelOptions::threads(8)`.

### Building and querying

| Scenario | Vertices | Links | Build, validated | to_frozen 1 / 8 threads | Forest 1 / 8 | Beacon tree 1 / 8 | Tree size | Path | is_in_kernel | Forest, mutable |
|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| `king-grid-90k` | 90,000 | 358,102 | 122 ms | 34.2 ms / 10.1 ms | 12.6 ms / 3.9 ms | 29.4 ms / 16.3 ms | 90,000 | 14 µs | 10.1 ms | 15.7 ms |
| `random-geometric-2d-100k` | 100,000 | 497,421 | 312 ms | 63.8 ms / 23.3 ms | 17.9 ms / 4.8 ms | 9.5 ms / 8.5 ms | 18,997 | 2.2 µs | 0.0 µs | 34.0 ms |
| `random-geometric-3d-50k` | 50,000 | 381,989 | 158 ms | 62.6 ms / 13.9 ms | 21.8 ms / 4.3 ms | 31.3 ms / 8.0 ms | 41,858 | 4.4 µs | 0.2 µs | 26.5 ms |
| `grid-3d-64k` | 64,000 | 789,516 | 194 ms | 92.6 ms / 18.0 ms | 23.6 ms / 4.4 ms | 47.7 ms / 8.2 ms | 64,000 | 6.0 µs | 22.2 ms | 40.1 ms |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | 374 ms | 57.6 ms / 31.8 ms | 16.3 ms / 4.9 ms | 187 µs / 185 µs | 479 | 1.7 µs | 0.0 µs | 25.2 ms |
| `king-grid-1m` | 1,000,000 | 3,992,906 | 2.12 s | 402 ms / 167 ms | 136 ms / 37.4 ms | 362 ms / 111 ms | 999,161 | 43 µs | 35.2 ms | 174 ms |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | 3.64 s | 1.01 s / 358 ms | 451 ms / 109 ms | 19.1 ms / 18.6 ms | 22,414 | 2.2 µs | 0.0 µs | 728 ms |
| `grid-3d-216k` | 216,000 | 2,711,876 | 857 ms | 324 ms / 66.0 ms | 78.1 ms / 14.4 ms | 184 ms / 24.2 ms | 216,000 | 4.9 µs | 74.5 ms | 136 ms |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | 4.03 s | 973 ms / 534 ms | 377 ms / 102 ms | 148 µs / 152 µs | 361 | 2.7 µs | 0.0 µs | 551 ms |

### Kernels

| Scenario | Vertices | Links | kernel 1 / 8 threads | Kernel size | is_in_kernel | Precomputed: to_frozen 8 threads | Precomputed: kernel 1 / 8 |
|---|--:|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 151 ms / 20.9 ms | 2,000 | 78 µs | 19.3 ms | 7.9 ms / 1.2 ms |
| `king-grid-2k` | 2,025 | 7,831 | 398 ms / 55.6 ms | 1,610 | 235 µs | 53.0 ms | 7.6 ms / 1.2 ms |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 242 µs / 229 µs | 0 | 0.1 µs | 60.7 ms | 49 µs / 195 µs |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 0.0 µs / 19 µs | 0 | 0.0 µs | 54.7 ms | 0.0 µs / 11 µs |

- **Precomputed:** `to_frozen_with(NeighborIndexKind::Precomputed, &options)` computes every
  vertex's step toward every beacon once (4·V² bytes), and the kernel then looks them up.

### Covers

| Scenario | Vertices | Links | minimum_cover 1 / 8 threads | Minimum | greedy_cover 1 / 8 threads | Greedy |
|---|--:|--:|--:|--:|--:|--:|
| `line-2k` | 2,000 | 1,999 | 80 µs / 64 µs | 1 | 79 µs / 92 µs | 1 |
| `king-grid-2k` | 2,025 | 7,831 | 239 µs / 76 µs | 1 | 237 µs / 82 µs | 1 |
| `random-geometric-2d-2k` | 2,000 | 9,587 | 957 ms / 242 ms | 4 | 41.6 ms / 10.1 ms | 5 |
| `directed-random-geometric-2d-2k` | 2,000 | 12,800 | 10.01 s / 10.00 s | 15 (≥ 12) | 41.8 ms / 10.6 ms | 19 |
| `king-grid-90k` | 90,000 | 358,102 | — | — | 13.0 ms / 1.8 ms | 1 |
| `random-geometric-2d-100k` | 100,000 | 497,421 | — | — | 4.97 s / 901 ms | 59 |
| `random-geometric-3d-50k` | 50,000 | 381,989 | — | — | 1.75 s / 289 ms | 3 |
| `grid-3d-64k` | 64,000 | 789,516 | — | — | 21.7 ms / 3.0 ms | 1 |
| `directed-random-geometric-2d-100k` | 100,000 | 663,816 | — | — | 4.42 s / 994 ms | 494 |
| `king-grid-1m` | 1,000,000 | 3,992,906 | — | — | 160 ms / 23.8 ms | 1 |
| `random-geometric-2d-1m` | 1,000,000 | 4,992,301 | — | — | 81.40 s / 15.50 s | 417 |
| `grid-3d-216k` | 216,000 | 2,711,876 | — | — | 74.3 ms / 9.9 ms | 1 |
| `directed-random-geometric-2d-1m` | 1,000,000 | 6,655,994 | — | — | 98.31 s / 21.03 s | 4,569 |

- **minimum_cover:** `minimum_cover(Some(Duration::from_secs(10)))`. "15 (≥ 12)": the search
  stopped at the limit with a cover of 15 beacons, and a minimum cover has at least 12.

### What the numbers say

- **A million vertices is routine.** Building and validating a graph of a million vertices
  takes 2.1 to 4.0 seconds. Freezing it takes 0.4 to 1.0 s on one thread, 0.17 to 0.53 s on
  eight. Its forest then takes 0.14 to 0.45 s on one thread, and under 0.11 s on eight.
- **Freeze a graph before querying it often.** The frozen copy's forest is 1.2 to 1.9 times
  faster than the mutable graph's. The mutable graph's linear scan is quick in Rust, so
  freezing on one thread costs what 4 to 13 forests save, and on eight 1 to 4.
- **Forests run 3 to 5 times faster on eight threads** (C#: 5 to 7). On one thread, the 3D
  forests take 1.7 to 1.8 times less than C#'s and the 2D ones up to 1.2 times less, but
  `random-geometric-2d-1m`'s 7% more. On eight threads, C#'s 2D forests take up to 40% less
  than Rust's, and Rust's 3D ones up to 30% less than C#'s.
- **A beacon tree gains from threads when it holds most of the graph, more in 3D.** The 3D
  trees, 84% of their graph or more, run 3.9 to 7.6 times faster on eight threads (C#: 5.4 to
  7.8); the 2D grids' 1.8 to 3.3 times, where C#'s run 3.9 to 5.8 times faster. Their parallel
  phase is about 125 levels, each a parallel loop, and a parallel loop's start costs tens of
  microseconds here ([`RUST-API.md`](RUST-API.md), "Measured"; [`TODO.md`](../TODO.md)). The
  other trees, a fifth of their graph or less, never go parallel, and take under 20 ms.
- **A path costs 1.7 to 43 µs.** `is_in_kernel(b)` takes 0.2 µs or less in the random
  graphs: it answers at once when the kept components show that some vertex cannot reach `b`
  (the 2D ones), and otherwise stops at the first vertex that `b` does not attract (the 3D
  one). When `b` attracts most of the graph, as at a grid's center, it walks from nearly every
  vertex: 10 to 75 ms on the grids.
- **Kernels grow with V².** At 2,000 vertices, a kernel that holds most of the graph takes 0.15
  to 0.4 s on one thread, or 21 to 56 ms on eight, 1.35 to 1.7 times less than C#'s. An empty
  kernel takes 0.24 ms where every vertex is a candidate and each fails at its first witnesses
  (the 2D random graph), 1.5 times C#'s time on one thread and 2.7 times on eight
  ([`TODO.md`](../TODO.md)), and none where no vertex is reached by all (its directed copy).
- **Precomputed steps make such a kernel 17 to 52 times faster:** about 8 ms instead of 150 to
  400 ms, or 1.2 ms on eight threads. Building them on eight threads takes about what one such
  kernel takes there, so they pay off from the second kernel query on the same graph. Where
  the kernel is empty, as in the random graphs, they save under 0.2 ms, and their 55 to 61 ms
  of building are lost.
- **A kernel vertex makes either cover quick.** Both covers start with the early-exit test, so
  the line and the grid of 2,000 vertices take under a quarter of a millisecond, and the grids
  of up to a million vertices take 13 to 160 ms with `greedy_cover` on one thread, 1.8 to
  24 ms on eight, for their single beacon: 6.7 to 7.5 times faster (C#: 6.9 to 8.1).
- **Without a kernel vertex, the minimum cover is costly.** On the 2D random graph of 2,000
  vertices, `minimum_cover` computes 2,000 trees and then searches: 0.96 s for 4 beacons, or
  0.24 s on eight threads, where `greedy_cover` takes 42 ms for 5, or 10 ms. On its directed
  copy the search had not finished after 10 s (15 beacons found, at least 12 needed); the
  greedy cover has 19, in 42 ms.
- **The greedy cover reaches a million vertices.** The random graphs, which have no kernel
  vertex, need from 3 to 4,569 beacons: 0.3 to 1.0 s at 50,000 to 100,000 vertices on eight
  threads, and 15 to 21 s at a million. Eight threads make it 4 to 6 times faster than one
  there.
- **A `_with` query costs about 13 µs more to start than the plain one**, its hand-off to the
  pool ([`RUST-API.md`](RUST-API.md), "Measured"): on the smallest calls the eight-thread column
  is the slower one, as in the empty kernel of `directed-random-geometric-2d-2k`, 19 µs
  against under 0.1, or `greedy_cover` on `line-2k`, 92 µs against 79.
- **Kept components, against the run before them.** `to_frozen` builds the component table on
  one thread, from the source graph ([`RUST-API.md`](RUST-API.md), "Kernel"): on one thread an
  undirected freeze takes 2 to 19% longer, a directed one 35 to 39% longer, as its table also
  finds the vertices reached by all of each component, by three more graph searches (973 ms
  instead of 698 for `directed-random-geometric-2d-1m`). On eight threads a directed freeze
  takes 2.7 to 3.3 times as long (534 ms instead of 161), and an undirected one up to 2.2
  times. In return, the kernel queries make no graph search, where they searched with a
  `HashSet` before: the directed random graph's kernel went from 0.94 ms to under 0.1 µs and
  the 2D one's from 0.54 ms to 0.24, and `greedy_cover` on the grids takes 1.9 to 2.1 times less
  on one thread and 8 to 10 times less on eight.
