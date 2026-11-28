//! A case's graph (`conformance/README.md`, "Graphs").

use beacon_attraction::{DirectedGeometricGraph, GeometricGraph};
use serde_json::Value;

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
