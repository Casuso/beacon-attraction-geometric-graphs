//! The cone k-d tree (MODEL.md §7; C#'s `KDTreeIndex` and `KDTreeSearch`), from 3D: each vertex's
//! neighbors grouped by the face of the cube their direction points through, and each face's
//! neighbors arranged as a k-d tree on their face coordinates. A step goes down toward `ub`, then
//! back up, skipping every face and every side of a cut that the half-space test proves strictly
//! less steep than the steepest neighbor so far: usually `O(log deg u)`, `O(deg u)` at worst.
//!
//! The tree needs no nodes: every part of it is a range of a vertex's out-neighbors. A part that
//! is not a leaf has its cut's neighbor `w` in the middle, the lower part before it and the upper
//! part after it, on the axis its depth gives ([`cut_axis`]). So the index holds only where each
//! face's range starts.

use super::geometric_search::GeometricSearch;
use super::neighbor_index::NeighborSearch;
use super::step::Step;
use crate::graph::engines::GraphView;
use crate::numerics::integer::Integer;
use crate::numerics::predicates::{
    CubeFace, face, face_coordinate_order, half_space_less_steep_from_terms,
};
use crate::numerics::vector_math::{direction, dot};

/// The out-degree up to which scanning beats the tree: `d·(d + 1)`, C#'s measured value from 3D
/// to 6D, until Rust measures its own (`benches/neighbor_search.rs`).
pub(crate) fn default_scan_out_degree(dimension: usize) -> usize {
    dimension * (dimension + 1)
}

/// The leaf size that searched fastest in C#: 4 in 3D, 8 above.
pub(crate) fn default_leaf_size(dimension: usize) -> usize {
    if dimension == 3 {
        return 4;
    }
    8
}

/// The axis of a cut at `depth` (0 for a face's first cut): the axes other than the face's own,
/// in increasing order, then again (MODEL.md §7).
pub(crate) fn cut_axis(on: CubeFace, depth: usize, dimension: usize) -> usize {
    let axis = depth % (dimension - 1);
    if axis < on.axis {
        return axis;
    }
    axis + 1
}

/// The cone k-d tree's index over a frozen graph of dimension 3 or more, whose out-neighbors
/// [`arrange`] has ordered.
#[derive(Clone, Debug)]
pub(crate) struct KDTreeIndex {
    /// A vertex with at most this many out-neighbors is scanned instead of searched; it has no
    /// tree.
    pub(crate) scan_out_degree: usize,
    /// A part with at most this many neighbors is a leaf: its neighbors are considered one by one.
    pub(crate) leaf_size: usize,
    /// The number of faces of the cube: `2d`.
    face_count: usize,
    /// Per vertex, `2d + 1` offsets into its out-neighbors: face `f` is `[starts[f], starts[f + 1])`,
    /// and the last offset is the out-degree. All zero for a vertex that is scanned.
    face_starts: Vec<u32>,
}

impl KDTreeIndex {
    /// The index of a graph of `vertex_count` vertices in `dimension` dimensions, whose face
    /// starts are all zero until [`arrange`] fills them.
    pub(crate) fn new(
        dimension: usize,
        vertex_count: u32,
        scan_out_degree: usize,
        leaf_size: usize,
    ) -> KDTreeIndex {
        assert!(
            dimension >= 3,
            "the cone k-d tree is for graphs of dimension 3 or more"
        );
        assert!(leaf_size >= 1, "a leaf holds at least one neighbor");
        let face_count = 2 * dimension;
        let face_starts = vec![0; vertex_count as usize * (face_count + 1)];
        KDTreeIndex {
            scan_out_degree,
            leaf_size,
            face_count,
            face_starts,
        }
    }

    /// Where each face's neighbors start in the out-neighbors of `u`: face `f` is
    /// `[starts[f], starts[f + 1])`, and the last entry is the out-degree.
    pub(crate) fn face_starts(&self, u: u32) -> &[u32] {
        let stride = self.face_count + 1;
        &self.face_starts[u as usize * stride..(u as usize + 1) * stride]
    }

    fn face_starts_mut(&mut self, u: u32) -> &mut [u32] {
        let stride = self.face_count + 1;
        &mut self.face_starts[u as usize * stride..(u as usize + 1) * stride]
    }

    /// Arranges the out-neighbors of `u` at `pu`, in place, as its cone k-d tree, and records
    /// where each face starts, unless `u` has at most the scan out-degree: then its neighbors keep
    /// their order. `position(v)` is where neighbor `v` is. The comparisons are exact, in the
    /// integer type `T`, which the face coordinate order's bound always allows when the graph's
    /// queries do (MODEL.md §8.2).
    pub(crate) fn arrange<'a, T: Integer>(
        &mut self,
        u: u32,
        pu: &[i128],
        neighbors: &mut [u32],
        position: impl Fn(u32) -> &'a [i128],
    ) {
        if neighbors.len() <= self.scan_out_degree {
            return; // scanned: no tree
        }
        let dimension = pu.len();
        let leaf_size = self.leaf_size;

        // Each neighbor with its direction and its face, measured once, then grouped by face:
        // the sort is stable, so each face keeps the source's order.
        let mut measured: Vec<(u32, Vec<T>, usize)> = neighbors
            .iter()
            .map(|&v| {
                let mut uv = vec![T::zero(); dimension];
                direction(pu, position(v), &mut uv);
                let number = face(&uv).number();
                (v, uv, number)
            })
            .collect();
        measured.sort_by_key(|&(_, _, number)| number);

        // Where each face starts: its count, summed over the faces before it.
        let starts = self.face_starts_mut(u);
        starts.fill(0);
        for (_, _, number) in &measured {
            starts[number + 1] += 1;
        }
        for f in 0..2 * dimension {
            starts[f + 1] += starts[f];
        }

        let mut arranged: Vec<(u32, Vec<T>)> =
            measured.into_iter().map(|(v, uv, _)| (v, uv)).collect();
        for f in 0..2 * dimension {
            let range = starts[f] as usize..starts[f + 1] as usize;
            arrange_part(&mut arranged[range], CubeFace::from_number(f), 0, leaf_size);
        }
        for (neighbor, (v, _)) in neighbors.iter_mut().zip(arranged) {
            *neighbor = v;
        }
    }
}

/// Arranges one part of a face: sorted by the face coordinate of its cut, so the middle neighbor
/// `w` (at `length / 2`) has the neighbors at most its coordinate before it, and those at least its
/// coordinate after it. `w` stays in place, and the parts before and after it are arranged the
/// same way one level deeper. The search reads the part the same way.
fn arrange_part<T: Integer>(
    part: &mut [(u32, Vec<T>)],
    on: CubeFace,
    depth: usize,
    leaf_size: usize,
) {
    if part.len() <= leaf_size {
        return;
    }
    let dimension = part[0].1.len();
    let axis = cut_axis(on, depth, dimension);
    part.sort_by(|(_, uv), (_, uw)| face_coordinate_order(uv, uw, on, axis));
    let middle = part.len() / 2;
    let (lower, rest) = part.split_at_mut(middle);
    arrange_part(lower, on, depth + 1, leaf_size);
    arrange_part(&mut rest[1..], on, depth + 1, leaf_size);
}

/// The steepest neighbor by searching the cone k-d tree: down toward `ub`, then back up, skipping
/// every face and every side of a cut that the half-space test proves strictly less steep than
/// the steepest neighbor so far. A vertex with few out-neighbors is scanned instead.
pub(crate) struct KDTreeSearch<'a, V: GraphView, T: Integer> {
    search: GeometricSearch<'a, V, T>,
    walk: TreeWalk<'a, T>,
}

impl<'a, V: GraphView, T: Integer> KDTreeSearch<'a, V, T> {
    pub(crate) fn new(view: &'a V, index: &'a KDTreeIndex, beacon: u32) -> KDTreeSearch<'a, V, T> {
        let walk = TreeWalk {
            index,
            uw: vec![T::zero(); view.dimension()],
            ub_squared_length: T::zero(),
            sine_term: T::zero(),
            sine_term_stale: true,
        };
        KDTreeSearch {
            search: GeometricSearch::new(view, beacon),
            walk,
        }
    }
}

impl<V: GraphView, T: Integer> NeighborSearch for KDTreeSearch<'_, V, T> {
    fn steepest(&mut self, u: u32) -> Step {
        let walk = &mut self.walk;
        self.search.step(u, |search| walk.find_steepest(search, u))
    }
}

/// The walk of one step through a vertex's tree, and what it keeps between the tests.
struct TreeWalk<'a, T: Integer> {
    index: &'a KDTreeIndex,
    /// `uw`, for the neighbor a cut goes through.
    uw: Vec<T>,
    /// `|ub|²`, for the half-space test.
    ub_squared_length: T,
    /// `|uv|²·|ub|² − (uv·ub)²` of the steepest neighbor so far, computed when a test first needs
    /// it.
    sine_term: T,
    /// The steepest neighbor changed since `sine_term` was computed.
    sine_term_stale: bool,
}

impl<T: Integer> TreeWalk<'_, T> {
    fn find_steepest<V: GraphView>(&mut self, search: &mut GeometricSearch<'_, V, T>, u: u32) {
        let neighbors = search.view().out_neighbors(u);
        if neighbors.len() <= self.index.scan_out_degree {
            for &v in neighbors {
                search.consider(v); // few neighbors: the linear scan is faster, and there is no tree
            }
            return;
        }
        self.ub_squared_length = dot(search.ub(), search.ub());
        self.sine_term_stale = true;
        let index = self.index;
        let starts = index.face_starts(u);
        let part = |f: usize| &neighbors[starts[f] as usize..starts[f + 1] as usize];

        // The face of ub first: its neighbors are the closest to ub, so they give a steepest
        // neighbor that rules out the most.
        let first = face(search.ub());
        self.search_part(search, u, part(first.number()), first, 0);
        for f in 0..index.face_count {
            let on = CubeFace::from_number(f);
            if f != first.number() && !part(f).is_empty() && self.face_may_hold_steepest(search, on)
            {
                self.search_part(search, u, part(f), on, 0);
            }
        }
    }

    /// Searches one part of face `on`'s tree: a leaf is scanned. Otherwise its cut's neighbor is
    /// considered, then the side of the cut that holds `ub`, then the other side unless the
    /// half-space test rules it out.
    fn search_part<V: GraphView>(
        &mut self,
        search: &mut GeometricSearch<'_, V, T>,
        u: u32,
        part: &[u32],
        on: CubeFace,
        depth: usize,
    ) {
        if part.len() <= self.index.leaf_size {
            for &v in part {
                self.sine_term_stale |= search.consider(v);
            }
            return;
        }

        // The cut through the middle neighbor w, on axis j of face (i, s): the plane h·up = 0 with
        // h = |uwᵢ|·eⱼ − s·uwⱼ·eᵢ. The lower part, before w, lies in h·up ≤ 0, and the upper part,
        // after w, in h·up ≥ 0 (arrange made them so).
        let middle = part.len() / 2;
        let w = part[middle];
        self.sine_term_stale |= search.consider(w);
        let (i, j) = (on.axis, cut_axis(on, depth, self.uw.len()));
        direction(
            search.view().position(u),
            search.view().position(w),
            &mut self.uw,
        );
        let uw_i = self.uw[i].abs();
        let signed_uw_j = if on.sign > 0 {
            self.uw[j].clone()
        } else {
            self.uw[j].neg()
        }; // s·uwⱼ
        let ub = search.ub();
        let normal_dot = uw_i.mul(&ub[j]).sub(&signed_uw_j.mul(&ub[i])); // h·ub
        let normal_squared_length = uw_i.mul(&uw_i).add(&self.uw[j].mul(&self.uw[j])); // |h|²

        let (lower, upper) = (&part[..middle], &part[middle + 1..]);
        let (near, far) = if normal_dot.is_negative() {
            (lower, upper)
        } else {
            (upper, lower)
        };
        self.search_part(search, u, near, on, depth + 1);
        // The other side lies in the half-space on the other side of the cut, whose normal's dot
        // with ub is −|h·ub|.
        if self.may_hold_steepest(search, &normal_dot.abs().neg(), &normal_squared_length) {
            self.search_part(search, u, far, on, depth + 1);
        }
    }

    /// Whether face `(i, s)` may hold a neighbor at least as steep as the steepest so far: false
    /// when the half-space test rules out one of its bounding half-spaces, `s·upᵢ ≥ 0`, and
    /// `s·upᵢ − upⱼ ≥ 0`, `s·upᵢ + upⱼ ≥ 0` for every other axis `j` (MODEL.md §7).
    fn face_may_hold_steepest<V: GraphView>(
        &mut self,
        search: &GeometricSearch<'_, V, T>,
        on: CubeFace,
    ) -> bool {
        let ub = search.ub();
        let signed_ub_i = if on.sign > 0 {
            ub[on.axis].clone()
        } else {
            ub[on.axis].neg()
        }; // s·ubᵢ
        if !self.may_hold_steepest(search, &signed_ub_i, &T::from_i128(1)) {
            return false;
        }
        let two = T::from_i128(2);
        for (j, ub_j) in ub.iter().enumerate() {
            if j == on.axis {
                continue;
            }
            if !self.may_hold_steepest(search, &signed_ub_i.sub(ub_j), &two)
                || !self.may_hold_steepest(search, &signed_ub_i.add(ub_j), &two)
            {
                return false;
            }
        }
        true
    }

    /// Whether the half-space `h·up ≥ 0`, given `h·ub` and `|h|²`, may hold a neighbor at least as
    /// steep as the steepest so far. Before any neighbor descends, nothing is ruled out. The
    /// steepest neighbor's part of the test is computed once per steepest neighbor, when a test
    /// first needs it.
    fn may_hold_steepest<V: GraphView>(
        &mut self,
        search: &GeometricSearch<'_, V, T>,
        normal_dot: &T,
        normal_squared_length: &T,
    ) -> bool {
        if !search.has_steepest() || !normal_dot.is_negative() {
            return true; // nothing descends yet, or ub is in the half-space or on its plane
        }
        let squared_length = search.steepest_squared_length();
        if self.sine_term_stale {
            let dot = search.steepest_dot();
            self.sine_term = squared_length
                .mul(&self.ub_squared_length)
                .sub(&dot.mul(dot));
            self.sine_term_stale = false;
        }
        !half_space_less_steep_from_terms(
            normal_dot,
            normal_squared_length,
            squared_length,
            &self.sine_term,
        )
    }
}
