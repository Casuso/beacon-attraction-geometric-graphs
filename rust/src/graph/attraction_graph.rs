//! What every graph shares (C#'s `IAttractionGraph`): its vertices, and every query.

use self::sealed::EngineRef;
use crate::attraction::queries;
use crate::attraction::results::{AttractionForest, AttractionPath, AttractionTree};
use crate::graph::engines::GraphView;
use crate::kernel::kernels;
use crate::numerics::decimal::Decimal;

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
            queries::tree(view, beacon, vertex)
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
            queries::beacon_tree(view, beacon)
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
            queries::forest(view, beacon)
        })
    }

    /// The vertex kernel (MODEL.md §6): the vertices that attract every vertex, ascending. Empty
    /// when the graph is disconnected, or is directed with two or more parts that no arc leaves
    /// (MODEL.md §6, result 5). Up to `V²` steps, by the early-exit test (MODEL.md §9).
    fn kernel(&self) -> Vec<u32> {
        with_engine!(self, view => kernels::kernel(view))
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
            kernels::is_in_kernel(view, beacon)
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
            kernels::component_kernel(view, vertex)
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
            kernels::is_in_component_kernel(view, beacon)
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
