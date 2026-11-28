# Precomputed index

Research note, November 2026. It is not part of the specification. It measures the
precomputed index (`ToFrozen(NeighborIndexKind.Precomputed)`, `docs/CSHARP-API.md`, "Precomputed
steps"): what building its table costs, the parallel thresholds for steps that are lookups,
a change to the tree that lookups call for, and what each query gains.

**Status: applied (2026-11-21).** Section 3's thresholds are the index's defaults
(`PrecomputedIndex.DefaultThresholds`), and section 4's change to the tree is in the library.
Section 8 (2026-11-22): the frozen graph keeps the kernel tests' witness order.

## 1. Setup

- **Machine:** Apple M1 Pro, 8 performance and 2 efficiency cores, 32 GB, .NET 10, Arm64,
  Release.
- **Tool:** the `precomputed` mode of the benchmarks program (`PrecomputedAnalysis`;
  `dotnet run -c Release --project benchmarks/BeaconAttraction.Benchmarks -- precomputed
  all`). Stopwatch medians: each configuration is warmed up for at least 100 ms, then the
  configurations of one row are timed in interleaved rounds, with batches of the same number
  of calls (about 1 ms of the fastest), until each has 15 batches and 2 s have passed. Two
  full collections follow each table's build. Section 6 explains why each of these is needed.
- **Graphs:** the benchmark families (`TuningGraphs`, `docs/research/parallel-benchmarks.md`,
  section 1) at sizes the table allows: about 2,000 vertices (`grid2d` 1,764, `grid3d`
  1,728, `rgg-dense`, `cycle`, `line` 2,000), about 8,000 (`grid2d` 8,100, the others
  8,000), and 16,000 (`grid2d` 16,129, `cycle` 16,000). The central beacon. Every family runs
  in `Int128`.
- **Threads:** "8 threads" is `MaxDegreeOfParallelism = 8`.

## 2. Building the table

`V²` steps, one row per beacon, in parallel over the rows (ms):

| Family | Vertices | Table | `ToFrozen()`, 8 threads | Precomputed, sequential | Precomputed, 8 threads |
|---|---|---|---|---|---|
| `grid2d` | 1,764 | 12 MB | 2.0 | 512 | 71 |
| `grid3d` | 1,728 | 12 MB | 2.2 | 1,942 | 266 |
| `rgg-dense` | 2,000 | 16 MB | 0.3 | 728 | 93 |
| `cycle` | 2,000 | 16 MB | 0.1 | 248 | 35 |
| `line` | 2,000 | 16 MB | 0.1 | 245 | 35 |
| `grid2d` | 8,100 | 262 MB | 0.4 | — | 1,373 |
| `grid3d` | 8,000 | 256 MB | 2.7 | — | 5,770 |
| `rgg-dense` | 8,000 | 256 MB | 0.7 | — | 1,552 |
| `cycle` | 8,000 | 256 MB | 0.2 | — | 580 |
| `line` | 8,000 | 256 MB | 0.2 | — | 577 |

- **The rows scale:** 7.0–7.8 times faster on 8 threads.
- **A step costs what it costs in a query:** about 60–180 ns in 2D and 650 ns in 3D
  (`grid3d`: 1,942 ms for 3.0 million steps).
- **The table costs about one kernel query** of the `Automatic` copy (section 5): both are
  about `V²` steps when most candidates test most witnesses (`grid2d` 1,764: a kernel takes
  503 ms, the table 512 ms).

## 3. Thresholds

The thresholds were varied through a view of the same precomputed copy whose index reports
other values, so each table was built once. The tree is the exception (below and section
6). Time on 8 threads divided into the sequential time, over the twelve graphs:

| Threshold | Values tried | Result | Default |
|---|---|---|---|
| `StepLoop` (the forest's steps) | 1 (always parallel), 4,096, 16,384 | always parallel: 0.47–0.75× at every size up to 16,129 vertices | never |
| `SequentialWitnesses` (`IsInKernel`) | 128, 1,024, 4,096 | parallel witnesses: 0.63–0.92×, with one exception (1.12×: `cycle`, 2,000 vertices, after 1,024); `rgg-dense`, which fails at once: 1.0–1.1× | never |
| `KernelLoop` (the kernel's candidates) | 64, 256, 1,024 | 5.8–7.4× (`rgg-dense`: 1.0–1.3×); the three values within 5% of each other | 64 |
| `TreeLevel` (the tree's hand-off) | 256, 512, 1,024, 2,048, 4,096 | below | 256 |

- **A lookup costs a few nanoseconds,** so a loop of single steps holds too little work to
  pay for a parallel loop's start (5–8 µs) and its partitioning: the whole sequential forest
  of 16,129 vertices takes 116 µs, about 7 ns per vertex, and its second phase (following
  each vertex to its end) stays sequential anyway.
- **`IsInKernel` is mostly its witness order:** sorting the vertices by degree is 68–88% of
  the query (`grid2d` 8,100: 66 of 84 µs). Parallel witnesses cannot help with that (the
  order is now kept; section 8).
- **The kernel's candidates still cost thousands of lookups each**, so they go parallel as
  with computed steps.

**The tree's hand-off**, with section 4's sequential phase. Each hand-off level got its own
precomputed copy, built with it, and every call went straight to it (µs, 8 threads):

| Family | Vertices | Widest level | Hand-off at 256 | 512 | 1,024 | 4,096 (none) |
|---|---|---|---|---|---|---|
| `grid2d` | 1,764 | 159 | 91.4 | 91.5 | 91.7 | 91.7 |
| `grid3d` | 1,728 | 602 | 111 | 117 | 103 | 93.7 |
| `grid2d` | 8,100 | 351 | 377 | 416 | 411 | 401 |
| `grid3d` | 8,000 | 1,946 | 339 | 338 | 399 | 675 |
| `grid2d` | 16,129 | 495 | 793 | 942 | 933 | 913 |
| `cycle`, `line`, `rgg-dense` | 2,000–16,000 | 2–129 | the same code in every column | | | |

- **From 8,000 vertices, a hand-off at 256 is the fastest:** 1.06–2.0 times faster than none
  in this run, 1.2–2.8 times in an earlier one.
- **At 1,728 vertices it is within about 20% either way:** 18% slower here, 33% faster in the
  earlier run. A tree that small takes about 100 µs.
- **512 would give up the 2D gains:** those trees' widest levels are below 512.

This was with the parallel pass that claims each vertex. The claim-free pass (section 4) was
measured again in section 9: 256 stays, and now wins on every tree that reaches it.

## 4. The tree's sequential phase looks stored steps up again

With computed steps, the tree's sequential phase keeps each step it computes in a
`Dictionary`, so no step is computed twice. With stored steps that is backwards: reading the
dictionary costs more than reading the table. Two copies of the sequential search that
differ only in that dictionary (µs):

| Family | Vertices | Steps kept | Steps looked up again | Gain |
|---|---|---|---|---|
| `grid2d` | 1,764 | 82.5 | 56.7 | 1.46× |
| `grid3d` | 1,728 | 187 | 98.9 | 1.89× |
| `rgg-dense` | 2,000 | 80.6 | 42.2 | 1.91× |
| `cycle` | 2,000 | 64.4 | 46.1 | 1.40× |
| `grid2d` | 8,100 | 630 | 413 | 1.53× |
| `grid3d` | 8,000 | 1,133 | 644 | 1.76× |
| `rgg-dense` | 8,000 | 374 | 205 | 1.82× |
| `grid2d` | 16,129 | 1,366 | 915 | 1.49× |
| `cycle` | 16,000 | 610 | 435 | 1.40× |

So with a `PrecomputedIndex` the tree keeps no steps: `AttractionTree` and
`AttractionBeaconTree` pass the reverse search no dictionary (`null`), and the sequential
phase looks every step up again. Without a dictionary, the hand-off also goes to a parallel
pass with no claims (`Attraction.ReverseSearchReadingSteps`). Claims exist so that each step
is computed once, and a stored step is not computed. A vertex has one next vertex, in one
level at most, so only the thread expanding that vertex adds it, and the pass needs no
atomics and no array of steps.

The steps are reached through a local function, not a `Func<int, Step>`: through the
delegate, the library's tree took about 1.5 times as long as the same search calling the
step directly, since every neighbor paid a call the compiler could not inline.

## 5. Gains

The queries on the `Automatic` copy and on the precomputed one, with the defaults (µs):

| Family | Vertices | Query | `Automatic`, sequential | Precomputed, sequential | Gain | `Automatic`, 8 threads | Precomputed, 8 threads | Gain |
|---|---|---|---|---|---|---|---|---|
| `grid2d` | 1,764 | forest | 268 | 13.9 | 19× | 63.1 | 16.2 | 3.9× |
| | | beacon tree | 436 | 91.3 | 4.8× | 434 | 91.1 | 4.8× |
| | | `IsInKernel` | 270 | 17.0 | 16× | 99.7 | 18.6 | 5.4× |
| | | kernel | 503,442 | 6,405 | 79× | 69,991 | 1,042 | 67× |
| `grid3d` | 1,728 | forest | 1,194 | 14.5 | 83× | 198 | 15.6 | 13× |
| | | beacon tree | 1,601 | 178 | 9.0× | 900 | 132 | 6.8× |
| | | `IsInKernel` | 1,218 | 16.7 | 73× | 328 | 18.3 | 18× |
| | | kernel | 1,977,187 | 7,010 | 282× | 269,262 | 1,230 | 219× |
| `rgg-dense` | 2,000 | forest | 337 | 25.9 | 13× | 88.6 | 28.0 | 3.2× |
| | | beacon tree | 388 | 75.1 | 5.2× | 384 | 74.8 | 5.1× |
| | | `IsInKernel` | 15.5 | 15.5 | 1.0× | 16.0 | 15.8 | 1.0× |
| | | kernel | 101 | 101 | 1.0× | 101 | 101 | 1.0× |
| `cycle` | 2,000 | forest | 135 | 15.4 | 8.8× | 45.4 | 17.7 | 2.6× |
| | | beacon tree | 219 | 54.5 | 4.0× | 218 | 54.4 | 4.0× |
| | | `IsInKernel` | 74.3 | 15.5 | 4.8× | 47.9 | 17.4 | 2.8× |
| | | kernel | 207,512 | 7,155 | 29× | 28,455 | 1,104 | 26× |
| `line` | 2,000 | forest | 136 | 15.3 | 8.9× | 45.8 | 18.2 | 2.5× |
| | | beacon tree | 219 | 54.7 | 4.0× | 217 | 55.2 | 3.9× |
| | | `IsInKernel` | 135 | 19.8 | 6.8× | 56.2 | 19.4 | 2.9× |
| | | kernel | 239,565 | 8,271 | 29× | 32,816 | 1,259 | 26× |
| `grid2d` | 8,100 | forest | 1,222 | 62.3 | 20× | 283 | 68.2 | 4.1× |
| | | beacon tree | 2,178 | 560 | 3.9× | 1,550 | 464 | 3.3× |
| | | `IsInKernel` | 1,023 | 82.6 | 12× | 282 | 86.2 | 3.3× |
| | | kernel | — | 110,576 | | — | 16,195 | |
| `grid3d` | 8,000 | forest | 5,558 | 62.0 | 90× | 870 | 66.1 | 13× |
| | | beacon tree | 7,576 | 1,020 | 7.4× | 1,777 | 361 | 4.9× |
| | | `IsInKernel` | 5,736 | 89.0 | 64× | 988 | 91.3 | 11× |
| | | kernel | — | 138,769 | | — | 19,343 | |
| `rgg-dense` | 8,000 | forest | 1,455 | 97.0 | 15× | 337 | 96.0 | 3.5× |
| | | beacon tree | 1,215 | 288 | 4.2× | 1,212 | 288 | 4.2× |
| | | `IsInKernel` | 115 | 115 | 1.0× | 112 | 112 | 1.0× |
| | | kernel | — | 336 | | — | 339 | |
| `cycle` | 8,000 | forest | 537 | 59.7 | 9.0× | 173 | 62.6 | 2.8× |
| | | beacon tree | 893 | 272 | 3.3× | 911 | 284 | 3.2× |
| | | `IsInKernel` | 308 | 69.8 | 4.4× | 194 | 71.0 | 2.7× |
| | | kernel | — | 58,131 | | — | 8,201 | |
| `line` | 8,000 | forest | 531 | 60.2 | 8.8× | 170 | 63.0 | 2.7× |
| | | beacon tree | 875 | 264 | 3.3× | 864 | 261 | 3.3× |
| | | `IsInKernel` | 548 | 80.7 | 6.8× | 228 | 83.7 | 2.7× |
| | | kernel | — | 129,802 | | — | 17,449 | |

The `Automatic` kernel was timed on the small graphs only: from 8,000 vertices it takes
seconds.

- **The kernel gains most** (26–282 times), except where every candidate fails at the first
  witness (`rgg-dense`): it is almost only steps. From the second kernel
  query on, the table has paid for itself (section 2).
- **The forest gains 9–90 times sequentially.** On 8 threads the `Automatic` forest is
  parallel and the precomputed one is not (section 3), so the gain shrinks to 2.5–13 times.
- **`IsInKernel` gains 4–73 times,** except where every candidate fails at the first witness
  (`rgg-dense`), whose time is the witness sort on both copies. Section 8 removes that sort.
- **The beacon tree gains 3–9 times:** the rest of its time is building its levels and
  sorting its vertices.
- **3D gains most,** since a computed 3D step costs most.

## 6. How the measurements went wrong first

Each of these gave wrong answers before it was fixed:

1. **The first configuration timed paid for the warm-up.** Timed right after a table's build,
   it ran while the JIT was still optimizing and the first collections were moving the
   table's thousands of rows: the 1,764-vertex grid's tree measured 802 µs sequentially and
   97 µs through code that ran the same steps. Fixed by two full collections after each
   build, a warm-up of at least 100 ms per configuration, and interleaved rounds.
2. **The view that varies thresholds costs about 20 ns per tree vertex:** every vertex reads
   its neighbors through two interface calls instead of one, and the call site sees two graph
   types. That doubled narrow trees (`cycle`, 2,000 vertices: 48 against 96 µs), and the parallel phase spread it
   over the threads while the sequential one did not, which flattered parallel. Fixed, for
   the tree, by one real copy per hand-off level. The forest, the kernel and `IsInKernel` read
   neighbors rarely; their sequential-equivalent columns matched the direct calls within a few
   percent.
3. **Batch sizes taken during the warm-up differ:** the first configuration, measured slow,
   got smaller batches, so the first call of each batch (cold caches, with each copy's own
   table) weighed more in it. Fixed by one batch size per row, taken after the warm-up, and a
   column that repeats the sequential configuration last, as a check: it now matches the
   first within a few percent.
4. **Dynamic PGO spreads the results by about ±30%.** The JIT specializes a method for the
   calls it profiled first in the process. The same tree, on the same copy, took 58 or 104
   µs depending on whether options were passed, and with `DOTNET_TieredPGO=0` every variant
   took 88 µs. The precomputed kernel took 4.9 ms in one run and 6.4 ms in another, with the
   same code. An application with a steady pattern of calls gets code tuned for it; a
   benchmark that mixes them shows the spread. So comparisons here are between
   configurations measured in the same rounds.

## 7. Open

- **2-byte entries** for graphs of at most 32,764 vertices would halve the table. Not done: 4
  bytes were chosen, and the table's size is the limit, not its reads.
- **Not measured:** x64, tables built in `BigInteger` (the build pays the arithmetic; the
  queries do not), and graphs above 16,129 vertices (1 GB).

## 8. Applied: the witness order is kept

`IsInKernel` sorted every vertex by degree on every call, `O(V log V)`, 68–88% of the query
with precomputed steps (section 3). The order depends only on the graph, so a frozen copy now
sorts once, in `ToFrozen`, whatever its index, and keeps it (an `int[V]`). `IsInKernel` before
and after, sequentially (µs, the same tool; the "before" columns are section 5's):

| Family | Vertices | Precomputed, before | after | Gain | `Automatic`, before | after |
|---|---|---|---|---|---|---|
| `grid2d` | 1,764 | 17.0 | 4.9 | 3.5× | 270 | 263 |
| `grid3d` | 1,728 | 16.7 | 4.8 | 3.5× | 1,218 | 1,230 |
| `cycle` | 2,000 | 15.5 | 2.7 | 5.7× | 74.3 | 62.2 |
| `line` | 2,000 | 19.8 | 5.5 | 3.6× | 135 | 123 |
| `grid2d` | 8,100 | 82.6 | 17.6 | 4.7× | 1,023 | 966 |
| `grid3d` | 8,000 | 89.0 | 22.0 | 4.0× | 5,736 | 5,663 |
| `cycle` | 8,000 | 69.8 | 10.9 | 6.4× | 308 | 252 |
| `line` | 8,000 | 80.7 | 21.7 | 3.7× | 548 | 500 |
| `rgg-dense` | 2,000–8,000 | 15.5–115 | below 0.1 | over 100× | 15.5–111 | 0.1 |

- **With precomputed steps, 3.5–6.4 times faster:** what is left is the witnesses' lookups.
- **Where the candidate fails at the first witness** (`rgg-dense`), the query was only the
  sort, on both indexes: it now takes under 0.1 µs.
- **With computed steps, the gain is small** (0–20%): the steps dominate.
- **The kernel is unchanged:** it sorted once per call already, for all its candidates.
- **A component smaller than the graph is still sorted** (its own size); filtering the kept
  order would cost `O(V)` even for a small component.

## 9. Applied: the tree's parallel pass reads stored steps

Section 4's change left the parallel pass claiming every vertex with an atomic, as with
computed steps. With stored steps the claims protect nothing (section 4), so the pass now
reads the steps without them. The `tree` mode ran at both commits, one run after the other
(µs, 8 threads, central beacon). Each column is the beacon tree with that hand-off level;
"never" is the hand-off at 4,096, above every tree's widest level. It is the baseline, since
it runs the same code with the same options (section 6, item 4). The two runs' "never"
columns agree within 5%, so the runs can be compared.

| Family | Vertices | Widest level | Claims: never | 256 | 512 | 1,024 | Claim-free: never | 256 | 512 | 1,024 |
|---|---|---|---|---|---|---|---|---|---|---|
| `grid3d` | 1,728 | 602 | 100 | 112 (0.89×) | 115 (0.87×) | — | 97.1 | 78.9 (1.23×) | 88.2 (1.10×) | — |
| `grid2d` | 8,100 | 351 | 399 | 386 (1.03×) | — | — | 400 | 313 (1.28×) | — | — |
| `grid3d` | 8,000 | 1,946 | 676 | 348 (1.94×) | 348 (1.94×) | 410 (1.65×) | 645 | 221 (2.92×) | 219 (2.95×) | 298 (2.16×) |
| `grid2d` | 16,129 | 495 | 926 | 1,131 (0.82×) | — | — | 910 | 625 (1.46×) | — | — |

A dash is a hand-off above the tree's widest level, which runs the "never" code. The other
eight trees (`grid2d` with 1,764 vertices, `rgg-dense`, `cycle`, `line`) have widest levels of
2 to 159, below every hand-off, so all their columns run the same code.

- **The claim-free pass is 1.2–1.8 times faster at a hand-off of 256:** 112 → 78.9,
  386 → 313, 348 → 221 and 1,131 → 625 µs.
- **A hand-off at 256 now wins on every tree that reaches it,** 1.23–2.92 times faster than
  none. With claims it lost on two of the four (0.82× and 0.89×). So `TreeLevel` stays 256.
- **Below 256 was not measured.** The trees that would then hand off have widest levels of
  88 to 159. A level of 159 vertices reads about 600 neighbors' steps, a few nanoseconds
  each, which is little work to spread over 8 threads.
