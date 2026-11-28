//! The four attraction queries (MODEL.md §6; C#'s `Attraction`): a path, the tree of a vertex,
//! the beacon's tree, and the forest. They share one steepest step, and their results agree:
//! every path is the branch of its vertex's tree, and every tree is a tree of the forest.

use std::collections::HashMap;
use std::sync::atomic::{AtomicU32, AtomicU64, Ordering};

use rayon::slice::ParallelSliceMut;

use super::results::{
    AttractionEnd, AttractionForest, AttractionPath, AttractionTree, StuckReason,
};
use crate::graph::engines::GraphView;
use crate::graph::links::Segment;
use crate::indexes::neighbor_index::NeighborSearch;
use crate::indexes::step::Step;
use crate::numerics::arithmetic::in_query_arithmetic;
use crate::numerics::dead_point::dead_point;
use crate::numerics::integer::Integer;
use crate::parallelism::parallel_loop::{self, check};
use crate::parallelism::parallel_options::{Cancelled, ParallelOptions};

/// The path of `vertex`: its steepest steps, from it to its end.
pub(crate) fn path<V: GraphView>(view: &V, beacon: u32, vertex: u32) -> AttractionPath {
    in_query_arithmetic!(view, T => {
        let mut search = view.search::<T>(beacon);
        let (motion, step) = follow(&mut search, vertex, None);
        let last = *motion.last().expect("a motion visits its start");
        AttractionPath::new(beacon, motion, end_for(view, beacon, last, step))
    })
}

/// The tree `vertex` belongs to: up its path to the end, then a search down from that end. The
/// steps computed on the way up are kept, so the search reuses them.
pub(crate) fn tree<V: GraphView>(
    view: &V,
    beacon: u32,
    vertex: u32,
    parallel: Option<&ParallelOptions>,
) -> Result<AttractionTree, Cancelled> {
    in_query_arithmetic!(view, T => {
        let mut search = view.search::<T>(beacon);
        let mut known = step_cache(view);
        let (motion, step) = follow(&mut search, vertex, known.as_mut());
        let last = *motion.last().expect("a motion visits its start");
        let end = end_for(view, beacon, last, step);
        reverse_search::<V, T>(view, &mut search, beacon, end, known, parallel)
    })
}

/// The beacon's tree, whose vertices are the attracted set `A_V(b)`: a search down from the
/// beacon, at most `O(E)`.
pub(crate) fn beacon_tree<V: GraphView>(
    view: &V,
    beacon: u32,
    parallel: Option<&ParallelOptions>,
) -> Result<AttractionTree, Cancelled> {
    in_query_arithmetic!(view, T => {
        let mut search = view.search::<T>(beacon);
        let end = AttractionEnd::Beacon { vertex: beacon };
        reverse_search::<V, T>(view, &mut search, beacon, end, step_cache(view), parallel)
    })
}

/// Every vertex's next vertex and end: one steepest step per vertex, `O(E)`.
///
/// The steps can run in parallel, each vertex computing only its own; the ends are then found in
/// one sequential pass.
pub(crate) fn forest<V: GraphView>(
    view: &V,
    beacon: u32,
    parallel: Option<&ParallelOptions>,
) -> Result<AttractionForest, Cancelled> {
    let vertices: Vec<u32> = (0..view.vertex_count()).collect();
    let step_loop = view.neighbor_index().thresholds().step_loop;
    let steps: Vec<Step> = in_query_arithmetic!(view, T => parallel_loop::map_init(
        &vertices,
        parallel,
        step_loop,
        || view.search::<T>(beacon),
        |search, v| search.steepest(v),
    ))?;
    let nexts: Vec<Option<u32>> = steps.iter().map(|step| moves_to(*step)).collect();

    // Each vertex's end: follow its path to a vertex whose end is known, or to where it ends, and
    // give every vertex passed the same end. The beacon's end is the first. Going up the ids, the
    // first vertex met in a tree is its smallest, so the other ends come in the order of their
    // trees' smallest vertices.
    let mut ends = vec![AttractionEnd::Beacon { vertex: beacon }];
    let mut end_index: Vec<Option<u32>> = vec![None; steps.len()];
    end_index[beacon as usize] = Some(0);
    let mut dead_points: HashMap<Segment, u32> = HashMap::new(); // a segment's endpoints share its dead point

    for v in 0..view.vertex_count() {
        if end_index[v as usize].is_some() {
            continue;
        }
        let mut passed = Vec::new();
        let mut u = v;
        while end_index[u as usize].is_none()
            && let Some(next) = nexts[u as usize]
        {
            passed.push(u);
            u = next;
        }

        // u has a known end, or is where the path stops.
        if end_index[u as usize].is_none() {
            let place = place_of_end(
                view,
                beacon,
                u,
                steps[u as usize],
                &mut ends,
                &mut dead_points,
            );
            end_index[u as usize] = Some(place);
        }
        let index = end_index[u as usize];
        for w in passed {
            end_index[w as usize] = index;
        }
    }

    let end_index = end_index
        .into_iter()
        .map(|index| index.expect("every vertex has an end"))
        .collect();
    Ok(AttractionForest::new(beacon, ends, nexts, end_index))
}

/// The place in `ends` of the end where a path stops at `u` with `step`: a new end, unless it is
/// a dead point already met from its segment's other endpoint.
fn place_of_end(
    view: &impl GraphView,
    beacon: u32,
    u: u32,
    step: Step,
    ends: &mut Vec<AttractionEnd>,
    dead_points: &mut HashMap<Segment, u32>,
) -> u32 {
    if let Step::DeadPoint(next) = step {
        let segment = Segment::new(u, next);
        if let Some(&place) = dead_points.get(&segment) {
            return place;
        }
        dead_points.insert(segment, ends.len() as u32);
    }
    ends.push(end_for(view, beacon, u, step));
    ends.len() as u32 - 1
}

/// Where a tree keeps the steps it computes, so that it computes each once: `None` for stored
/// steps, which are lookups already, cheaper than the cache.
fn step_cache(view: &impl GraphView) -> Option<HashMap<u32, Step>> {
    if view.stores_steps() {
        return None;
    }
    Some(HashMap::new())
}

/// Where a step moves the object, when it reaches a neighbor.
fn moves_to(step: Step) -> Option<u32> {
    if let Step::Moves(next) = step {
        return Some(next);
    }
    None
}

/// Follows the steps from `vertex` while they move: the vertices in the order visited, and the
/// step that ends the motion. The distance to the beacon strictly decreases, so no vertex
/// repeats. `known`, if given, keeps each step computed.
fn follow(
    search: &mut impl NeighborSearch,
    vertex: u32,
    mut known: Option<&mut HashMap<u32, Step>>,
) -> (Vec<u32>, Step) {
    let mut motion = vec![vertex];
    loop {
        let u = *motion.last().expect("a motion visits its start");
        let step = search.steepest(u);
        if let Some(known) = known.as_deref_mut() {
            known.insert(u, step);
        }
        let Step::Moves(next) = step else {
            return (motion, step);
        };
        motion.push(next);
    }
}

/// The end of a motion whose last vertex is `last`, which stops with `step`.
fn end_for(view: &impl GraphView, beacon: u32, last: u32, step: Step) -> AttractionEnd {
    match step {
        Step::AtBeacon => AttractionEnd::Beacon { vertex: last },
        Step::Tie => AttractionEnd::DeadVertex {
            vertex: last,
            reason: StuckReason::Tie,
        },
        Step::NoDescent => AttractionEnd::DeadVertex {
            vertex: last,
            reason: StuckReason::NoDescent,
        },
        Step::DeadPoint(next) => {
            let point = dead_point(
                view.position(last),
                view.position(next),
                view.position(beacon),
                view.precision(),
            );
            AttractionEnd::DeadPoint {
                segment: Segment::new(last, next),
                point,
            }
        }
        Step::Moves(_) => unreachable!("a step that moves does not end a motion"),
    }
}

/// Every vertex that ends at `end`, with its next vertex: a search down from the end, level by
/// level (a level is the tree's vertices at one depth). An in-neighbor `v` of a tree vertex `u`
/// joins the tree with next vertex `u` when its step moves to `u`. A vertex's step never changes,
/// so it joins at most once. `known` holds the steps already computed, and the search adds the
/// ones it computes, so each step is computed once; with `None`, for stored steps, it looks every
/// step up in the search.
///
/// While the levels are narrow, and always without `parallel`, the search runs sequentially, so
/// a small tree costs only its own size. At the first level of at least the index's
/// `tree_level` vertices it hands off to [`expand_in_parallel`], or to
/// [`expand_reading_steps`] when the steps are stored. The tree is the same either way: next
/// vertices are unique, and the vertices are sorted at the end.
fn reverse_search<V: GraphView, T: Integer>(
    view: &V,
    search: &mut impl NeighborSearch,
    beacon: u32,
    end: AttractionEnd,
    mut known: Option<HashMap<u32, Step>>,
    parallel: Option<&ParallelOptions>,
) -> Result<AttractionTree, Cancelled> {
    let mut step_of = |v: u32| match known.as_mut() {
        Some(known) => *known.entry(v).or_insert_with(|| search.steepest(v)),
        None => search.steepest(v),
    };

    // The tree's vertices with their next vertices, in the order found; the first level is the
    // vertices directly under the end, whose paths end there.
    let mut level = under_end(&end, &mut step_of);
    let mut found: Vec<(u32, Option<u32>)> = level.iter().map(|&v| (v, None)).collect();
    let hand_off = view.neighbor_index().thresholds().tree_level;
    while !level.is_empty() && (parallel.is_none() || level.len() < hand_off) {
        check(parallel)?;
        let mut children = Vec::new();
        for &u in &level {
            for &v in view.in_neighbors(u) {
                if step_of(v) == Step::Moves(u) {
                    children.push(v);
                    found.push((v, Some(u)));
                }
            }
        }
        level = children;
    }

    if let Some(options) = parallel
        && !level.is_empty()
    {
        let deeper = match known {
            Some(known) => expand_in_parallel::<V, T>(view, beacon, level, known, options)?,
            None => expand_reading_steps::<V, T>(view, beacon, level, options)?,
        };
        found.extend(deeper);
        found.par_sort_unstable_by_key(|&(vertex, _)| vertex);
    } else {
        found.sort_unstable_by_key(|&(vertex, _)| vertex);
    }
    let (vertices, nexts) = found.into_iter().unzip();
    Ok(AttractionTree::new(beacon, end, vertices, nexts))
}

/// The rest of a reverse search, from `level` on, each level in one parallel pass; the steps of
/// the sequential phase (`known`) come in first. Returns the vertices found, each with its next
/// vertex.
///
/// In the pass, each vertex of the level claims the steps of its in-neighbors that no thread has
/// claimed yet, and computes them. A claimed vertex whose step moves into the current level joins
/// the next one, added by the thread that claimed it. A vertex claimed in an earlier level
/// already has its step, stored before that level's pass ended; it joins when the vertex it moves
/// to is in the current level, added by that vertex's thread. A vertex claimed in this level by
/// another thread is left to that thread. Claims record their level, so each thread knows which
/// case it is in, and each vertex joins exactly once: its next vertex is unique, and its claim is
/// taken once. Nothing needs a lock; the level of each vertex is recorded between the passes.
fn expand_in_parallel<V: GraphView, T: Integer>(
    view: &V,
    beacon: u32,
    mut level: Vec<u32>,
    known: HashMap<u32, Step>,
    parallel: &ParallelOptions,
) -> Result<Vec<(u32, Option<u32>)>, Cancelled> {
    let n = view.vertex_count() as usize;
    // claimed_at[v]: 0 while no thread has taken v's step, 1 if the sequential phase kept it, and
    // the claim of the level whose expansion took it otherwise. steps[v] holds the step once taken.
    let claimed_at: Vec<AtomicU32> = (0..n).map(|_| AtomicU32::new(0)).collect();
    let steps: Vec<AtomicU64> = (0..n).map(|_| AtomicU64::new(0)).collect();
    for (v, step) in known {
        steps[v as usize].store(step.to_bits(), Ordering::Relaxed);
        claimed_at[v as usize].store(1, Ordering::Relaxed);
    }
    // level_of[v]: the number of v's level, from 1 at the hand-off; 0 for the levels before it and
    // the vertices not in the tree (yet).
    let mut level_of = vec![0; n];
    for &v in &level {
        level_of[v as usize] = 1;
    }

    let tree_level = view.neighbor_index().thresholds().tree_level;
    let mut found = Vec::new();
    let mut number = 1;
    while !level.is_empty() {
        let claim = number + 1;
        let level_of_now = &level_of;
        let children = parallel_loop::map_init(
            &level,
            Some(parallel),
            tree_level,
            || view.search::<T>(beacon),
            |search, u| {
                let mut children = Vec::new();
                for &v in view.in_neighbors(u) {
                    let claimed = claimed_at[v as usize].load(Ordering::Acquire);
                    if claimed == 0 {
                        // Not claimed yet: claim it and compute its step. If another thread
                        // claims it first, in this level, that thread adds it if it joins.
                        let taken = claimed_at[v as usize].compare_exchange(
                            0,
                            claim,
                            Ordering::AcqRel,
                            Ordering::Acquire,
                        );
                        if taken.is_err() {
                            continue;
                        }
                        let step = search.steepest(v);
                        steps[v as usize].store(step.to_bits(), Ordering::Release);
                        if let Step::Moves(next) = step
                            && level_of_now[next as usize] == number
                        {
                            children.push((v, next));
                        }
                    } else if claimed != claim {
                        // Claimed before this level: its step is stored, and it joins if it
                        // moves to u.
                        let step = Step::from_bits(steps[v as usize].load(Ordering::Acquire));
                        if step == Step::Moves(u) {
                            children.push((v, u));
                        }
                    }
                    // Otherwise another thread claimed it in this level, and adds it if it joins.
                }
                children
            },
        )?;

        level = Vec::new();
        for (v, next) in children.into_iter().flatten() {
            level_of[v as usize] = number + 1;
            found.push((v, Some(next)));
            level.push(v);
        }
        number += 1;
    }
    Ok(found)
}

/// The rest of a reverse search, from `level` on, when the index stores its steps: each level in
/// one parallel pass, each vertex of it reading its in-neighbors' steps. A vertex has one next
/// vertex, which is in one level at most, so only the thread expanding that vertex adds it: each
/// vertex joins exactly once, with no claims. Claims would only make each step computed once, and
/// a stored step is not computed.
fn expand_reading_steps<V: GraphView, T: Integer>(
    view: &V,
    beacon: u32,
    mut level: Vec<u32>,
    parallel: &ParallelOptions,
) -> Result<Vec<(u32, Option<u32>)>, Cancelled> {
    let tree_level = view.neighbor_index().thresholds().tree_level;
    let mut found = Vec::new();
    while !level.is_empty() {
        let children = parallel_loop::map_init(
            &level,
            Some(parallel),
            tree_level,
            || view.search::<T>(beacon),
            |search, u| {
                let moving_to_u = view
                    .in_neighbors(u)
                    .iter()
                    .filter(|&&v| search.steepest(v) == Step::Moves(u));
                moving_to_u.map(|&v| (v, u)).collect::<Vec<_>>()
            },
        )?;
        level = Vec::new();
        for (v, next) in children.into_iter().flatten() {
            found.push((v, Some(next)));
            level.push(v);
        }
    }
    Ok(found)
}

/// The vertices directly under `end`: the beacon or the dead vertex itself, or the endpoints that
/// slide into the dead point (one or two).
fn under_end(end: &AttractionEnd, step_of: &mut impl FnMut(u32) -> Step) -> Vec<u32> {
    match end {
        AttractionEnd::Beacon { vertex } | AttractionEnd::DeadVertex { vertex, .. } => {
            vec![*vertex]
        }
        AttractionEnd::DeadPoint { segment, .. } => {
            let (u, v) = (segment.u(), segment.v());
            [(u, v), (v, u)]
                .into_iter()
                .filter(|&(p, q)| step_of(p) == Step::DeadPoint(q))
                .map(|(p, _)| p)
                .collect()
        }
    }
}
