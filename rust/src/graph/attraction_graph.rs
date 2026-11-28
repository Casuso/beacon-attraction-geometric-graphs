//! What every graph shares (C#'s `IAttractionGraph`): its vertices, and the queries of the
//! later chapters.

use crate::numerics::decimal::Decimal;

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
