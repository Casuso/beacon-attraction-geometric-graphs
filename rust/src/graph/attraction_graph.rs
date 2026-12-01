//! What every graph shares (C#'s `IAttractionGraph`): its vertices, and every query.

use std::borrow::Cow;
use std::time::Duration;

use self::sealed::EngineRef;
use crate::attraction::queries;
use crate::attraction::results::{AttractionForest, AttractionPath, AttractionTree};
use crate::cover::covers;
use crate::cover::results::Cover;
use crate::graph::engines::ComponentTable;
use crate::graph::engines::GraphView;
use crate::kernel::kernels;
use crate::numerics::decimal::Decimal;
use crate::parallelism::parallel_loop::run_with;
use crate::parallelism::parallel_options::{Cancelled, NEVER_CANCELLED, ParallelOptions};

/// Runs `$body` with `$view` the graph's engine, so that a query is written once and compiled
/// for each engine.
macro_rules! with_engine {
    ($graph:expr, $view:ident => $body:expr) => {
        match $graph.engine().0 {
            EngineRef::Mutable($view) => $body,
            EngineRef::Frozen($view) => $body,
        }
    };
}

/// What all four graphs share: their vertices and positions, and every query. Code that takes
/// any graph, mutable or frozen, undirected or directed, takes `&impl AttractionGraph` (or
/// `&dyn AttractionGraph`). The trait is sealed: the four graphs of the crate implement it.
pub trait AttractionGraph: sealed::Sealed {
    /// The number of coordinates of every vertex.
    fn dimension(&self) -> usize {
        self.engine().view().dimension()
    }

    /// The graph's fixed number of decimals `k` (MODEL.md §8.1).
    fn decimals(&self) -> u8 {
        self.engine().view().precision().decimals()
    }

    /// The number of vertices; their ids are `0..vertex_count()`.
    fn vertex_count(&self) -> u32 {
        self.engine().view().vertex_count()
    }

    /// The coordinates of `vertex` in original units, exactly.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    fn coordinates(&self, vertex: u32) -> Vec<Decimal> {
        self.engine().view().coordinates(vertex)
    }

    /// The path of `vertex` toward `beacon`: the vertices an object starting there visits, and
    /// where it stops. It computes the steps of `vertex`'s path only.
    ///
    /// # Panics
    ///
    /// If `beacon` or `vertex` is not a vertex of the graph.
    fn attraction_path(&self, beacon: u32, vertex: u32) -> AttractionPath {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            view.check_vertex(vertex);
            queries::path(view, beacon, vertex)
        })
    }

    /// The tree `vertex` belongs to: every vertex whose path ends where its path does, each with
    /// its next vertex. It computes that tree and its neighbors only.
    ///
    /// # Panics
    ///
    /// If `beacon` or `vertex` is not a vertex of the graph.
    fn attraction_tree(&self, beacon: u32, vertex: u32) -> AttractionTree {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            view.check_vertex(vertex);
            queries::tree(view, beacon, vertex, None).expect(NEVER_CANCELLED)
        })
    }

    /// [`attraction_tree`](AttractionGraph::attraction_tree), in parallel: the tree is searched
    /// level by level, and once a level is large enough every thread expands it. The tree is the
    /// sequential one.
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the tree is done.
    ///
    /// # Panics
    ///
    /// If `beacon` or `vertex` is not a vertex of the graph.
    fn attraction_tree_with(
        &self,
        beacon: u32,
        vertex: u32,
        parallel: &ParallelOptions,
    ) -> Result<AttractionTree, Cancelled> {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            view.check_vertex(vertex);
            run_with(parallel, || queries::tree(view, beacon, vertex, Some(parallel)))
        })
    }

    /// The beacon's tree, whose vertices are the attracted set `A_V(b)` (MODEL.md §6): at most
    /// `O(E)`, the tree and its neighbors only.
    ///
    /// # Panics
    ///
    /// If `beacon` is not a vertex of the graph.
    fn attraction_beacon_tree(&self, beacon: u32) -> AttractionTree {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            queries::beacon_tree(view, beacon, None).expect(NEVER_CANCELLED)
        })
    }

    /// [`attraction_beacon_tree`](AttractionGraph::attraction_beacon_tree), in parallel, as
    /// [`attraction_tree_with`](AttractionGraph::attraction_tree_with) is.
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the tree is done.
    ///
    /// # Panics
    ///
    /// If `beacon` is not a vertex of the graph.
    fn attraction_beacon_tree_with(
        &self,
        beacon: u32,
        parallel: &ParallelOptions,
    ) -> Result<AttractionTree, Cancelled> {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            run_with(parallel, || queries::beacon_tree(view, beacon, Some(parallel)))
        })
    }

    /// Every vertex's next vertex and end, toward `beacon`: one steepest step per vertex, `O(E)`.
    ///
    /// # Panics
    ///
    /// If `beacon` is not a vertex of the graph.
    fn attraction_forest(&self, beacon: u32) -> AttractionForest {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            queries::forest(view, beacon, None).expect(NEVER_CANCELLED)
        })
    }

    /// [`attraction_forest`](AttractionGraph::attraction_forest), in parallel: the vertices'
    /// steps are computed in parallel, then their ends are followed.
    ///
    /// ```
    /// use beacon_attraction::{AttractionGraph, GeometricGraph, ParallelOptions};
    ///
    /// let g = GeometricGraph::from_points(0, [[0, 0], [1, 0], [2, 0]], [(0, 1), (1, 2)])?;
    /// let forest = g.attraction_forest_with(0, &ParallelOptions::threads(2)).unwrap();
    /// assert_eq!(forest, g.attraction_forest(0)); // always the sequential result
    /// # Ok::<(), beacon_attraction::GraphError>(())
    /// ```
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the forest is done.
    ///
    /// # Panics
    ///
    /// If `beacon` is not a vertex of the graph.
    fn attraction_forest_with(
        &self,
        beacon: u32,
        parallel: &ParallelOptions,
    ) -> Result<AttractionForest, Cancelled> {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            run_with(parallel, || queries::forest(view, beacon, Some(parallel)))
        })
    }

    /// The components (MODEL.md §6), weakly connected in a directed graph: numbered from 0 in the
    /// order of their smallest vertex, each with its vertices ascending. A frozen graph lends the
    /// table it keeps, in `O(1)`; a mutable graph finds them on each call, in `O(V + E)`, and its
    /// table, owned, describes the graph as it was then.
    fn components(&self) -> Cow<'_, ComponentTable> {
        match self.engine().0 {
            EngineRef::Mutable(engine) => Cow::Owned(ComponentTable::new(engine)),
            EngineRef::Frozen(engine) => Cow::Borrowed(engine.component_table()),
        }
    }

    /// The vertex kernel (MODEL.md §6): the vertices that attract every vertex, ascending. Empty
    /// when the graph is disconnected, or is directed with two or more parts that no arc leaves
    /// (MODEL.md §6, result 5). Up to `V²` steps, by the early-exit test (MODEL.md §9).
    fn kernel(&self) -> Vec<u32> {
        with_engine!(self, view => kernels::kernel(view, None).expect(NEVER_CANCELLED))
    }

    /// [`kernel`](AttractionGraph::kernel), in parallel: the candidates are tested in parallel,
    /// each thread trying the witnesses in its own move-to-front order.
    ///
    /// ```
    /// use beacon_attraction::{
    ///     AttractionGraph, CancellationToken, Cancelled, GeometricGraph, ParallelOptions,
    /// };
    ///
    /// let g = GeometricGraph::from_points(0, [[0, 0], [1, 0], [2, 0]], [(0, 1), (1, 2)])?;
    /// assert_eq!(g.kernel_with(&ParallelOptions::threads(4)), Ok(vec![0, 1, 2]));
    ///
    /// let token = CancellationToken::new();
    /// let options = ParallelOptions::default().with_cancellation(token.clone());
    /// token.cancel(); // usually from another thread, while the query runs
    /// assert_eq!(g.kernel_with(&options), Err(Cancelled));
    /// # Ok::<(), beacon_attraction::GraphError>(())
    /// ```
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the kernel is done.
    fn kernel_with(&self, parallel: &ParallelOptions) -> Result<Vec<u32>, Cancelled> {
        with_engine!(self, view => run_with(parallel, || kernels::kernel(view, Some(parallel))))
    }

    /// Whether `beacon` is in the vertex kernel: it tests `beacon` alone, and stops at the first
    /// vertex it does not attract, so it is cheaper than searching [`kernel`](AttractionGraph::kernel).
    ///
    /// # Panics
    ///
    /// If `beacon` is not a vertex of the graph.
    fn is_in_kernel(&self, beacon: u32) -> bool {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            kernels::is_in_kernel(view, beacon, None).expect(NEVER_CANCELLED)
        })
    }

    /// [`is_in_kernel`](AttractionGraph::is_in_kernel), in parallel: the first witnesses are tried
    /// in order, where most vertices outside the kernel fail; if `beacon` passes them, the rest
    /// are tried in parallel, all stopping at the first that fails.
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the test is done.
    ///
    /// # Panics
    ///
    /// If `beacon` is not a vertex of the graph.
    fn is_in_kernel_with(
        &self,
        beacon: u32,
        parallel: &ParallelOptions,
    ) -> Result<bool, Cancelled> {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            run_with(parallel, || kernels::is_in_kernel(view, beacon, Some(parallel)))
        })
    }

    /// The kernel of the component containing `vertex`, ascending: the component treated as a
    /// graph of its own, since attraction never leaves it. In a connected graph it is the
    /// [`kernel`](AttractionGraph::kernel), for every vertex.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    fn component_kernel(&self, vertex: u32) -> Vec<u32> {
        with_engine!(self, view => {
            view.check_vertex(vertex);
            kernels::component_kernel(view, vertex, None).expect(NEVER_CANCELLED)
        })
    }

    /// [`component_kernel`](AttractionGraph::component_kernel), in parallel, as
    /// [`kernel_with`](AttractionGraph::kernel_with) is.
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the kernel is done.
    ///
    /// # Panics
    ///
    /// If `vertex` is not a vertex of the graph.
    fn component_kernel_with(
        &self,
        vertex: u32,
        parallel: &ParallelOptions,
    ) -> Result<Vec<u32>, Cancelled> {
        with_engine!(self, view => {
            view.check_vertex(vertex);
            run_with(parallel, || kernels::component_kernel(view, vertex, Some(parallel)))
        })
    }

    /// Whether `beacon` is in the kernel of its own component.
    ///
    /// # Panics
    ///
    /// If `beacon` is not a vertex of the graph.
    fn is_in_component_kernel(&self, beacon: u32) -> bool {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            kernels::is_in_component_kernel(view, beacon, None).expect(NEVER_CANCELLED)
        })
    }

    /// [`is_in_component_kernel`](AttractionGraph::is_in_component_kernel), in parallel, as
    /// [`is_in_kernel_with`](AttractionGraph::is_in_kernel_with) is.
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the test is done.
    ///
    /// # Panics
    ///
    /// If `beacon` is not a vertex of the graph.
    fn is_in_component_kernel_with(
        &self,
        beacon: u32,
        parallel: &ParallelOptions,
    ) -> Result<bool, Cancelled> {
        with_engine!(self, view => {
            view.check_vertex(beacon);
            run_with(parallel, || kernels::is_in_component_kernel(view, beacon, Some(parallel)))
        })
    }

    /// A minimum cover (MODEL.md §6, "Cover"): the fewest beacons that together attract every
    /// vertex, exact, for small graphs. A minimum cover is NP-hard to find. Each component with a
    /// kernel vertex is covered by its smallest one; any other component of `n` vertices costs
    /// `n` beacon trees and `2·n²` bits for its attracted sets, then the reductions and the search
    /// of MODEL.md §9, which is exponential in the worst case.
    ///
    /// With a time limit, the search stops once that much time has passed since the call began,
    /// and the cover is the best found, with the lower bound proven so far; `Duration::ZERO`
    /// skips the search, a quick cover with a proven gap. The kernel tests, the attracted sets and
    /// the reductions always run in full, so a call can take longer than the limit. Without a
    /// limit (`None`), the cover is minimum, however long it takes.
    ///
    /// ```
    /// use beacon_attraction::{AttractionGraph, GeometricGraph};
    ///
    /// // Two components: attraction never leaves one, so each needs its own beacon.
    /// let g = GeometricGraph::from_points(0, [[0, 0], [1, 0], [5, 0], [6, 0]], [(0, 1), (2, 3)])?;
    /// let cover = g.minimum_cover(None);
    /// assert_eq!(cover.len(), 2);
    /// assert!(cover.is_optimal());
    /// # Ok::<(), beacon_attraction::GraphError>(())
    /// ```
    fn minimum_cover(&self, time_limit: Option<Duration>) -> Cover {
        with_engine!(self, view => {
            covers::minimum_cover(view, time_limit, None).expect(NEVER_CANCELLED)
        })
    }

    /// [`minimum_cover`](AttractionGraph::minimum_cover), in parallel: the components are covered
    /// in parallel, and within each one its kernel test and its attracted sets; the thread limit
    /// holds for the whole call. The reductions and each part's search are sequential. The cover
    /// is the sequential one when the search has no time limit.
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the cover is done.
    fn minimum_cover_with(
        &self,
        time_limit: Option<Duration>,
        parallel: &ParallelOptions,
    ) -> Result<Cover, Cancelled> {
        with_engine!(self, view => {
            run_with(parallel, || covers::minimum_cover(view, time_limit, Some(parallel)))
        })
    }

    /// A greedy cover (MODEL.md §9, "Greedy cover algorithm"), for graphs too large for
    /// [`minimum_cover`](AttractionGraph::minimum_cover). Each component takes one of three
    /// routes: at most 256 vertices, the exact cover; with a kernel vertex, its smallest one;
    /// otherwise the greedy, which computes only some beacon trees, chosen as it goes, then
    /// prunes and swaps its beacons, so that none is redundant. The time limit stops only the
    /// small components' searches. Its size is the same in every implementation when there is no
    /// limit, random draws included.
    fn greedy_cover(&self, time_limit: Option<Duration>) -> Cover {
        with_engine!(self, view => {
            covers::greedy_cover(view, time_limit, None).expect(NEVER_CANCELLED)
        })
    }

    /// [`greedy_cover`](AttractionGraph::greedy_cover), in parallel: the components are covered in
    /// parallel, and within each one its kernel test and the trees of each round, or a small
    /// component's attracted sets; the thread limit holds for the whole call. The cover is the
    /// sequential one when there is no time limit.
    ///
    /// # Errors
    ///
    /// [`Cancelled`] when the options' token is cancelled before the cover is done.
    fn greedy_cover_with(
        &self,
        time_limit: Option<Duration>,
        parallel: &ParallelOptions,
    ) -> Result<Cover, Cancelled> {
        with_engine!(self, view => {
            run_with(parallel, || covers::greedy_cover(view, time_limit, Some(parallel)))
        })
    }
}

pub(crate) mod sealed {
    use crate::graph::engines::{FrozenGraph, GraphView, MutableGraph};

    /// A public graph's engine, so that the traits' methods are written once and still run on
    /// each engine's own compiled code. Its contents stay inside the crate.
    pub struct Engine<'a>(pub(crate) EngineRef<'a>);

    pub(crate) enum EngineRef<'a> {
        Mutable(&'a MutableGraph),
        Frozen(&'a FrozenGraph),
    }

    impl<'a> Engine<'a> {
        pub(crate) fn mutable(engine: &'a MutableGraph) -> Engine<'a> {
            Engine(EngineRef::Mutable(engine))
        }

        pub(crate) fn frozen(engine: &'a FrozenGraph) -> Engine<'a> {
            Engine(EngineRef::Frozen(engine))
        }

        /// The engine as a view, for the reads that need no compiled copy of their own.
        pub(crate) fn view(&self) -> &'a dyn GraphView {
            match self.0 {
                EngineRef::Mutable(engine) => engine,
                EngineRef::Frozen(engine) => engine,
            }
        }
    }

    /// What the crate's graphs give the traits, out of reach of other crates.
    pub trait Sealed {
        fn engine(&self) -> Engine<'_>;
    }
}
