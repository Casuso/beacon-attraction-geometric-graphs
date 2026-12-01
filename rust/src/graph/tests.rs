//! The graphs through their public API: building and changing them, the errors, the copies and
//! the reads. The conformance suite and the validation properties are in `tests/`.

use crate::{
    Arc, AttractionGraph, Decimal, DirectedGeometricGraph, DirectedGraph, Edge,
    FrozenDirectedGeometricGraph, FrozenGeometricGraph, GeometricGraph, GraphError, Segment,
    UndirectedGraph, Violation,
};

fn decimals(texts: &[&str]) -> Vec<Decimal> {
    texts.iter().map(|text| text.parse().unwrap()).collect()
}

/// A path along the x axis, 0 – 1 – 2, and a vertex above it, 3.
fn path() -> GeometricGraph {
    GeometricGraph::from_points(0, [[0, 0], [2, 0], [4, 0], [2, 3]], [(0, 1), (1, 2)]).unwrap()
}

// Building.

#[test]
fn a_graph_needs_a_dimension_and_at_most_28_decimals() {
    assert!(matches!(
        GeometricGraph::new(0, 1),
        Err(GraphError::InvalidDimension(0))
    ));
    assert!(matches!(
        GeometricGraph::new(2, 29),
        Err(GraphError::InvalidDecimals(29))
    ));
    assert!(GeometricGraph::new(2, 28).is_ok());
    assert!(matches!(
        DirectedGeometricGraph::without_validation(0, 0),
        Err(GraphError::InvalidDimension(0))
    ));
}

#[test]
fn coordinates_come_back_exactly() {
    let mut g = GeometricGraph::new(2, 2).unwrap();
    let a = g.add_vertex([0.1, -2.25]).unwrap();
    let b = g.add_vertex(["1.5", "1e-2"]).unwrap();
    let c = g.add_vertex([7_i64, -3]).unwrap();
    let d = g.add_vertex(decimals(&["0.25", "2"])).unwrap();
    assert_eq!((a, b, c, d), (0, 1, 2, 3));
    assert_eq!(g.coordinates(a), decimals(&["0.1", "-2.25"]));
    assert_eq!(g.coordinates(b), decimals(&["1.5", "0.01"]));
    assert_eq!(g.coordinates(c), decimals(&["7", "-3"]));
    assert_eq!(g.coordinates(d), decimals(&["0.25", "2"]));
    assert_eq!((g.dimension(), g.decimals(), g.vertex_count()), (2, 2, 4));
}

#[test]
fn input_that_is_not_a_coordinate_is_an_error() {
    let mut g = GeometricGraph::new(2, 1).unwrap();
    assert_eq!(
        g.add_vertex([1.0, f64::NAN]),
        Err(GraphError::InvalidCoordinate { index: 1 })
    );
    assert_eq!(
        g.add_vertex(["abc", "1"]),
        Err(GraphError::InvalidCoordinate { index: 0 })
    );
    assert_eq!(
        g.add_vertex([1, 2, 3]),
        Err(GraphError::WrongDimension {
            expected: 2,
            found: 3
        })
    );
    assert_eq!(
        g.add_vertex([0.25, 0.0]),
        Err(GraphError::Violations(vec![Violation::PrecisionExceeded {
            vertex: 0
        }]))
    );
    assert_eq!(
        g.add_vertex([0.1 + 0.2, 0.0]),
        Err(GraphError::Violations(vec![Violation::PrecisionExceeded {
            vertex: 0
        }]))
    );
    assert_eq!(
        g.vertex_count(),
        0,
        "a rejected operation leaves the graph unchanged"
    );
}

#[test]
fn a_coordinate_beyond_the_limit_is_out_of_range() {
    let mut g = GeometricGraph::without_validation(1, 0).unwrap();
    let limit = (1_i128 << 126) - 1;
    assert_eq!(g.add_vertex([limit]), Ok(0));
    assert_eq!(
        g.add_vertex([limit + 1]),
        Err(GraphError::Violations(vec![
            Violation::CoordinateOutOfRange { vertex: 1 }
        ]))
    );
}

#[test]
fn a_vertex_inside_an_edge_or_on_another_is_rejected() {
    let mut g = path();
    let inside = g.add_vertex([1, 0]);
    assert_eq!(
        inside,
        Err(GraphError::Violations(vec![
            Violation::VertexInsideSegment {
                vertex: 4,
                segment: Segment::new(0, 1)
            }
        ]))
    );
    let coincident = g.add_vertex([2, 3]);
    assert_eq!(
        coincident,
        Err(GraphError::Violations(vec![
            Violation::CoincidentVertices {
                first: 3,
                second: 4
            }
        ]))
    );
    assert_eq!(g.vertex_count(), 4);
}

#[test]
fn without_validation_the_geometric_checks_are_skipped() {
    let mut g = GeometricGraph::without_validation(2, 0).unwrap();
    g.add_vertex([0, 0]).unwrap();
    g.add_vertex([4, 0]).unwrap();
    g.add_edge(0, 1).unwrap();
    assert_eq!(g.add_vertex([2, 0]), Ok(2)); // inside the edge
    assert_eq!(g.add_vertex([2, 0]), Ok(3)); // on vertex 2
    // A self-loop is always checked.
    assert_eq!(
        g.add_edge(1, 1),
        Err(GraphError::Violations(vec![Violation::SelfLoop {
            vertex: 1
        }]))
    );
}

#[test]
fn from_points_needs_a_point() {
    let no_points: [[i32; 2]; 0] = [];
    let edges: [(u32, u32); 0] = [];
    assert!(matches!(
        GeometricGraph::from_points(0, no_points, edges),
        Err(GraphError::InvalidDimension(0))
    ));
}

// Edges and arcs.

#[test]
fn edges_are_a_set() {
    let mut g = path();
    assert_eq!(g.add_edge(1, 0), Ok(false), "the edge 0–1 already exists");
    assert_eq!(g.add_edge(3, 1), Ok(true));
    assert!(g.has_edge(1, 3) && g.has_edge(3, 1));
    assert!(g.remove_edge(3, 1));
    assert!(!g.remove_edge(1, 3), "it was removed");
    assert_eq!(
        g.edges().collect::<Vec<_>>(),
        [Edge::new(0, 1), Edge::new(1, 2)]
    );
    assert_eq!(g.edge_count(), 2);
}

#[test]
fn an_edge_through_a_vertex_is_rejected() {
    let mut g = path();
    let through = g.add_edge(0, 2);
    assert_eq!(
        through,
        Err(GraphError::Violations(vec![
            Violation::VertexInsideSegment {
                vertex: 1,
                segment: Segment::new(0, 2)
            }
        ]))
    );
    assert!(!g.has_edge(0, 2));
}

#[test]
fn arcs_go_one_way() {
    let mut d =
        DirectedGeometricGraph::from_points(0, [[0, 0], [4, 0], [8, 0]], [(0, 1), (1, 2), (2, 1)])
            .unwrap();
    assert!(d.has_arc(0, 1) && !d.has_arc(1, 0));
    assert_eq!(d.out_neighbors(1), [2]);
    assert_eq!(d.in_neighbors(1), [0, 2]);
    assert_eq!(d.arc_count(), 3);
    assert!(d.remove_arc(1, 2));
    assert!(d.has_arc(2, 1), "the opposite arc stays");
    assert_eq!(
        d.arcs().collect::<Vec<_>>(),
        [Arc::new(0, 1), Arc::new(2, 1)]
    );
}

#[test]
fn an_arc_beside_its_opposite_arc_is_never_rejected() {
    // 0→1 lies on the segment of 1→0, already valid, so it is accepted unchecked.
    let mut d = DirectedGeometricGraph::new(2, 0).unwrap();
    for position in [[0, 0], [4, 0]] {
        d.add_vertex(position).unwrap();
    }
    d.add_arc(1, 0).unwrap();
    assert_eq!(d.add_arc(0, 1), Ok(true));
    assert!(
        d.add_vertex([2, 0]).is_err(),
        "the segment is still checked against new vertices"
    );
}

#[test]
fn moving_a_vertex_checks_its_new_place_and_its_edges() {
    let mut g = path();
    // Onto the edge 0–1.
    let onto_edge = g.move_vertex(3, [1, 0]);
    assert_eq!(
        onto_edge,
        Err(GraphError::Violations(vec![
            Violation::VertexInsideSegment {
                vertex: 3,
                segment: Segment::new(0, 1)
            }
        ]))
    );
    // Vertex 2 with its edge 1–2 moved so that the edge passes through vertex 3.
    let edge_through = g.move_vertex(2, [2, 6]);
    assert_eq!(
        edge_through,
        Err(GraphError::Violations(vec![
            Violation::VertexInsideSegment {
                vertex: 3,
                segment: Segment::new(1, 2)
            }
        ]))
    );
    assert_eq!(
        g.coordinates(2),
        decimals(&["4", "0"]),
        "a rejected move leaves the vertex in place"
    );
    assert_eq!(g.move_vertex(3, [2, -3]), Ok(()));
    assert_eq!(g.coordinates(3), decimals(&["2", "-3"]));
    assert!(g.add_vertex([2, 3]).is_ok(), "its old place is free");
}

#[test]
#[should_panic(expected = "vertex 9 does not exist (the graph has 4)")]
fn an_unknown_vertex_panics() {
    path().add_edge(0, 9).unwrap();
}

// Copies.

#[test]
fn removing_a_vertex_shifts_the_ids_above_it() {
    // MODEL.md §2's example: the path 0 (0,0), 1 (2,0), 2 (4,1), 3 (6,0).
    let mut g = GeometricGraph::from_points(
        0,
        [[0, 0], [2, 0], [4, 1], [6, 0]],
        [(0, 1), (1, 2), (2, 3)],
    )
    .unwrap();
    let frozen = g.to_frozen();

    g.remove_vertex(1);

    assert_eq!(g.vertex_count(), 3);
    assert_eq!(g.coordinates(1), decimals(&["4", "1"])); // was vertex 2
    assert_eq!(g.edges().collect::<Vec<_>>(), [Edge::new(1, 2)]); // was {2, 3}
    assert_eq!(g.edge_count(), 1);
    assert!(g.neighbors(0).is_empty());
    assert_eq!(frozen.vertex_count(), 4); // a copy made before keeps its numbering
}

#[test]
#[should_panic(expected = "vertex 3 does not exist")]
fn removing_an_unknown_vertex_panics() {
    let mut g = path();
    g.remove_vertex(0);
    g.remove_vertex(3);
}

#[test]
fn after_a_removal_the_validator_follows_the_new_ids() {
    // The corners of a square, its bottom and top sides, and a vertex at its center.
    let mut g = GeometricGraph::from_points(
        0,
        [[2, 2], [0, 0], [4, 0], [0, 4], [4, 4]],
        [(1, 2), (3, 4), (0, 1)],
    )
    .unwrap();

    g.remove_vertex(0); // the center and its edge; the corners become 0 to 3

    assert_eq!(g.add_vertex([2, 2]), Ok(4)); // the removed position is free
    assert_eq!(
        g.add_vertex([2, 0]),
        Err(GraphError::Violations(vec![
            Violation::VertexInsideSegment {
                vertex: 5,
                segment: Segment::new(0, 1)
            }
        ]))
    );
    assert_eq!(
        g.add_vertex([4, 4]),
        Err(GraphError::Violations(vec![
            Violation::CoincidentVertices {
                first: 3,
                second: 5
            }
        ]))
    );
    assert_eq!(
        g.add_edge(0, 3), // through (2, 2)
        Err(GraphError::Violations(vec![
            Violation::VertexInsideSegment {
                vertex: 4,
                segment: Segment::new(0, 3)
            }
        ]))
    );
    assert_eq!(g.add_edge(3, 2), Ok(false)); // the top side, renumbered, exists
}

#[test]
fn removing_a_vertex_of_a_directed_graph_removes_its_arcs_both_ways() {
    let mut d = DirectedGeometricGraph::from_points(
        0,
        [[0, 0], [4, 0], [2, 3], [6, 4]],
        [(0, 1), (1, 0), (2, 1), (1, 3), (3, 2), (2, 0)],
    )
    .unwrap();

    d.remove_vertex(1);

    assert_eq!(d.vertex_count(), 3);
    assert_eq!(d.arc_count(), 2);
    let mut arcs: Vec<Arc> = d.arcs().collect();
    arcs.sort();
    assert_eq!(arcs, [Arc::new(1, 0), Arc::new(2, 1)]); // were 2→0 and 3→2
    assert_eq!(d.out_neighbors(1), [0]);
    assert_eq!(d.in_neighbors(0), [1]);
    assert_eq!(d.add_arc(0, 1), Ok(true)); // the opposite of 1→0: its segment exists
}

#[test]
fn a_directed_copy_has_both_arcs_of_every_edge() {
    let g = path();
    let d = g.to_directed();
    assert_eq!(d.arc_count(), 4);
    assert!(d.has_arc(0, 1) && d.has_arc(1, 0) && d.has_arc(1, 2) && d.has_arc(2, 1));
    assert_eq!(
        d.to_undirected().edges().collect::<Vec<_>>(),
        g.edges().collect::<Vec<_>>()
    );
    for v in 0..4 {
        assert_eq!(
            d.to_undirected().neighbors(v),
            g.neighbors(v),
            "the original order"
        );
    }
}

#[test]
fn an_undirected_copy_has_an_edge_on_each_segment() {
    let d =
        DirectedGeometricGraph::from_points(0, [[0, 0], [4, 0], [8, 0]], [(0, 1), (1, 2), (2, 1)])
            .unwrap();
    let g = d.to_undirected();
    assert_eq!(
        g.edges().collect::<Vec<_>>(),
        [Edge::new(0, 1), Edge::new(1, 2)]
    );
}

#[test]
fn copies_validate_their_own_changes() {
    let mut d = path().to_directed();
    assert!(d.add_vertex([1, 0]).is_err(), "inside the segment of 0→1");
    let mut unchecked = GeometricGraph::without_validation(2, 0)
        .unwrap()
        .to_directed();
    unchecked.add_vertex([0, 0]).unwrap();
    assert_eq!(
        unchecked.add_vertex([0, 0]),
        Ok(1),
        "a copy of an unvalidated graph stays unvalidated"
    );
}

#[test]
fn a_frozen_copy_reads_as_its_source_and_does_not_follow_it() {
    let mut g = path();
    let frozen: FrozenGeometricGraph = g.to_frozen();
    g.add_edge(1, 3).unwrap();
    assert_eq!(frozen.edge_count(), 2);
    assert_eq!(
        frozen.edges().collect::<Vec<_>>(),
        [Edge::new(0, 1), Edge::new(1, 2)]
    );
    assert_eq!(frozen.coordinates(3), decimals(&["2", "3"]));
    assert_eq!(frozen.neighbors(1).len(), 2);

    let d = DirectedGeometricGraph::from_points(0, [[0, 0], [4, 0]], [(1, 0)]).unwrap();
    let frozen: FrozenDirectedGeometricGraph = d.to_frozen();
    assert_eq!(
        (frozen.out_neighbors(1), frozen.in_neighbors(0)),
        (&[0][..], &[1][..])
    );
    assert!(frozen.has_arc(1, 0) && !frozen.has_arc(0, 1));
}

#[test]
fn frozen_copies_can_be_shared_between_threads() {
    fn shareable<T: Send + Sync>() {}
    shareable::<FrozenGeometricGraph>();
    shareable::<FrozenDirectedGeometricGraph>();
}

#[test]
fn any_graph_can_be_taken_through_its_traits() {
    fn vertices(graph: &dyn AttractionGraph) -> u32 {
        graph.vertex_count()
    }
    fn edges(graph: &impl UndirectedGraph) -> usize {
        graph.edges().count()
    }
    let g = path();
    assert_eq!(
        (
            vertices(&g),
            vertices(&g.to_frozen()),
            vertices(&g.to_directed())
        ),
        (4, 4, 4)
    );
    assert_eq!((edges(&g), edges(&g.to_frozen())), (2, 2));
}

#[test]
fn graphs_print_a_summary() {
    let g = path();
    assert_eq!(
        format!("{g:?}"),
        "GeometricGraph { dimension: 2, decimals: 0, vertices: 4, edges: 2 }"
    );
    assert_eq!(
        format!("{:?}", g.to_directed().to_frozen()),
        "FrozenDirectedGeometricGraph { dimension: 2, decimals: 0, vertices: 4, arcs: 4 }"
    );
}
