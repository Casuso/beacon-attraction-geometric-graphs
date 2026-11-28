//! Attraction (`conformance/PROPERTIES.md`, "Attraction and kernels", "Directed graphs" and
//! "Frozen copies"), checked for every beacon of random small graphs.

use std::collections::HashMap;

use beacon_attraction::{
    AttractionEnd, AttractionGraph, DirectedGeometricGraph, DirectedGraph, NeighborIndexKind,
    ParallelOptions, Segment, UndirectedGraph,
};
use proptest::prelude::*;

use crate::answers::answers;
use crate::recipes::{small, small_directed};

/// A vertex's coordinates as integers: the recipes' graphs have no decimals.
fn integer_coordinates(graph: &dyn AttractionGraph, vertex: u32) -> Vec<i128> {
    let coordinates = graph.coordinates(vertex);
    assert!(
        coordinates.iter().all(|x| x.scale() == 0),
        "the recipes' coordinates are integers"
    );
    coordinates.iter().map(|x| x.mantissa()).collect()
}

fn squared_distance(graph: &dyn AttractionGraph, u: u32, v: u32) -> i128 {
    let (pu, pv) = (integer_coordinates(graph, u), integer_coordinates(graph, v));
    pu.iter().zip(&pv).map(|(a, b)| (a - b) * (a - b)).sum()
}

/// The dead point's coordinates, which ends do not compare.
fn point(end: &AttractionEnd) -> Option<String> {
    let AttractionEnd::DeadPoint { point, .. } = end else {
        return None;
    };
    Some(format!("{point:?}"))
}

/// The attraction properties for every beacon; `usable(u)` are the vertices an object at `u` may
/// move to: its neighbors, or its out-neighbors in a directed graph.
fn check_results_are_consistent(
    graph: &dyn AttractionGraph,
    usable: impl Fn(u32) -> Vec<u32>,
) -> Result<(), TestCaseError> {
    let n = graph.vertex_count();
    for beacon in 0..n {
        let forest = graph.attraction_forest(beacon);

        // The forest covers every vertex once; its ends come in order: the beacon's first, then
        // by their tree's smallest vertex.
        let mut trees: HashMap<&AttractionEnd, Vec<u32>> = HashMap::new();
        for v in 0..n {
            trees.entry(forest.end_of(v)).or_default().push(v);
        }
        let beacon_end = AttractionEnd::Beacon { vertex: beacon };
        let mut order: Vec<&AttractionEnd> = trees.keys().copied().collect();
        order.sort_by_key(|end| (**end != beacon_end, trees[end][0]));
        prop_assert_eq!(forest.ends().iter().collect::<Vec<_>>(), order);
        prop_assert_eq!(&forest.ends()[0], &beacon_end);

        // The beacon tree is the forest's tree of the beacon; the tree of each vertex is the
        // forest's tree that contains it.
        let beacon_tree = graph.attraction_beacon_tree(beacon);
        prop_assert_eq!(&beacon_tree, &forest.build_tree(beacon));
        prop_assert_eq!(beacon_tree.vertices(), trees[&beacon_end].as_slice());
        for v in 0..n {
            prop_assert_eq!(graph.attraction_tree(beacon, v), forest.build_tree(v));

            // Every path is the branch of its vertex's tree, from it to the end.
            let path = graph.attraction_path(beacon, v);
            let mut branch = vec![v];
            while let Some(next) = forest.next_of(*branch.last().unwrap()) {
                branch.push(next);
            }
            prop_assert_eq!(path.vertices(), branch.as_slice());
            prop_assert_eq!(path.end(), forest.end_of(v));
            prop_assert_eq!(point(path.end()), point(forest.end_of(v)));

            // Every move follows a link the object may use, and gets strictly closer.
            for pair in path.vertices().windows(2) {
                let (u, w) = (pair[0], pair[1]);
                prop_assert!(usable(u).contains(&w), "{u} → {w} follows no link");
                prop_assert!(
                    squared_distance(graph, w, beacon) < squared_distance(graph, u, beacon)
                );
            }
        }
    }
    Ok(())
}

/// A directed graph with `d`'s vertices and only the arcs `arcs`.
fn with_arcs(
    d: &DirectedGeometricGraph,
    arcs: impl IntoIterator<Item = (u32, u32)>,
) -> DirectedGeometricGraph {
    let mut graph = DirectedGeometricGraph::new(d.dimension(), d.decimals()).unwrap();
    for v in 0..d.vertex_count() {
        graph.add_vertex(d.coordinates(v)).unwrap();
    }
    for (u, v) in arcs {
        graph.add_arc(u, v).unwrap();
    }
    graph
}

proptest! {
    #[test]
    fn results_are_consistent_for_every_beacon(g in small(2), h in small(3)) {
        for graph in [&g, &h] {
            check_results_are_consistent(graph, |u| graph.neighbors(u).to_vec())?;
        }
    }

    #[test]
    fn results_are_consistent_for_every_beacon_directed(d in small_directed(2), e in small_directed(3)) {
        for graph in [&d, &e] {
            check_results_are_consistent(graph, |u| graph.out_neighbors(u).to_vec())?;
        }
    }

    #[test]
    fn a_frozen_copy_gives_the_same_results(g in small(2), h in small(3), d in small_directed(2), e in small_directed(3)) {
        let (precomputed, options) = (NeighborIndexKind::Precomputed, ParallelOptions::default());
        for graph in [&g, &h] {
            prop_assert_eq!(answers(graph), answers(&graph.to_frozen()));
            prop_assert_eq!(answers(graph), answers(&graph.to_frozen_with(precomputed, &options).unwrap()));
        }
        for graph in [&d, &e] {
            prop_assert_eq!(answers(graph), answers(&graph.to_frozen()));
            prop_assert_eq!(answers(graph), answers(&graph.to_frozen_with(precomputed, &options).unwrap()));
        }
    }

    #[test]
    fn a_directed_copy_gives_the_same_results(g in small(2), h in small(3)) {
        for graph in [&g, &h] {
            let d = graph.to_directed();
            prop_assert_eq!(answers(&d), answers(graph));
            prop_assert_eq!(answers(&d.to_frozen()), answers(graph));
            let precomputed = d.to_frozen_with(NeighborIndexKind::Precomputed, &ParallelOptions::default()).unwrap();
            prop_assert_eq!(answers(&precomputed), answers(graph));
        }
    }

    #[test]
    fn the_undirected_copy_is_the_graph_with_every_arc_both_ways(d in small_directed(2), e in small_directed(3)) {
        for graph in [&d, &e] {
            let both_ways = with_arcs(graph, graph.arcs().flat_map(|arc| [(arc.u(), arc.v()), (arc.v(), arc.u())]));
            let undirected = graph.to_undirected();
            let segments: std::collections::BTreeSet<Segment> = graph.arcs().map(|arc| arc.segment()).collect();
            let edges: std::collections::BTreeSet<Segment> = undirected.edges().map(|edge| edge.segment()).collect();
            prop_assert_eq!(segments, edges);
            prop_assert_eq!(answers(&undirected), answers(&both_ways));
        }
    }

    #[test]
    fn the_undirected_copy_of_a_directed_copy_is_the_graph(g in small(2), h in small(3)) {
        for graph in [&g, &h] {
            let copy = graph.to_directed().to_undirected();
            prop_assert_eq!(copy.edges().collect::<Vec<_>>(), graph.edges().collect::<Vec<_>>());
            for v in 0..graph.vertex_count() {
                prop_assert_eq!(copy.neighbors(v), graph.neighbors(v));
            }
        }
    }

    /// The step from `u` is the one taken in the graph whose only links are the arcs that leave
    /// `u`: the same first move, or, where the path stops at `u`, the same end.
    #[test]
    fn each_step_follows_only_the_arcs_that_leave(d in small_directed(2), e in small_directed(3)) {
        for graph in [&d, &e] {
            for u in 0..graph.vertex_count() {
                let only_u = with_arcs(graph, graph.out_neighbors(u).iter().map(|&v| (u, v)));
                for beacon in 0..graph.vertex_count() {
                    let (path, alone) = (graph.attraction_path(beacon, u), only_u.attraction_path(beacon, u));
                    prop_assert_eq!(path.vertices().get(1), alone.vertices().get(1));
                    if path.len() == 1 {
                        prop_assert_eq!(path.end(), alone.end());
                        prop_assert_eq!(point(path.end()), point(alone.end()));
                    }
                }
            }
        }
    }
}
