//! The covers of a graph (MODEL.md §6, "Cover"; §9; C#'s `Covers`): the entry points the graphs
//! call. Attraction never leaves a component, so a graph's cover is its components' covers put
//! together, and so is its lower bound.

use std::time::{Duration, Instant};

use super::results::Cover;
use super::{greedy_covers, minimum_covers};
use crate::graph::engines::GraphView;
use crate::parallelism::parallel_loop;
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};

/// A minimum cover, or with a time limit the best cover found and a lower bound. The limit
/// counts from the call; the kernel tests, the attracted sets and the reductions always run in
/// full. With `parallel`, the components are covered in parallel, and within each one its kernel
/// tests and attracted sets; the token cancels any stage.
pub(crate) fn minimum_cover<V: GraphView>(
    view: &V,
    time_limit: Option<Duration>,
    parallel: Option<&ParallelOptions>,
) -> Result<Cover, Cancelled> {
    by_components(view, time_limit, parallel, minimum_covers::component_cover)
}

/// The greedy cover, with its lower bound. The time limit stops only the small components'
/// searches. With `parallel`, the components are covered in parallel, and within each one its
/// kernel tests and its trees; the token cancels any stage.
pub(crate) fn greedy_cover<V: GraphView>(
    view: &V,
    time_limit: Option<Duration>,
    parallel: Option<&ParallelOptions>,
) -> Result<Cover, Cancelled> {
    by_components(view, time_limit, parallel, greedy_covers::component_cover)
}

/// How one component is covered, given its vertices, ascending, the deadline and the options:
/// the minimum way or the greedy way.
type ComponentCover<V> =
    fn(&V, &[u32], Option<Instant>, Option<&ParallelOptions>) -> Result<Cover, Cancelled>;

/// The components' covers, each by `component_cover`, put together.
fn by_components<V: GraphView>(
    view: &V,
    time_limit: Option<Duration>,
    parallel: Option<&ParallelOptions>,
    component_cover: ComponentCover<V>,
) -> Result<Cover, Cancelled> {
    // A limit too long to represent is no limit.
    let deadline = time_limit.and_then(|limit| Instant::now().checked_add(limit));
    // Each component is covered on its own. Their costs differ a lot, from an isolated vertex to
    // a component that needs the search, so the loop goes parallel from two.
    let covers = parallel_loop::map(view.components(), parallel, 2, |component| {
        component_cover(view, &component, deadline, parallel)
    })?;
    let covers: Vec<Cover> = covers.into_iter().collect::<Result<_, _>>()?;
    let beacons = covers
        .iter()
        .flat_map(|cover| cover.beacons().iter().copied())
        .collect();
    let lower_bound = covers.iter().map(Cover::lower_bound).sum();
    Ok(Cover::new(beacons, lower_bound))
}
