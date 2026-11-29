//! A case's graph (`conformance/README.md`, "Graphs").

use beacon_attraction::{
    AttractionGraph, DirectedGeometricGraph, GeometricGraph, NeighborIndexKind, ParallelOptions,
};
use serde_json::Value;

/// The forms a case's graph is queried in: every form must give the same results.
#[derive(Clone, Copy, Debug)]
pub enum Form {
    Mutable,
    Frozen,
    /// Frozen with every step precomputed (`NeighborIndexKind::Precomputed`).
    Precomputed,
}

impl Form {
    pub const ALL: [Form; 3] = [Form::Mutable, Form::Frozen, Form::Precomputed];

    /// The form's name, in each test's name.
    pub fn name(self) -> &'static str {
        match self {
            Form::Mutable => "mutable",
            Form::Frozen => "frozen",
            Form::Precomputed => "precomputed",
        }
    }
}

/// A case's graph in the given form.
pub fn build_in(spec: &Value, form: Form) -> Box<dyn AttractionGraph> {
    let (precomputed, options) = (NeighborIndexKind::Precomputed, ParallelOptions::default());
    match (build(spec), form) {
        (MutableGraph::Undirected(g), Form::Mutable) => Box::new(g),
        (MutableGraph::Undirected(g), Form::Frozen) => Box::new(g.to_frozen()),
        (MutableGraph::Undirected(g), Form::Precomputed) => {
            Box::new(g.to_frozen_with(precomputed, &options).unwrap())
        }
        (MutableGraph::Directed(d), Form::Mutable) => Box::new(d),
        (MutableGraph::Directed(d), Form::Frozen) => Box::new(d.to_frozen()),
        (MutableGraph::Directed(d), Form::Precomputed) => {
            Box::new(d.to_frozen_with(precomputed, &options).unwrap())
        }
    }
}

/// A case's graph, as it was built: undirected when it lists `edges`, directed when it lists
/// `arcs`.
pub enum MutableGraph {
    Undirected(GeometricGraph),
    Directed(DirectedGeometricGraph),
}

/// A case's graph, validated as it is built. A graph with no vertices has dimension 2.
pub fn build(spec: &Value) -> MutableGraph {
    let decimals = spec["decimals"].as_u64().expect("a graph has decimals") as u8;
    let vertices = spec["vertices"]
        .as_array()
        .expect("a graph lists its vertices");
    let dimension = vertices
        .first()
        .map_or(2, |coordinates| coordinates.as_array().unwrap().len());
    let coordinates = |vertex: &Value| -> Vec<String> { strings(vertex) };

    if let Some(arcs) = spec.get("arcs") {
        let mut graph = DirectedGeometricGraph::new(dimension, decimals).unwrap();
        for vertex in vertices {
            graph.add_vertex(coordinates(vertex)).unwrap();
        }
        for (u, v) in pairs(arcs) {
            graph.add_arc(u, v).unwrap();
        }
        return MutableGraph::Directed(graph);
    }

    let mut graph = GeometricGraph::new(dimension, decimals).unwrap();
    for vertex in vertices {
        graph.add_vertex(coordinates(vertex)).unwrap();
    }
    for (u, v) in pairs(&spec["edges"]) {
        graph.add_edge(u, v).unwrap();
    }
    MutableGraph::Undirected(graph)
}

/// A list of strings, such as a vertex's coordinates.
pub fn strings(value: &Value) -> Vec<String> {
    let list = value.as_array().expect("a list of strings");
    list.iter()
        .map(|item| item.as_str().expect("a string").to_owned())
        .collect()
}

/// A list of vertex ids.
pub fn ids(value: &Value) -> Vec<u32> {
    let list = value.as_array().expect("a list of vertex ids");
    list.iter()
        .map(|id| id.as_u64().expect("a vertex id") as u32)
        .collect()
}

/// A pair of vertex ids: an edge, an arc or a segment.
pub fn pair(value: &Value) -> (u32, u32) {
    let ids = ids(value);
    assert_eq!(ids.len(), 2, "a pair of vertex ids");
    (ids[0], ids[1])
}

/// A list of pairs of vertex ids.
pub fn pairs(value: &Value) -> Vec<(u32, u32)> {
    let list = value.as_array().expect("a list of pairs");
    list.iter().map(pair).collect()
}
