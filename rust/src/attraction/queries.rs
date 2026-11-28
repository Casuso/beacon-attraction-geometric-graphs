//! The four attraction queries (MODEL.md §6; C#'s `Attraction`): a path, the tree of a vertex,
//! the beacon's tree, and the forest. They share one steepest step, and their results agree:
//! every path is the branch of its vertex's tree, and every tree is a tree of the forest.

use std::collections::HashMap;

use super::results::{
    AttractionEnd, AttractionForest, AttractionPath, AttractionTree, StuckReason,
};
use crate::graph::engines::GraphView;
use crate::graph::links::Segment;
use crate::indexes::neighbor_index::NeighborSearch;
use crate::indexes::step::Step;
use crate::numerics::arithmetic::in_query_arithmetic;
use crate::numerics::dead_point::dead_point;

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
pub(crate) fn tree<V: GraphView>(view: &V, beacon: u32, vertex: u32) -> AttractionTree {
    in_query_arithmetic!(view, T => {
        let mut search = view.search::<T>(beacon);
        let mut known = step_cache(view);
        let (motion, step) = follow(&mut search, vertex, known.as_mut());
        let last = *motion.last().expect("a motion visits its start");
        let end = end_for(view, beacon, last, step);
        reverse_search(view, &mut search, beacon, end, known)
    })
}

/// The beacon's tree, whose vertices are the attracted set `A_V(b)`: a search down from the
/// beacon, at most `O(E)`.
pub(crate) fn beacon_tree<V: GraphView>(view: &V, beacon: u32) -> AttractionTree {
    in_query_arithmetic!(view, T => {
        let mut search = view.search::<T>(beacon);
        reverse_search(view, &mut search, beacon, AttractionEnd::Beacon { vertex: beacon }, step_cache(view))
    })
}

/// Every vertex's next vertex and end: one steepest step per vertex, `O(E)`.
pub(crate) fn forest<V: GraphView>(view: &V, beacon: u32) -> AttractionForest {
    let steps: Vec<Step> = in_query_arithmetic!(view, T => {
        let mut search = view.search::<T>(beacon);
        (0..view.vertex_count()).map(|v| search.steepest(v)).collect()
    });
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
    AttractionForest::new(beacon, ends, nexts, end_index)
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
/// level. An in-neighbor `v` of a tree vertex `u` joins the tree with next vertex `u` when its
/// step moves to `u`. A vertex's step never changes, so it joins at most once. `known` holds the
/// steps already computed, and the search adds the ones it computes; with `None` it looks every
/// step up in the search.
fn reverse_search(
    view: &impl GraphView,
    search: &mut impl NeighborSearch,
    beacon: u32,
    end: AttractionEnd,
    mut known: Option<HashMap<u32, Step>>,
) -> AttractionTree {
    let mut step_of = |v: u32| match known.as_mut() {
        Some(known) => *known.entry(v).or_insert_with(|| search.steepest(v)),
        None => search.steepest(v),
    };

    // The tree's vertices with their next vertices, in the order found; the first level is the
    // vertices directly under the end, whose paths end there.
    let mut level = under_end(&end, &mut step_of);
    let mut found: Vec<(u32, Option<u32>)> = level.iter().map(|&v| (v, None)).collect();
    while !level.is_empty() {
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

    found.sort_unstable_by_key(|&(vertex, _)| vertex);
    let (vertices, nexts) = found.into_iter().unzip();
    AttractionTree::new(beacon, end, vertices, nexts)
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
