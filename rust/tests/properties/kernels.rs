//! The kernels (`conformance/PROPERTIES.md`, "Attraction and kernels"; MODEL.md §6): the vertex
//! kernel and each component kernel are exactly the vertices whose attracted set is the whole
//! graph, or the whole component, and the yes-or-no queries agree. Checked on random small
//! graphs, undirected and directed, against attracted sets and components computed here
//! independently.

use std::collections::BTreeSet;

use beacon_attraction::{AttractionGraph, DirectedGraph, UndirectedGraph};
use proptest::prelude::*;

use crate::recipes::{small, small_directed};

/// Each vertex's component, with the links taken either way (MODEL.md §2, M4).
fn components_by_vertex(vertex_count: u32, links: &[(u32, u32)]) -> Vec<BTreeSet<u32>> {
    let mut joined = vec![Vec::new(); vertex_count as usize];
    for &(u, v) in links {
        joined[u as usize].push(v);
        joined[v as usize].push(u);
    }
    let component = |start: u32| {
        let (mut seen, mut stack) = (BTreeSet::from([start]), vec![start]);
        while let Some(u) = stack.pop() {
            for &w in &joined[u as usize] {
                if seen.insert(w) {
                    stack.push(w);
                }
            }
        }
        seen
    };
    (0..vertex_count).map(component).collect()
}

fn check_kernels_follow_the_definition(
    graph: &dyn AttractionGraph,
    links: &[(u32, u32)],
) -> Result<(), TestCaseError> {
    let n = graph.vertex_count();
    let attracted: Vec<BTreeSet<u32>> = (0..n)
        .map(|b| {
            graph
                .attraction_beacon_tree(b)
                .vertices()
                .iter()
                .copied()
                .collect()
        })
        .collect();
    let everything: BTreeSet<u32> = (0..n).collect();
    let component = components_by_vertex(n, links);

    let kernel: Vec<u32> = (0..n)
        .filter(|&b| attracted[b as usize] == everything)
        .collect();
    prop_assert_eq!(graph.kernel(), kernel);
    for v in 0..n {
        let attracts_all = attracted[v as usize] == everything;
        prop_assert_eq!(graph.is_in_kernel(v), attracts_all);
        let own = &component[v as usize];
        let component_kernel: Vec<u32> = own
            .iter()
            .copied()
            .filter(|&b| &attracted[b as usize] == own)
            .collect();
        prop_assert_eq!(graph.component_kernel(v), component_kernel);
        prop_assert_eq!(
            graph.is_in_component_kernel(v),
            &attracted[v as usize] == own
        );
    }
    Ok(())
}

proptest! {
    #[test]
    fn kernels_follow_the_definition(g in small(2), h in small(3)) {
        for graph in [&g, &h] {
            let edges: Vec<(u32, u32)> = graph.edges().map(|edge| (edge.u(), edge.v())).collect();
            check_kernels_follow_the_definition(graph, &edges)?;
            check_kernels_follow_the_definition(&graph.to_frozen(), &edges)?;
        }
    }

    #[test]
    fn kernels_follow_the_definition_directed(d in small_directed(2), e in small_directed(3)) {
        for graph in [&d, &e] {
            let arcs: Vec<(u32, u32)> = graph.arcs().map(|arc| (arc.u(), arc.v())).collect();
            check_kernels_follow_the_definition(graph, &arcs)?;
            check_kernels_follow_the_definition(&graph.to_frozen(), &arcs)?;
        }
    }
}
