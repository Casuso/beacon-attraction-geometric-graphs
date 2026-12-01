//! The engines behind the public graphs (C#'s `Graph/Engines/`): the mutable graphs keep a
//! [`MutableGraph`], the frozen copies a [`FrozenGraph`], and the algorithms read either through
//! [`GraphView`]. A public graph forwards every call to its engine.

pub(crate) mod component_table;
pub(crate) mod frozen_graph;
pub(crate) mod graph_view;
pub(crate) mod mutable_graph;
pub(crate) mod vertex_set;

#[cfg(test)]
mod tests;

pub(crate) use component_table::ComponentTable;
pub(crate) use frozen_graph::FrozenGraph;
pub(crate) use graph_view::GraphView;
pub(crate) use mutable_graph::MutableGraph;

/// Whether a graph's links are edges, both ways, or arcs, one way (MODEL.md §2, M1).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum GraphKind {
    Undirected,
    Directed,
}
