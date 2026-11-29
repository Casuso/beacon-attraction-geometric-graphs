//! The exact predicates P1–P3 (MODEL.md §5), and the decisions of the neighbor indexes
//! (MODEL.md §7): the 2D angular order, and the cone k-d tree's faces, face coordinates and
//! half-space test. Every decision of the model is one of them, written once for both integer
//! types; the vector arithmetic is in `vector_math`.
//!
//! Directions are named by their two points, start first (MODEL.md, Notation): an object at `p`
//! moves along `pq` (or `pr`), and `pb` points to the beacon. Each of P1, P2 and the half-space
//! test has two forms: one from the vectors, as MODEL.md states it, and one from the numbers a
//! search measures once per direction (`pq·pb`, and `|pq × pb|` or `|pq|²`), so that a step
//! computes each number once (MODEL.md §5, P2). The searches use the second; the first is for the
//! tests, which check it against the conformance cases and the second against it.

use std::cmp::Ordering;

use super::integer::Integer;
use super::vector_math::cross;
#[cfg(test)]
use super::vector_math::dot; // the forms from the vectors

/// Where the interior points of an edge from `u` to `v` go (MODEL.md §5, P3).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum P3Region {
    /// `n ≤ 0`: they reach `u`.
    ReachU,
    /// `0 < n < m`: they stop at the dead point inside the edge.
    Interior,
    /// `n ≥ m`: they reach `v`.
    ReachV,
}

/// A face of the cube centered at a vertex (MODEL.md §7, cone k-d tree): the directions whose
/// largest component in absolute value is on `axis`, with sign `sign`. In `d` dimensions there
/// are `2d` faces, numbered axis x positive, axis x negative, axis y positive, and so on.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) struct CubeFace {
    /// The axis of the largest component: 0 for x, 1 for y, 2 for z, …
    pub(crate) axis: usize,
    /// The sign of that component: 1 or −1.
    pub(crate) sign: i8,
}

impl CubeFace {
    /// The face's number, from 0 to `2d − 1`: `2i`, plus 1 on the negative side.
    pub(crate) fn number(self) -> usize {
        if self.sign < 0 {
            return 2 * self.axis + 1;
        }
        2 * self.axis
    }

    /// The face numbered `number`.
    pub(crate) fn from_number(number: usize) -> CubeFace {
        let sign = if number.is_multiple_of(2) { 1 } else { -1 };
        CubeFace {
            axis: number / 2,
            sign,
        }
    }
}

/// P1: moving along `pq` decreases the distance to the beacon, `pq·pb > 0`.
#[cfg(test)]
pub(crate) fn p1<T: Integer>(pq: &[T], pb: &[T]) -> bool {
    p1_from_dot(&dot(pq, pb))
}

/// P1 from the direction's number `pq·pb`.
pub(crate) fn p1_from_dot<T: Integer>(dot: &T) -> bool {
    dot.is_positive()
}

/// P2 from the vectors, in the form of the dimension: the tangent form in 2D, the cosine form
/// otherwise (MODEL.md §5). `Greater` if `pq` is strictly steeper toward the beacon, `Less` if
/// `pr` is, `Equal` on a tie. Both directions must pass P1.
#[cfg(test)]
pub(crate) fn p2<T: Integer>(pq: &[T], pr: &[T], pb: &[T]) -> Ordering {
    if pb.len() == 2 {
        return p2_tangent(
            &dot(pq, pb),
            &cross(pq, pb).abs(),
            &dot(pr, pb),
            &cross(pr, pb).abs(),
        );
    }
    p2_cosine(&dot(pq, pb), &dot(pq, pq), &dot(pr, pb), &dot(pr, pr))
}

/// P2, tangent form (2D only), from each direction's two numbers: `pq·pb > 0` and `|pq × pb|`,
/// then the same for `pr`. `Greater` if `pq` is strictly steeper, as `p2`.
pub(crate) fn p2_tangent<T: Integer>(dot_q: &T, cross_q: &T, dot_r: &T, cross_r: &T) -> Ordering {
    require_p1(dot_q, dot_r);

    // pq steeper ⇔ |pq × pb|·(pr·pb) < |pr × pb|·(pq·pb), so the comparison is reversed.
    let left = cross_q.mul(dot_r);
    let right = cross_r.mul(dot_q);
    right.cmp(&left)
}

/// P2, cosine form (any dimension), from each direction's two numbers: `pq·pb > 0` and `|pq|²`,
/// then the same for `pr`. `Greater` if `pq` is strictly steeper, as `p2`.
pub(crate) fn p2_cosine<T: Integer>(
    dot_q: &T,
    squared_length_q: &T,
    dot_r: &T,
    squared_length_r: &T,
) -> Ordering {
    require_p1(dot_q, dot_r);

    // pq steeper ⇔ (pq·pb)²·|pr|² > (pr·pb)²·|pq|²
    let left = dot_q.mul(dot_q).mul(squared_length_r);
    let right = dot_r.mul(dot_r).mul(squared_length_q);
    left.cmp(&right)
}

/// P3 from its two integers, for the edge from `u` to `v`: `n = ub·uv` and `m = |uv|² > 0`.
pub(crate) fn p3<T: Integer>(n: &T, m: &T) -> P3Region {
    assert!(m.is_positive(), "P3's m = |uv|² must be positive");
    if !n.is_positive() {
        return P3Region::ReachU;
    }
    if n >= m {
        return P3Region::ReachV;
    }
    P3Region::Interior
}

/// The angular order of two nonzero 2D directions, counterclockwise from the positive x axis
/// (MODEL.md §7): `Less` if `pq` comes first, `Greater` if `pr` does, `Equal` if they point the
/// same way.
pub(crate) fn angular_order<T: Integer>(pq: &[T], pr: &[T]) -> Ordering {
    let pq_upper = in_upper_half(pq);
    if pq_upper != in_upper_half(pr) {
        // The upper half comes first.
        if pq_upper {
            return Ordering::Less;
        }
        return Ordering::Greater;
    }

    // Same half: pq comes first when pr is counterclockwise from it, pq × pr > 0.
    T::zero().cmp(&cross(pq, pr))
}

/// The face of the cube that the nonzero direction `pq` points through (MODEL.md §7, cone k-d
/// tree): the axis of its largest component in absolute value, the lowest such axis on ties,
/// and that component's sign.
pub(crate) fn face<T: Integer>(pq: &[T]) -> CubeFace {
    let mut axis = 0;
    for i in 1..pq.len() {
        if pq[i].abs() > pq[axis].abs() {
            axis = i;
        }
    }
    let sign = if pq[axis].is_positive() { 1 } else { -1 };
    CubeFace { axis, sign }
}

/// The order of two directions of face `on` by their face coordinate on `axis` (MODEL.md §7,
/// cone k-d tree): `pqⱼ / (s·pqᵢ)` against `prⱼ / (s·prᵢ)`. `Less` if `pq`'s is smaller,
/// `Greater` if `pr`'s is, `Equal` if they are equal.
pub(crate) fn face_coordinate_order<T: Integer>(
    pq: &[T],
    pr: &[T],
    on: CubeFace,
    axis: usize,
) -> Ordering {
    // Both denominators are positive (s·pqᵢ = |pqᵢ| on the face), so cross-multiplying keeps
    // the order: pqⱼ·|prᵢ| against prⱼ·|pqᵢ|.
    let left = pq[axis].mul(&pr[on.axis].abs());
    let right = pr[axis].mul(&pq[on.axis].abs());
    left.cmp(&right)
}

/// The half-space test (MODEL.md §7, cone k-d tree): whether every direction `pr` with
/// `normal·pr ≥ 0` is strictly less steep than `pq`, which must pass P1.
#[cfg(test)]
pub(crate) fn half_space_less_steep<T: Integer>(normal: &[T], pq: &[T], pb: &[T]) -> bool {
    let pq_dot = dot(pq, pb);
    assert!(
        p1_from_dot(&pq_dot),
        "the half-space test compares with a direction that passes P1 (pq·pb > 0)"
    );
    let squared_length = dot(pq, pq);
    let sine_term = squared_length.mul(&dot(pb, pb)).sub(&pq_dot.mul(&pq_dot));
    half_space_less_steep_from_terms(
        &dot(normal, pb),
        &dot(normal, normal),
        &squared_length,
        &sine_term,
    )
}

/// The half-space test with `pq`'s part computed once: `sine_term` is `|pq|²·|pb|² − (pq·pb)²`,
/// for a `pq` that passes P1, given `normal·pb`, `|normal|²` and `|pq|²`. A search keeps it while
/// its steepest neighbor so far stays the same, since it depends only on that neighbor and the
/// beacon. Same answer as `half_space_less_steep`.
pub(crate) fn half_space_less_steep_from_terms<T: Integer>(
    normal_dot: &T,
    normal_squared_length: &T,
    squared_length: &T,
    sine_term: &T,
) -> bool {
    if !normal_dot.is_negative() {
        return false; // pb is in the half-space, or on its plane
    }

    // sin² of the angle from pb to the half-space against sin² of the angle from pb to pq, both
    // multiplied by |h|²·|pq|²·|pb|²: (h·pb)²·|pq|² > |h|²·(|pq|²·|pb|² − (pq·pb)²).
    let left = normal_dot.mul(normal_dot).mul(squared_length);
    let right = normal_squared_length.mul(sine_term);
    left > right
}

/// Angles in [0°, 180°): `y > 0`, or `y = 0` and `x > 0`.
fn in_upper_half<T: Integer>(direction: &[T]) -> bool {
    let (x, y) = (&direction[0], &direction[1]);
    y.is_positive() || (!y.is_negative() && x.is_positive())
}

fn require_p1<T: Integer>(dot_q: &T, dot_r: &T) {
    assert!(
        p1_from_dot(dot_q) && p1_from_dot(dot_r),
        "P2 is defined only for directions that pass P1 (pq·pb > 0)"
    );
}

#[cfg(test)]
mod tests;
