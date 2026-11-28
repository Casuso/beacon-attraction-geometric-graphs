# Free-threaded Python

Research note, November 2026. It is not part of the specification. It measures whether the
pure-Python package could run its queries on several threads, as C# does
([`CSHARP-API.md`](../CSHARP-API.md), "Parallel execution").

**Status: decided (2026-11-28): the pure-Python package stays sequential**
([`PYTHON-API.md`](../PYTHON-API.md), "Parallelism"). Parallel queries belong to a
Rust-backed package ([`PLAN.md`](../../PLAN.md), "Later options").

**In short:**

- On free-threaded Python, threads made the library's loops only **1.6 to 2.3 times faster at
  best**, and slower again on 8 threads. C# gains 5 to 9 times on eight threads.
- The cause: every thread reads the same graph, and on that build reading a shared object
  costs a small synchronized update, so the threads end up waiting for each other.
- Avoiding that would mean writing the step around the interpreter's internals, for a gain
  that is uncertain and could change with each Python version. Not worth it here.

## 1. The question

C#'s forests run 5 to 9 times faster on eight threads ([`PERFORMANCE.md`](../PERFORMANCE.md)).
Could Python's?

**The default build runs one thread at a time.** Standard Python (CPython) has a *global
interpreter lock*: a thread must hold it to run Python code, and there is only one. Threads
take turns, so 8 threads computing take as long as one:

```
Default build, 2 threads:    thread 1  ████░░░░████░░░░████░░░░     █ running
                             thread 2  ░░░░████░░░░████░░░░████     ░ waiting for the lock
```

**The free-threaded build has no such lock.** Since Python 3.13 there is a second build of the
same interpreter without it, officially supported since 3.14: `python3.14t` (installed with
`uv python install 3.14t`). The language and the code are the same; only the build differs.
In principle its threads run at the same time:

```
Free-threaded, 2 threads:    thread 1  ████████████
                             thread 2  ████████████                 half the time, ideally
```

So we measured how close to "ideally" the library's loops get.

## 2. What we measured

- **Machine:** Apple M1 Pro (8 performance and 2 efficiency cores), CPython 3.14.7, default
  and free-threaded builds.
- **Code:** [`python/benchmarks/free_threading.py`](../../python/benchmarks/free_threading.py).
  The library is not changed: the script builds prototypes of the loops that C# runs in
  parallel, on the library's internals.
- **How a loop is split:** its items (vertices, or kernel candidates) go in chunks, about
  four per thread. Each chunk has its own search state and returns its own results, which
  are joined in order, so the threads never write to anything shared. Every run is checked
  to give exactly the results of one thread.
- **Times:** the median of three runs after a warm-up.

### One thread: the free-threaded build costs nothing

| Call | Default build | Free-threaded |
|---|--:|--:|
| `king-grid-90k` to_frozen | 626 ms | 632 ms |
| `king-grid-90k` forest | 405 ms | 404 ms |
| `king-grid-90k` beacon tree | 492 ms | 498 ms |
| `random-geometric-2d-100k` to_frozen | 1,205 ms | 1,193 ms |
| `random-geometric-2d-100k` forest | 590 ms | 542 ms |
| `random-geometric-2d-100k` beacon tree | 153 ms | 146 ms |
| `grid-3d-64k` to_frozen | 1,965 ms | 1,959 ms |
| `grid-3d-64k` forest | 904 ms | 897 ms |
| `grid-3d-64k` beacon tree | 1,130 ms | 1,095 ms |

The 576 tests pass on both builds: 58 s on the default build, 54 s free-threaded.

### Several threads: 2 times faster at best

How many times faster than one thread, on the free-threaded build:

| Loop | 1 thread | 2 threads | 4 threads | 8 threads |
|---|--:|--:|--:|--:|
| Forest steps, `king-grid-90k` | 382 ms | 1.6× | 1.6× | 1.4× |
| Forest steps, `random-geometric-2d-100k` | 508 ms | 1.6× | 1.7× | 1.5× |
| Forest steps, `grid-3d-64k` | 883 ms | 1.6× | 1.9× | 1.6× |
| Kernel, 300 candidates, `king-grid-2k` | 2,154 ms | 1.6× | 1.8× | 1.5× |
| Angular sorts (`to_frozen`, 2D), `king-grid-90k` | 634 ms | 1.7× | 2.3× | 1.8× |
| k-d arrangements (`to_frozen`, 3D), `grid-3d-64k` | 1,985 ms | 1.6× | 1.6× | 1.4× |

- **Forest steps:** the steepest step of every vertex, a forest's main work.
- **Kernel:** the early-exit test of each candidate, each chunk with its own move-to-front
  order of the witnesses.
- **Angular sorts, k-d arrangements:** each vertex's neighbors put in the order its index
  searches, `to_frozen`'s main work.

On the default build every loop stays at 0.9 to 1.0×: the lock lets one thread run at a time.

## 3. Why: every thread reads the same objects

**Every Python object keeps a count of the references to it**, and is freed when the count
reaches zero. Reading an object from an attribute or a list usually adds one to its count,
and letting go of it subtracts one.

- On the default build, the lock makes this a plain addition: only one thread runs.
- On the free-threaded build, an object belongs to the thread that created it. That thread
  updates the count cheaply; **any other thread must use an atomic operation**, an addition
  the processor makes safe across cores by giving one core at a time exclusive use of that
  piece of memory.

That is cheap when the threads touch different objects. When 8 threads update the *same*
object millions of times, they queue for it, like 8 readers who must each sign the same
notebook for every page they read. The graph is created by the main thread and read by all
the workers, so every read of it is that kind of update.

Micro-loops on the free-threaded build show it. Each loop is short (10 to 45 ms on one
thread), so even the best ones reach only about 4× on 8 threads; the contrast is what counts:

| Micro-loop | 1 thread | 2 threads | 4 threads | 8 threads |
|---|--:|--:|--:|--:|
| Read the shared coordinate tuple through an attribute (`holder.coordinates[v]`) | 44 ms | 1.0× | **0.3×** | **0.2×** |
| Read the same tuple through a local variable (`coordinates[v]`) | 41 ms | 1.8× | 3.1× | 4.1× |
| Append the shared enum member `StepKind.MOVES` to a list | 23 ms | 0.4× | **0.2×** | **0.1×** |
| Append the small integer `1` to a list | 12 ms | 1.7× | 3.0× | 3.5× |

- **An attribute against a local variable:** reading a shared tuple through an attribute
  updates its count every time, so 8 threads take *five times longer* than one. Bound once to
  a local variable, the same tuple is read without counting (Python 3.14 reads a local that
  way when it can), and the loop scales.
- **An enum member against a small integer:** a step's result names its kind with a
  `StepKind` member, one object shared by every thread: ten times slower on 8 threads. Small
  integers are *immortal* (never freed, so their count is never updated), and scale.

The library's step does reads like the slow rows at every vertex: it reads the graph's
tuples through its search object (`self._coordinates[v]`, `self._view.out_neighbors[u]`),
returns `StepKind` members, compares `P3Region` members, and passes the shared functions
`operator.sub` and `operator.mul` to `map` inside `direction` and `dot`. Each step does
several such reads of objects every thread shares.

## 4. What we tried to remove it

A one-off experiment, not kept in the script:

- **The garbage collector off:** no change. It is not the cause.
- **The shared objects taken out of the step:** each thread with its own copy of the graph's
  tuples, small integers instead of the `StepKind` and `P3Region` members, and plain
  arithmetic instead of `operator.sub` and `operator.mul`. The forest steps then reached 1.8
  to 2.1 times on 4 and 8 threads, against 1.4 to 1.9, and one thread got 2 to 9% slower.
  Other objects that every thread shares remain in every step, such as each vertex's own
  point and neighbor tuples.

## 5. Decision

- **The pure-Python package stays sequential.** At most about 2 times faster is not worth
  the code. To go further, the step would have to be written around the interpreter's
  internals: every shared object bound to a local variable, no enum members, no shared
  constants in the hot path. That works against the package's readable design, and the
  behavior it relies on can change with each Python version. A frozen copy is still safe to
  query from several threads at once; it just gains as little.
- **Parallel queries belong to a Rust-backed package**, a separate project that would copy
  this package's public layer over a Rust engine ([`PLAN.md`](../../PLAN.md), "Later
  options"). Compiled code releases the global lock while it computes and does not count
  references at each read, so its threads run in parallel on either build.
- **To revisit only if a later Python changes the picture:** rerun the script on it (for
  example `python3.15t`). If the forest steps reach about 5 times on 8 threads, threads are
  worth reconsidering.

## 6. Reproducing

From `python/`, after generating the scenarios (`python3 tools/scenarios/build.py` at the
repository root):

```
uv run python benchmarks/free_threading.py                             # default build
uv python install 3.14t
uv run --isolated --python 3.14t python benchmarks/free_threading.py   # free-threaded
```

`--isolated` runs in a temporary environment, so the project's own stays on the default
build. Each run takes about five minutes.
