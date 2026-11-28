//! The covers through the public API, on small examples (MODEL.md §6, "Cover"). The conformance
//! cases and the cover properties are in `tests/`.

use std::collections::BTreeSet;
use std::time::Duration;

use crate::{AttractionGraph, Cover, DirectedGeometricGraph, GeometricGraph};

/// Whether the cover's beacons together attract every vertex.
fn covers_every_vertex(graph: &dyn AttractionGraph, cover: &Cover) -> bool {
    let attracted: BTreeSet<u32> = cover
        .beacons()
        .iter()
        .flat_map(|&beacon| graph.attraction_beacon_tree(beacon).vertices().to_vec())
        .collect();
    attracted.len() == graph.vertex_count() as usize
}

/// MODEL.md §6: three components, the first two attracted by a kernel vertex each, and the
/// third a dead vertex's tree: 6 stops at no descent, so 7 attracts only itself and 6 only 6, 7.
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

#[test]
fn a_cover_has_a_beacon_per_component_with_a_kernel_vertex() {
    let g = example();
    for cover in [g.minimum_cover(None), g.greedy_cover(None)] {
        assert!(covers_every_vertex(&g, &cover));
        assert!(cover.is_optimal());
        assert_eq!(cover.len(), cover.lower_bound());
        assert_eq!(cover.beacons().len(), 3);
    }
}

#[test]
fn the_empty_graph_has_the_empty_cover() {
    let cover = GeometricGraph::new(2, 0).unwrap().minimum_cover(None);
    assert!(cover.is_empty() && cover.is_optimal());
    assert_eq!(cover.lower_bound(), 0);
}

#[test]
fn a_component_without_a_kernel_vertex_needs_two_beacons_or_more() {
    // The street 0 ← 1 → 2: both ends are sinks, attracted only by themselves.
    let d =
        DirectedGeometricGraph::from_points(0, [[0, 0], [4, 0], [8, 1]], [(1, 0), (1, 2)]).unwrap();
    for cover in [
        d.minimum_cover(None),
        d.greedy_cover(None),
        d.minimum_cover(Some(Duration::ZERO)),
    ] {
        assert!(covers_every_vertex(&d, &cover));
        assert_eq!(cover.beacons(), [0, 2]);
        assert!(cover.contains(2) && !cover.contains(1));
        assert_eq!(cover.lower_bound(), 2);
    }
}
