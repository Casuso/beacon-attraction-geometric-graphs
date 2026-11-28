//! The kernels on small examples (MODEL.md §6). The conformance cases and the kernel properties
//! are in `tests/`.

use crate::{AttractionGraph, DirectedGeometricGraph, GeometricGraph};

/// MODEL.md §6, result 5: the street 0 → 1 ⇄ 2, whose only part that no arc leaves is {1, 2}.
fn street() -> DirectedGeometricGraph {
    DirectedGeometricGraph::from_points(0, [[0, 0], [4, 0], [8, 0]], [(0, 1), (1, 2), (2, 1)])
        .unwrap()
}

#[test]
fn a_directed_kernel_is_in_the_part_that_no_arc_leaves() {
    let d = street();
    assert_eq!(d.kernel(), [1, 2]);
    assert!(!d.is_in_kernel(0) && d.is_in_kernel(1) && d.is_in_kernel(2));
    // From 1 the only arc leads to 2, away from 0.
    assert_eq!(d.attraction_beacon_tree(0).vertices(), [0]);
    assert_eq!(d.to_undirected().kernel(), [0, 1, 2], "the path 0–1–2");
}

#[test]
fn two_parts_that_no_arc_leaves_leave_the_kernel_empty() {
    // 0 ← 1 → 2: both ends are sinks, and neither reaches the other.
    let d =
        DirectedGeometricGraph::from_points(0, [[0, 0], [4, 0], [8, 1]], [(1, 0), (1, 2)]).unwrap();
    assert!(d.kernel().is_empty());
    assert_eq!(d.component_kernel(1), Vec::<u32>::new());
    assert!(!d.is_in_component_kernel(0));
}

#[test]
fn a_disconnected_graph_has_an_empty_kernel_and_a_kernel_per_component() {
    let g = GeometricGraph::from_points(0, [[0, 0], [4, 0], [9, 9]], [(0, 1)]).unwrap();
    assert!(g.kernel().is_empty());
    assert!(!g.is_in_kernel(2));
    assert_eq!(g.component_kernel(0), [0, 1]);
    assert_eq!(g.component_kernel(2), [2]);
    assert!(g.is_in_component_kernel(2));
}

#[test]
fn degenerate_graphs_need_no_special_cases() {
    // MODEL.md §2: the empty graph has an empty kernel; a single vertex is its own kernel.
    assert!(GeometricGraph::new(2, 0).unwrap().kernel().is_empty());
    let single = GeometricGraph::from_points(0, [[1, 1]], [(0, 0); 0]).unwrap();
    assert_eq!(single.kernel(), [0]);
    assert!(single.to_frozen().is_in_kernel(0));
}
