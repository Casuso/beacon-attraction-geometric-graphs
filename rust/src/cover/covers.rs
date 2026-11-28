//! The covers of a graph (MODEL.md §6, "Cover"; §9; C#'s `Covers`): the entry points the graphs
//! call. Attraction never leaves a component, so a graph's cover is its components' covers put
//! together, and so is its lower bound.

use std::time::{Duration, Instant};

use super::results::Cover;
use super::{greedy_covers, minimum_covers};
use crate::graph::engines::GraphView;

/// A minimum cover, or with a time limit the best cover found and a lower bound. The limit
/// counts from the call; the kernel tests, the attracted sets and the reductions always run in
/// full.
pub(crate) fn minimum_cover<V: GraphView>(view: &V, time_limit: Option<Duration>) -> Cover {
    by_components(view, time_limit, minimum_covers::component_cover)
}

/// The greedy cover, with its lower bound. The time limit stops only the small components'
/// searches.
pub(crate) fn greedy_cover<V: GraphView>(view: &V, time_limit: Option<Duration>) -> Cover {
    by_components(view, time_limit, greedy_covers::component_cover)
}

/// The covers of the components, each by `component_cover`, put together.
fn by_components<V: GraphView>(
    view: &V,
    time_limit: Option<Duration>,
    component_cover: fn(&V, &[u32], Option<Instant>) -> Cover,
) -> Cover {
    // A limit too long to represent is no limit.
    let deadline = time_limit.and_then(|limit| Instant::now().checked_add(limit));
    let covers: Vec<Cover> = view
        .components()
        .iter()
        .map(|component| component_cover(view, component, deadline))
        .collect();
    let beacons = covers
        .iter()
        .flat_map(|cover| cover.beacons().iter().copied())
        .collect();
    let lower_bound = covers.iter().map(Cover::lower_bound).sum();
    Cover::new(beacons, lower_bound)
}
