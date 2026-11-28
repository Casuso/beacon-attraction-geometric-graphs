"""How the library's loops would scale on threads: the measurement behind the decision to keep the
pure-Python package sequential (docs/research/python-free-threading.md). The library is not
changed: each loop here is a prototype of a parallel query, built on the library's internals.

Each loop splits its items into chunks, about four per thread. Each chunk has its own search
state and returns its own results, which are joined in order, so the threads never write to
anything shared; every run is checked to give the results of one thread. Run it on both builds,
from ``python/``, after generating the scenarios (``python3 tools/scenarios/build.py``)::

    uv run python benchmarks/free_threading.py                               # default build
    uv run --isolated --python 3.14t python benchmarks/free_threading.py     # free-threaded

``--isolated`` leaves the project's environment as it is. On the default build, whose global
lock lets one thread run Python code at a time, every loop stays at about 1.0×.
"""

import statistics
import sys
import time
from collections.abc import Callable
from concurrent.futures import ThreadPoolExecutor
from functools import partial

from scenarios import build, load

from beacon_attraction._graph.view import GraphView
from beacon_attraction._indexes.circular import in_angular_order
from beacon_attraction._indexes.kd_tree import arrange, default_leaf_size
from beacon_attraction._indexes.steps import StepKind
from beacon_attraction._kernel.kernels import _candidates, _passes_in_order, _witnesses
from beacon_attraction._kernel.witness_order import WitnessOrder

THREADS = [1, 2, 4, 8]

type Work = Callable[[range], list[object]]
"""The body of a loop: the results of one chunk of its items."""


def in_parallel(work: Work, count: int, threads: int) -> list[object]:
    """The results of ``work`` over ``range(count)``, in about four chunks per thread, joined in
    order. With one thread, the same kind of chunks run on the calling thread."""
    size = -(-count // (4 * threads))
    chunks = [range(i, min(i + size, count)) for i in range(0, count, size)]
    if threads == 1:
        results = [work(chunk) for chunk in chunks]
    else:
        with ThreadPoolExecutor(max_workers=threads) as pool:
            results = list(pool.map(work, chunks))
    return [item for result in results for item in result]


def median_time(call: Callable[[], object], runs: int = 3) -> float:
    """The median time of ``runs`` calls, after one call to warm up."""
    call()
    times = []
    for _ in range(runs):
        start = time.perf_counter()
        call()
        times.append(time.perf_counter() - start)
    return statistics.median(times)


def scaling_row(label: str, work: Work, count: int, check: bool = True) -> None:
    """The time on one thread, and how many times faster each number of threads is. With
    ``check``, every number of threads must give the results of one thread."""
    expected = in_parallel(work, count, 1)
    base = median_time(partial(in_parallel, work, count, 1))
    cells = [f"{base * 1e3:,.0f} ms"]
    for threads in THREADS[1:]:
        if check and in_parallel(work, count, threads) != expected:
            raise AssertionError(f"{label}: {threads} threads gave other results")
        cells.append(f"{base / median_time(partial(in_parallel, work, count, threads)):.1f}×")
    print(f"| {label} | " + " | ".join(cells) + " |", flush=True)


def header(title: str) -> None:
    print(f"| {title} | " + " | ".join(f"{t} thread{'s' * (t > 1)}" for t in THREADS) + " |")
    print("|---|" + "--:|" * len(THREADS))


# The loops of the parallel queries: what C# runs in parallel (docs/CSHARP-API.md, "Strategies").


def forest_steps(view: GraphView, beacon: int) -> Work:
    """A forest's main work: the steepest step of every vertex."""

    def work(chunk: range) -> list[object]:
        search = view.index.search(beacon)  # a search keeps state, so one per chunk
        return [search.steepest(v) for v in chunk]

    return work


def kernel_candidates(view: GraphView, count: int) -> tuple[Work, int]:
    """A kernel's main work: the early-exit test of each candidate (here the first ``count``),
    each chunk with its own move-to-front order of the witnesses."""
    vertices = list(range(view.vertex_count))
    candidates = list(_candidates(view, vertices))[:count]
    witnesses = _witnesses(view, vertices)

    def work(chunk: range) -> list[object]:
        order = WitnessOrder(witnesses)
        return [
            candidates[i]
            for i in chunk
            if _passes_in_order(view.index.search(candidates[i]), candidates[i], order)
        ]

    return work, len(candidates)


def angular_sorts(view: GraphView) -> Work:
    """``to_frozen``'s main work in 2D: each vertex's neighbors in angular order."""

    def work(chunk: range) -> list[object]:
        return [in_angular_order(view.coordinates, u, view.out_neighbors[u]) for u in chunk]

    return work


def kd_arrangements(view: GraphView) -> Work:
    """``to_frozen``'s main work from 3D: each vertex's neighbors arranged as its cone k-d tree."""
    leaf_size = default_leaf_size(view.dimension)

    def work(chunk: range) -> list[object]:
        return [arrange(view.coordinates, u, view.out_neighbors[u], leaf_size) for u in chunk]

    return work


def queries() -> None:
    header("Loop")
    for name in ["king-grid-90k", "random-geometric-2d-100k", "grid-3d-64k"]:
        scenario = load(name)
        view = build(scenario).to_frozen()._view
        work = forest_steps(view, scenario["beacons"][0])
        scaling_row(f"Forest steps, `{name}`", work, view.vertex_count)
    view = build(load("king-grid-2k")).to_frozen()._view
    work, count = kernel_candidates(view, 300)
    scaling_row("Kernel, 300 candidates, `king-grid-2k`", work, count)
    view = build(load("king-grid-90k"))._view
    scaling_row("Angular sorts, `king-grid-90k`", angular_sorts(view), view.vertex_count)
    view = build(load("grid-3d-64k"))._view
    scaling_row("k-d arrangements, `grid-3d-64k`", kd_arrangements(view), view.vertex_count)


# Why they scale so little: an object that every thread reads (micro-loops).


class Holder:
    """Holds a tuple as an attribute, as the library's searches hold the graph's tuples."""

    def __init__(self, coordinates: tuple[tuple[int, ...], ...]) -> None:
        self.coordinates = coordinates


def causes() -> None:
    view = build(load("king-grid-90k")).to_frozen()._view
    shared: tuple[tuple[int, ...], ...] = tuple(view.coordinates)
    n = len(shared)

    def through_attribute(chunk: range) -> list[object]:
        holder = Holder(shared)  # the holder is the thread's own; the tuple is shared
        total = 0
        for _ in range(10):
            for v in chunk:
                x, y = holder.coordinates[v]  # as the library reads self._coordinates[v]
                total += x * y
        return [total]

    def through_local(chunk: range) -> list[object]:
        coordinates = shared  # bound once: Python 3.14 reads a local without counting
        total = 0
        for _ in range(10):
            for v in chunk:
                x, y = coordinates[v]
                total += x * y
        return [total]

    def enum_member(chunk: range) -> list[object]:
        out = []
        for _ in range(8):
            for _ in chunk:
                out.append(StepKind.MOVES)  # one object, shared by every thread
        return [len(out)]

    def small_int(chunk: range) -> list[object]:
        out = []
        for _ in range(8):
            for _ in chunk:
                out.append(1)  # small ints are immortal: no count to update
        return [len(out)]

    # A micro-loop returns one total per chunk, and the chunks change with the number of
    # threads, so its results are not compared.
    header("Micro-loop")
    scaling_row("Read the shared tuple through an attribute", through_attribute, n, check=False)
    scaling_row("Read the shared tuple through a local", through_local, n, check=False)
    scaling_row("Append the shared `StepKind.MOVES`", enum_member, n, check=False)
    scaling_row("Append the small int 1", small_int, n, check=False)


def one_thread() -> None:
    """The plain queries on one thread, to compare the two builds."""
    print("| Call | Time |")
    print("|---|--:|")
    for name in ["king-grid-90k", "random-geometric-2d-100k", "grid-3d-64k"]:
        scenario = load(name)
        mutable = build(scenario)
        frozen = mutable.to_frozen()
        b = scenario["beacons"][0]
        calls: list[tuple[str, Callable[[], object]]] = [
            ("to_frozen", mutable.to_frozen),
            ("forest", partial(frozen.attraction_forest, b)),
            ("beacon tree", partial(frozen.attraction_beacon_tree, b)),
        ]
        for label, call in calls:
            print(f"| `{name}` {label} | {median_time(call) * 1e3:,.0f} ms |", flush=True)


def main() -> None:
    lock = "enabled" if sys._is_gil_enabled() else "disabled"
    print(f"Python {sys.version.split()[0]}, global lock {lock}\n")
    one_thread()
    print()
    queries()
    print()
    causes()


if __name__ == "__main__":
    main()
