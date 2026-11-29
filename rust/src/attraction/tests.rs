//! The attraction queries on MODEL.md §6's example, and the fast arithmetic against the reference
//! mode (`conformance/PROPERTIES.md`, "Attraction and kernels"). The conformance cases and the
//! other attraction properties are in `tests/`.

use proptest::prelude::*;

use crate::testing::answers::answers;
use crate::testing::recipes::{small, small_directed};
use crate::{AttractionEnd, AttractionGraph, GeometricGraph, Rational, Segment, StuckReason};

/// MODEL.md §6, beacon 0:
///
/// ```text
///  beacon 0          dead point (0,4) on (3,4)      dead vertex 6 (no descent)
///    0                 ✕                              6
///    └─ 1              ├─ 3                           └─ 7
///       └─ 2           │  └─ 5
///                      └─ 4
/// ```
fn example() -> GeometricGraph {
    let points = [
        [0, 0],
        [2, 0],
        [4, 1],
        [-2, 4],
        [2, 4],
        [-4, 6],
        [6, -4],
        [8, -2],
    ];
    GeometricGraph::from_points(0, points, [(0, 1), (1, 2), (3, 4), (5, 3), (6, 7)]).unwrap()
}

fn dead_point() -> AttractionEnd {
    AttractionEnd::DeadPoint {
        segment: Segment::new(3, 4),
        point: vec![Rational::new(0, 1), Rational::new(4, 1)],
    }
}

#[test]
fn paths_go_to_their_ends() {
    let g = example();
    let to_dead_point = g.attraction_path(0, 5);
    assert_eq!(to_dead_point.vertices(), [5, 3]);
    let AttractionEnd::DeadPoint { segment, point } = to_dead_point.end() else {
        panic!("vertex 5 stops at a dead point");
    };
    assert_eq!(
        (segment, point.as_slice()),
        (
            &Segment::new(3, 4),
            [Rational::new(0, 1), Rational::new(4, 1)].as_slice()
        )
    );

    assert_eq!(g.attraction_path(0, 2).vertices(), [2, 1, 0]);
    assert_eq!(
        g.attraction_path(0, 2).end(),
        &AttractionEnd::Beacon { vertex: 0 }
    );
    let to_dead_vertex = g.attraction_path(0, 7);
    assert_eq!(to_dead_vertex.vertices(), [7, 6]);
    assert_eq!(
        to_dead_vertex.end(),
        &AttractionEnd::DeadVertex {
            vertex: 6,
            reason: StuckReason::NoDescent
        }
    );
    assert_eq!(g.attraction_path(0, 0).vertices(), [0]);
}

#[test]
fn a_tree_holds_every_vertex_with_the_same_end() {
    let t = example().attraction_tree(0, 5);
    assert_eq!(t.end(), &dead_point());
    assert_eq!(t.vertices(), [3, 4, 5]);
    assert_eq!(
        t.iter().collect::<Vec<_>>(),
        [(3, None), (4, None), (5, Some(3))]
    );
    assert_eq!(t.next_of(5), Some(3));
    assert!(!t.contains(0) && t.contains(4));
    assert_eq!(t.len(), 3);
}

#[test]
fn the_beacon_tree_is_the_attracted_set() {
    assert_eq!(example().attraction_beacon_tree(0).vertices(), [0, 1, 2]);
}

#[test]
fn a_forest_gives_every_vertex_its_next_vertex_and_end() {
    let f = example().attraction_forest(0);
    let no_descent = AttractionEnd::DeadVertex {
        vertex: 6,
        reason: StuckReason::NoDescent,
    };
    assert_eq!(
        f.ends(),
        [
            AttractionEnd::Beacon { vertex: 0 },
            dead_point(),
            no_descent
        ]
    );
    let nexts: Vec<Option<u32>> = (0..8).map(|v| f.next_of(v)).collect();
    assert_eq!(
        nexts,
        [None, Some(0), Some(1), None, None, Some(3), None, Some(6)]
    );
    assert_eq!(f.end_of(5), &dead_point());
    assert_eq!(f.build_tree(5), example().attraction_tree(0, 5));
}

#[test]
fn ends_print_readably() {
    assert_eq!(AttractionEnd::Beacon { vertex: 0 }.to_string(), "beacon 0");
    let stuck = AttractionEnd::DeadVertex {
        vertex: 6,
        reason: StuckReason::NoDescent,
    };
    assert_eq!(stuck.to_string(), "dead vertex 6 (no descent)");
    assert_eq!(
        dead_point().to_string(),
        "dead point (0, 4) on segment (3, 4)"
    );
}

#[test]
fn a_dead_point_is_identified_by_its_segment() {
    let elsewhere = AttractionEnd::DeadPoint {
        segment: Segment::new(3, 4),
        point: vec![Rational::new(1, 2)],
    };
    assert_eq!(dead_point(), elsewhere);
}

#[test]
#[should_panic(expected = "vertex 0 is not in the tree")]
fn a_vertex_outside_a_tree_has_no_next_vertex() {
    example().attraction_tree(0, 5).next_of(0);
}

#[test]
#[should_panic(expected = "vertex 8 does not exist (the graph has 8)")]
fn an_unknown_beacon_panics() {
    example().attraction_forest(8);
}

proptest! {
    /// The fast arithmetic path gives the results of unbounded integers.
    #[test]
    fn the_i128_path_gives_the_results_of_the_reference_mode(g in small(2), h in small(3), d in small_directed(2)) {
        for graph in [g.clone(), h.clone()] {
            let mut reference = graph.clone();
            reference.engine.set_reference_mode(true);
            prop_assert_eq!(answers(&graph), answers(&reference));
            let mut frozen = graph.to_frozen();
            let fast = answers(&frozen);
            frozen.engine.set_reference_mode(true);
            prop_assert_eq!(fast, answers(&frozen));
        }
        let mut reference = d.clone();
        reference.engine.set_reference_mode(true);
        prop_assert_eq!(answers(&d), answers(&reference));
    }
}
