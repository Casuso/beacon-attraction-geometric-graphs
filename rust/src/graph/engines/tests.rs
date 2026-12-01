//! The components of a graph (MODEL.md §6) and those a frozen graph keeps (§9, "Components";
//! conformance/PROPERTIES.md, "Frozen copies and neighbor indexes"): the worked example of
//! `ComponentTable`, the public `components()`, and the property that the components, from the
//! mutable graph and from its frozen copy, match their definition on random small graphs, and
//! that a mutable graph's searches find the same ones. A vertex's component is every vertex joined to it, the
//! arcs taken either way; the vertices reached by all of a component are those of it that every
//! vertex of it reaches along the arcs.

use std::borrow::Cow;
use std::collections::BTreeSet;

use proptest::prelude::*;

use super::{ComponentTable, FrozenGraph, GraphView, MutableGraph};
use crate::testing::recipes::{small, small_directed};
use crate::{AttractionGraph, DirectedGeometricGraph};

/// Three components with interleaved ids, the table's example: `{0, 2, 5}` with the arcs `0→2`,
/// `2→5`, `5→2`; `{1, 4}` with `1→4`; and `{3, 6, 7}` with `6→3`, `6→7`.
fn three_components() -> DirectedGeometricGraph {
    DirectedGeometricGraph::from_points(
        0,
        [
            [0, 0],
            [10, 0],
            [2, 4],
            [20, 0],
            [12, 5],
            [4, 9],
            [24, 6],
            [30, 1],
        ],
        [(0, 2), (2, 5), (5, 2), (1, 4), (6, 3), (6, 7)],
    )
    .unwrap()
}

/// The components `frozen` keeps, which a frozen graph always has.
fn kept(frozen: &FrozenGraph) -> &ComponentTable {
    frozen
        .kept_components()
        .expect("a frozen graph keeps its components")
}

#[test]
fn directed_each_component_keeps_its_sink_part_or_none_when_it_has_two() {
    let frozen = three_components().to_frozen().engine;
    let table = kept(&frozen);

    assert_eq!(table.component_count(), 3);
    // Numbered in the order of their smallest vertex.
    let numbers: Vec<u32> = (0..8).map(|v| table.component_number(v)).collect();
    assert_eq!(numbers, [0, 1, 0, 2, 1, 0, 2, 2]);
    assert_eq!(table.component_vertices(0), [0, 2, 5]);
    assert_eq!(table.component_vertices(1), [1, 4]);
    assert_eq!(table.component_vertices(2), [3, 6, 7]);
    assert_eq!(table.reached_by_all(0), [2, 5]); // 0 reaches 2, and no arc leaves {2, 5}
    assert_eq!(table.reached_by_all(1), [4]);
    assert!(table.reached_by_all(2).is_empty()); // {3} and {7} are both sink parts
    let reached_by_all: Vec<u32> = (0..8).filter(|&v| table.is_reached_by_all(v)).collect();
    assert_eq!(reached_by_all, [2, 4, 5]);
}

#[test]
fn undirected_every_vertex_is_reached_by_all() {
    let frozen = three_components().to_undirected().to_frozen().engine;
    let table = kept(&frozen);

    let numbers: Vec<u32> = (0..8).map(|v| table.component_number(v)).collect();
    assert_eq!(numbers, [0, 1, 0, 2, 1, 0, 2, 2]);
    assert_eq!(table.component_vertices(2), [3, 6, 7]);
    assert_eq!(table.reached_by_all(2), [3, 6, 7]);
    assert!((0..8).all(|v| table.is_reached_by_all(v)));
}

#[test]
fn an_empty_graph_has_no_components() {
    let frozen = DirectedGeometricGraph::new(2, 0)
        .unwrap()
        .to_frozen()
        .engine;

    assert_eq!(kept(&frozen).component_count(), 0);
}

#[test]
fn a_mutable_graph_keeps_no_components_and_searches_the_same_ones() {
    let d = three_components();
    let frozen = d.to_frozen().engine;

    assert!(d.engine.kept_components().is_none());
    assert_eq!(d.engine.components(), frozen.components());
    let mut component = d.engine.component(6).into_owned();
    component.sort_unstable();
    assert_eq!(component, frozen.component(6).as_ref());
    // A frozen graph lends the component it keeps.
    assert!(matches!(frozen.component(6), Cow::Borrowed(_)));
}

#[test]
fn components_lend_a_frozen_copys_table_and_build_one_for_a_mutable_graph() {
    let d = three_components();
    let f = d.to_frozen();

    assert!(matches!(f.components(), Cow::Borrowed(_)));
    assert!(std::ptr::eq(f.components().as_ref(), kept(&f.engine)));
    let table = d.components();
    assert!(matches!(table, Cow::Owned(_)));
    assert_eq!(table.as_ref(), kept(&f.engine));
    let numbers: Vec<u32> = (0..8).map(|v| table.component_number(v)).collect();
    assert_eq!(numbers, [0, 1, 0, 2, 1, 0, 2, 2]);
}

#[test]
fn a_mutable_graphs_table_stays_as_it_was_when_the_graph_changes() {
    let mut d = three_components();
    let table = d.components().into_owned();

    d.add_arc(5, 1).unwrap(); // joins the first two components
    d.add_vertex([40, 40]).unwrap();

    assert_eq!(table.component_count(), 3);
    assert_eq!(table.component_vertices(1), [1, 4]);
    let now = d.components();
    assert_eq!(now.component_count(), 3); // {0, 1, 2, 4, 5}, {3, 6, 7} and {8}
    assert_eq!(now.component_vertices(0), [0, 1, 2, 4, 5]);
}

#[test]
#[should_panic(expected = "vertex 8 does not exist")]
fn an_unknown_vertex_panics() {
    three_components().components().component_number(8);
}

#[test]
#[should_panic(expected = "component 3 does not exist")]
fn an_unknown_component_number_panics() {
    three_components()
        .to_frozen()
        .components()
        .component_vertices(3);
}

/// The street of MODEL.md §6, result 5, with a fourth vertex joined to it by an arc out of it:
/// the sink part is then `{3}`, so a frozen copy answers `false` at once for the street's
/// vertices, and the mutable graph, which tests them, agrees.
#[test]
fn a_frozen_copy_answers_the_kernel_tests_as_the_mutable_graph() {
    let d = DirectedGeometricGraph::from_points(
        0,
        [[0, 0], [4, 0], [8, 0], [4, 3]],
        [(0, 1), (1, 2), (2, 1), (1, 3)],
    )
    .unwrap();
    let f = d.to_frozen();

    assert_eq!(kept(&f.engine).reached_by_all(0), [3]);
    for b in 0..d.vertex_count() {
        assert_eq!(d.is_in_kernel(b), f.is_in_kernel(b));
        assert_eq!(d.is_in_component_kernel(b), f.is_in_component_kernel(b));
    }
    assert_eq!(d.kernel(), f.kernel());
}

/// Every vertex reached from `start` along `linked`, `start` included, ascending.
fn reached(start: u32, linked: impl Fn(u32) -> Vec<u32>) -> BTreeSet<u32> {
    let mut seen = BTreeSet::from([start]);
    let mut stack = vec![start];
    while let Some(u) = stack.pop() {
        for w in linked(u) {
            if seen.insert(w) {
                stack.push(w);
            }
        }
    }
    seen
}

/// The frozen copy of `mutable` keeps the components of the definition, and a table built from
/// `mutable`, as its `components()` builds one, holds them too; `mutable`'s searches find the same
/// ones.
fn check_kept_components(mutable: &MutableGraph) -> Result<(), TestCaseError> {
    let frozen = FrozenGraph::new(mutable);
    prop_assert!(mutable.kept_components().is_none());
    check_table(mutable, kept(&frozen))?;
    check_table(mutable, &ComponentTable::new(mutable))?;

    // The mutable graph's searches find the same components.
    prop_assert_eq!(mutable.components(), frozen.components());
    for v in 0..mutable.vertex_count() {
        let mut component = mutable.component(v).into_owned();
        component.sort_unstable();
        let kept_component = frozen.component(v);
        prop_assert_eq!(component, kept_component.as_ref());
    }
    Ok(())
}

/// `table` holds the components of `mutable` and the vertices reached by all of each, found here
/// by brute force.
fn check_table(mutable: &MutableGraph, table: &ComponentTable) -> Result<(), TestCaseError> {
    let n = mutable.vertex_count();
    let reached_from: Vec<BTreeSet<u32>> = (0..n)
        .map(|u| reached(u, |w| mutable.out_neighbors(w).to_vec()))
        .collect();
    let joined = |w| [mutable.out_neighbors(w), mutable.in_neighbors(w)].concat();
    let mut found: Vec<Vec<u32>> = Vec::new();
    for v in 0..n {
        let vertices: Vec<u32> = reached(v, joined).into_iter().collect();
        let by_all: Vec<u32> = vertices
            .iter()
            .copied()
            .filter(|w| {
                vertices
                    .iter()
                    .all(|&u| reached_from[u as usize].contains(w))
            })
            .collect();
        let component_number = table.component_number(v);
        prop_assert_eq!(table.component_vertices(component_number), &vertices[..]);
        prop_assert_eq!(table.reached_by_all(component_number), &by_all[..]);
        prop_assert_eq!(table.is_reached_by_all(v), by_all.contains(&v));
        if vertices[0] == v {
            found.push(vertices);
        }
    }

    // Numbered in the order of their smallest vertex.
    prop_assert_eq!(table.component_count() as usize, found.len());
    let numbered: Vec<Vec<u32>> = (0..table.component_count())
        .map(|c| table.component_vertices(c).to_vec())
        .collect();
    prop_assert_eq!(numbered, found);
    Ok(())
}

proptest! {
    #[test]
    fn components_match_their_definition(g in small(2), h in small(3), d in small_directed(2), e in small_directed(3)) {
        for mutable in [&g.engine, &h.engine, &d.engine, &e.engine] {
            check_kept_components(mutable)?;
        }
    }
}
