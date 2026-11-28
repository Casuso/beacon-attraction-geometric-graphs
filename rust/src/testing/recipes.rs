//! The random graphs of the property tests (`conformance/PROPERTIES.md`, "Recipes"), as proptest
//! strategies. Small integer coordinates make collinear points, ties, right angles and dead
//! points frequent, which is where exact arithmetic matters. The graphs are built with
//! validation, so they are valid: a link the graph rejects is skipped.
//!
//! Shared by the unit tests and the tests in `tests/`, so it uses only the public API, through
//! the crate's own name.

use beacon_attraction::{DirectedGeometricGraph, DirectedGraph, GeometricGraph, UndirectedGraph};
use proptest::prelude::*;

pub type Point = Vec<i64>;

/// `fewest` to `most` points of `[−side, side]^d`, distinct: repeated points are dropped, so a
/// list may come out shorter, but never empty.
pub fn distinct_points(
    dimension: usize,
    side: i64,
    fewest: usize,
    most: usize,
) -> impl Strategy<Value = Vec<Point>> {
    prop::collection::vec(
        prop::collection::vec(-side..=side, dimension),
        fewest..=most,
    )
    .prop_map(|points| {
        let mut distinct: Vec<Point> = Vec::new();
        for point in points {
            if !distinct.contains(&point) {
                distinct.push(point);
            }
        }
        distinct
    })
}

/// `fewest` to `most` random links among `n` vertices.
pub fn links(n: usize, fewest: usize, most: usize) -> impl Strategy<Value = Vec<(u32, u32)>> {
    let vertex = 0..n as u32;
    prop::collection::vec((vertex.clone(), vertex), fewest..=most)
}

/// A graph with these points and the edges among them that it accepts.
pub fn undirected(points: &[Point], edges: &[(u32, u32)]) -> GeometricGraph {
    let mut graph = GeometricGraph::new(points[0].len(), 0).unwrap();
    for point in points {
        graph.add_vertex(point).unwrap();
    }
    for &(u, v) in edges {
        let _ = graph.add_edge(u, v); // a rejected edge is skipped
    }
    graph
}

/// A directed graph with these points and the links it accepts: one arc, or both ways.
pub fn directed(points: &[Point], chosen: &[(u32, u32, bool)]) -> DirectedGeometricGraph {
    let mut graph = DirectedGeometricGraph::new(points[0].len(), 0).unwrap();
    for point in points {
        graph.add_vertex(point).unwrap();
    }
    for &(u, v, both_ways) in chosen {
        // A rejected arc is skipped; once one is in, its opposite is never rejected.
        if graph.add_arc(u, v).is_ok() && both_ways {
            graph.add_arc(v, u).unwrap();
        }
    }
    graph
}

/// Small: 1 to 9 distinct points of `[−3, 3]^d` and up to 20 random edges.
pub fn small(dimension: usize) -> impl Strategy<Value = GeometricGraph> {
    distinct_points(dimension, 3, 1, 9)
        .prop_flat_map(|points| {
            let edges = links(points.len(), 0, 20);
            (Just(points), edges)
        })
        .prop_map(|(points, edges)| undirected(&points, &edges))
}

/// Small, directed: up to 24 random links, about a third of them two-way.
pub fn small_directed(dimension: usize) -> impl Strategy<Value = DirectedGeometricGraph> {
    distinct_points(dimension, 3, 1, 9)
        .prop_flat_map(|points| {
            let vertex = 0..points.len() as u32;
            let two_way = prop::sample::select(vec![false, false, true]);
            let chosen = prop::collection::vec((vertex.clone(), vertex, two_way), 0..=24);
            (Just(points), chosen)
        })
        .prop_map(|(points, chosen)| directed(&points, &chosen))
}

/// Medium: 12 to 20 distinct points of `[−4, 4]^d` and 30 to 90 random edges.
pub fn medium(dimension: usize) -> impl Strategy<Value = GeometricGraph> {
    distinct_points(dimension, 4, 12, 20)
        .prop_flat_map(|points| {
            let edges = links(points.len(), 30, 90);
            (Just(points), edges)
        })
        .prop_map(|(points, edges)| undirected(&points, &edges))
}

/// Medium, directed: each edge's two arcs, then each arc removed with probability 0.3.
pub fn medium_directed(dimension: usize) -> impl Strategy<Value = DirectedGeometricGraph> {
    medium(dimension)
        .prop_flat_map(|graph| {
            let arcs = 2 * graph.edge_count();
            let removed = prop::collection::vec(prop::bool::weighted(0.3), arcs);
            (Just(graph), removed)
        })
        .prop_map(|(graph, removed)| {
            let mut directed = graph.to_directed();
            let arcs: Vec<_> = directed.arcs().collect();
            for (arc, remove) in arcs.into_iter().zip(removed) {
                if remove {
                    directed.remove_arc(arc.u(), arc.v());
                }
            }
            directed
        })
}
