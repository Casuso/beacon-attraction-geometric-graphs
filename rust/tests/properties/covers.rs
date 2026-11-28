//! The covers (`conformance/PROPERTIES.md`, "Covers"; MODEL.md §6, "Cover"; §9), on random
//! graphs: the minimum cover attracts every vertex and is minimum, checked against a brute force
//! over sets of beacons; the greedy cover attracts every vertex, keeps no redundant beacon, and
//! is no smaller than the minimum; every form of a graph gives the same covers. The small graphs
//! are mostly decided by the reductions; the medium ones often need the search.

use std::collections::HashMap;
use std::time::Duration;

use beacon_attraction::{AttractionGraph, Cover, NeighborIndexKind, ParallelOptions};
use proptest::prelude::*;

use crate::cases::check_cases;
use crate::recipes::{
    medium, medium_directed, random_geometric, small, small_directed, without_some_arcs,
};

/// The attracted set of every vertex, as a bitset: the recipes have at most 20 vertices.
fn attracted_sets(graph: &dyn AttractionGraph) -> Vec<u32> {
    let attracted_set = |beacon: u32| {
        graph
            .attraction_beacon_tree(beacon)
            .vertices()
            .iter()
            .map(|&v| 1 << v)
            .sum()
    };
    (0..graph.vertex_count()).map(attracted_set).collect()
}

/// The size of a minimum cover, by brute force over sets of beacons. Every cover holds an
/// attractor of the smallest uncovered vertex, so the fewest beacons that cover some vertices
/// are one of its attractors and the fewest that cover the rest.
fn minimum_size(attracted: &[u32]) -> usize {
    fn fewest(uncovered: u32, attracted: &[u32], known: &mut HashMap<u32, usize>) -> usize {
        if uncovered == 0 {
            return 0;
        }
        if let Some(&size) = known.get(&uncovered) {
            return size;
        }
        let smallest = uncovered.trailing_zeros();
        let attractors = (0..attracted.len()).filter(|&b| attracted[b] >> smallest & 1 == 1);
        let size = attractors
            .map(|b| 1 + fewest(uncovered & !attracted[b], attracted, known))
            .min()
            .expect("every vertex attracts itself");
        known.insert(uncovered, size);
        size
    }
    let everything = if attracted.len() == 32 {
        u32::MAX
    } else {
        (1 << attracted.len()) - 1
    };
    fewest(everything, attracted, &mut HashMap::new())
}

fn covers_every_vertex(attracted: &[u32], cover: &Cover) -> bool {
    let covered = cover
        .beacons()
        .iter()
        .fold(0, |covered, &b| covered | attracted[b as usize]);
    covered.count_ones() as usize == attracted.len()
}

/// The cover attracts every vertex, is proven minimum, and has the brute force's size. Without
/// time to search, the cover still attracts every vertex, and its lower bound and size bracket
/// the minimum.
fn check_the_minimum_cover_is_minimum(graph: &dyn AttractionGraph) -> Result<(), TestCaseError> {
    let attracted = attracted_sets(graph);
    let cover = graph.minimum_cover(None);
    prop_assert!(covers_every_vertex(&attracted, &cover));
    prop_assert!(cover.is_optimal());
    prop_assert_eq!(cover.len(), minimum_size(&attracted));

    let unsearched = graph.minimum_cover(Some(Duration::ZERO));
    prop_assert!(covers_every_vertex(&attracted, &unsearched));
    prop_assert!(unsearched.lower_bound() <= cover.len() && cover.len() <= unsearched.len());
    Ok(())
}

/// The beacons attract every vertex, and each attracts a vertex that no other beacon of the cover
/// attracts: the prune and the swaps leave no redundant beacon.
fn check_irredundant_cover(
    graph: &dyn AttractionGraph,
    cover: &Cover,
) -> Result<(), TestCaseError> {
    let attracted: Vec<Vec<u32>> = cover
        .beacons()
        .iter()
        .map(|&b| graph.attraction_beacon_tree(b).vertices().to_vec())
        .collect();
    let mut attractors = vec![0; graph.vertex_count() as usize];
    for &v in attracted.iter().flatten() {
        attractors[v as usize] += 1;
    }
    prop_assert!(
        attractors.iter().all(|&count| count > 0),
        "a vertex is not attracted"
    );
    for (beacon, vertices) in cover.beacons().iter().zip(&attracted) {
        prop_assert!(
            vertices.iter().any(|&v| attractors[v as usize] == 1),
            "beacon {} is redundant",
            beacon
        );
    }
    Ok(())
}

/// The greedy cover is an irredundant cover, and a minimum cover, by brute force, is no larger,
/// and no smaller than its lower bound.
fn check_the_greedy_cover_is_irredundant(graph: &dyn AttractionGraph) -> Result<(), TestCaseError> {
    let cover = graph.greedy_cover(None);
    check_irredundant_cover(graph, &cover)?;
    let minimum = minimum_size(&attracted_sets(graph));
    prop_assert!(cover.lower_bound() <= minimum && minimum <= cover.len());
    Ok(())
}

proptest! {
    #[test]
    fn the_minimum_cover_is_minimum(g in small(2), h in small(3), d in small_directed(2), e in small_directed(3)) {
        for graph in [&g as &dyn AttractionGraph, &h, &d, &e] {
            check_the_minimum_cover_is_minimum(graph)?;
        }
    }

    #[test]
    fn the_minimum_cover_is_minimum_on_medium_graphs(g in medium(2), h in medium(3), d in medium_directed(2), e in medium_directed(3)) {
        for graph in [&g as &dyn AttractionGraph, &h, &d, &e] {
            check_the_minimum_cover_is_minimum(graph)?;
        }
    }

    #[test]
    fn the_greedy_cover_is_irredundant(g in small(2), h in small(3), d in small_directed(2), e in small_directed(3)) {
        for graph in [&g as &dyn AttractionGraph, &h, &d, &e] {
            check_the_greedy_cover_is_irredundant(graph)?;
        }
    }

    #[test]
    fn the_greedy_cover_is_irredundant_on_medium_graphs(g in medium(2), h in medium(3), d in medium_directed(2), e in medium_directed(3)) {
        for graph in [&g as &dyn AttractionGraph, &h, &d, &e] {
            check_the_greedy_cover_is_irredundant(graph)?;
        }
    }

    /// Every form of a graph gives the same covers: the minimum cover does not depend on the form
    /// here, so neither do the greedy cover's small components.
    #[test]
    fn every_form_of_the_graph_gives_the_same_covers(g in medium(2), h in medium(3)) {
        for graph in [&g, &h] {
            let (minimum, greedy) = (graph.minimum_cover(None), graph.greedy_cover(None));
            let directed = graph.to_directed();
            let precomputed = graph.to_frozen_with(NeighborIndexKind::Precomputed, &ParallelOptions::default()).unwrap();
            let forms: [&dyn AttractionGraph; 4] = [&graph.to_frozen(), &precomputed, &directed, &directed.to_frozen()];
            for form in forms {
                prop_assert_eq!(&form.minimum_cover(None), &minimum);
                prop_assert_eq!(&form.greedy_cover(None), &greedy);
            }
        }
    }
}

/// 200 to 800 vertices at average degree 3 to 9, and their directed copies with up to a third of
/// their arcs removed: many rounds, and swaps that replace beacons. Too large for the brute
/// force, so only what a single cover shows. Large graphs, so 20 cases, as Python's.
#[test]
fn the_greedy_cover_is_irredundant_on_random_geometric_graphs() {
    let dimension = prop::sample::select(vec![2_usize, 3]);
    let strategy = (
        dimension,
        200..=800_usize,
        3..=9_usize,
        any::<u64>(),
        0..=3_u32,
    );
    check_cases(
        20,
        strategy,
        |(dimension, n, degree, seed, removed_tenths)| {
            let g = random_geometric(dimension, n, degree, seed);
            let d = without_some_arcs(g.to_directed(), seed, f64::from(removed_tenths) / 10.0);
            check_irredundant_cover(&g, &g.greedy_cover(None))?;
            check_irredundant_cover(&d, &d.greedy_cover(None))
        },
    );
}
