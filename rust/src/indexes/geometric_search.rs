//! The steepest step computed from the coordinates, decided the same way by every geometric index
//! (MODEL.md §4, §5, §7; C#'s `GeometricSearch`).

use std::cmp::Ordering;

use super::step::Step;
use crate::graph::engines::GraphView;
use crate::numerics::integer::Integer;
use crate::numerics::predicates::{P3Region, p1_from_dot, p2_cosine, p2_tangent, p3};
use crate::numerics::vector_math::{cross, direction, dot};

/// The steepest step of each vertex toward one beacon, computed from the coordinates in the
/// integer type `T`. Each index walks its own structure, calling
/// [`consider`](GeometricSearch::consider) on every neighbor that can be the steepest; the
/// selection (P1, P2, ties) and P3 are here, once.
///
/// Each direction is measured once (MODEL.md §5): its number `uv·ub` serves P1, P2 and P3's `n`,
/// and P2's second number is `|uv × ub|` in 2D (the tangent form) or `|uv|²` otherwise (the
/// cosine form). A search keeps the steepest neighbor so far and reuses its vectors, so each
/// thread uses its own.
pub(crate) struct GeometricSearch<'a, V: GraphView, T: Integer> {
    view: &'a V,
    beacon: u32,
    planar: bool,
    /// The vertex of the current step, and `ub = b − u`.
    u: u32,
    ub: Vec<T>,
    /// `uv`, for the neighbor being considered.
    uv: Vec<T>,
    /// The steepest neighbor so far, if one descends, with its numbers.
    steepest: Option<u32>,
    /// Another neighbor is exactly as steep.
    tie: bool,
    /// `uv·ub`: P1, P2, and P3's `n`.
    dot: T,
    /// P2's second number: `|uv × ub|` (2D) or `|uv|²`.
    term: T,
    /// `|uv|²`: P3's `m`.
    squared_length: T,
}

impl<'a, V: GraphView, T: Integer> GeometricSearch<'a, V, T> {
    pub(crate) fn new(view: &'a V, beacon: u32) -> GeometricSearch<'a, V, T> {
        let dimension = view.dimension();
        GeometricSearch {
            view,
            beacon,
            planar: dimension == 2,
            u: beacon,
            ub: vec![T::zero(); dimension],
            uv: vec![T::zero(); dimension],
            steepest: None,
            tie: false,
            dot: T::zero(),
            term: T::zero(),
            squared_length: T::zero(),
        }
    }

    pub(crate) fn view(&self) -> &'a V {
        self.view
    }

    /// R1–R3 and P1–P3 at vertex `u`: the steepest neighbor, a tie, or none; then P3 toward the
    /// chosen neighbor. `find_steepest` is the index's walk: it considers every neighbor of `u`
    /// that can be the steepest (at least those).
    pub(crate) fn step(&mut self, u: u32, find_steepest: impl FnOnce(&mut Self)) -> Step {
        if u == self.beacon {
            return Step::AtBeacon;
        }
        self.u = u;
        direction(
            self.view.position(u),
            self.view.position(self.beacon),
            &mut self.ub,
        );
        self.steepest = None;
        self.tie = false;
        find_steepest(self);

        let Some(steepest) = self.steepest else {
            return Step::NoDescent;
        };
        if self.tie {
            return Step::Tie;
        }
        // P3 toward the chosen neighbor: n = ub·uv is P1's dot product, m = |uv|². P1 gave
        // n > 0, so P3 is Interior or ReachV, never ReachU.
        if p3(&self.dot, &self.squared_length) == P3Region::Interior {
            return Step::DeadPoint(steepest); // it stops inside the segment
        }
        Step::Moves(steepest) // it reaches the neighbor
    }

    /// Offers neighbor `v` of the current vertex: P1, then P2 against the steepest so far, with
    /// ties (R2). The order of the offers does not matter, and a neighbor may be offered more
    /// than once. Returns whether `v` is now the steepest so far.
    pub(crate) fn consider(&mut self, v: u32) -> bool {
        if self.steepest == Some(v) {
            return false; // comparing it with itself would look like a tie
        }
        direction(
            self.view.position(self.u),
            self.view.position(v),
            &mut self.uv,
        );
        let dot_v = dot(&self.uv, &self.ub);
        if !p1_from_dot(&dot_v) {
            return false; // moving toward v does not decrease the distance
        }

        let term = if self.planar {
            cross(&self.uv, &self.ub).abs()
        } else {
            dot(&self.uv, &self.uv)
        };
        if self.steepest.is_some() {
            let steeper = if self.planar {
                p2_tangent(&dot_v, &term, &self.dot, &self.term)
            } else {
                p2_cosine(&dot_v, &term, &self.dot, &self.term)
            };
            match steeper {
                Ordering::Less => return false, // less steep than the steepest so far
                Ordering::Equal => {
                    // A tie, unless a later, steeper neighbor clears it (P2 is a strict weak order).
                    self.tie = true;
                    return false;
                }
                Ordering::Greater => {}
            }
        }

        // v is the steepest so far.
        self.steepest = Some(v);
        self.tie = false;
        self.squared_length = if self.planar {
            dot(&self.uv, &self.uv)
        } else {
            term.clone()
        };
        self.dot = dot_v;
        self.term = term;
        true
    }

    /// `ub = b − u`, for the current step.
    pub(crate) fn ub(&self) -> &[T] {
        &self.ub
    }

    /// Whether a neighbor considered so far descends (passes P1), so that there is a steepest.
    pub(crate) fn has_steepest(&self) -> bool {
        self.steepest.is_some()
    }

    /// `uv·ub` for the steepest neighbor `v` so far; read it only when there is one.
    pub(crate) fn steepest_dot(&self) -> &T {
        &self.dot
    }

    /// `|uv|²` for the steepest neighbor `v` so far; read it only when there is one.
    pub(crate) fn steepest_squared_length(&self) -> &T {
        &self.squared_length
    }
}
