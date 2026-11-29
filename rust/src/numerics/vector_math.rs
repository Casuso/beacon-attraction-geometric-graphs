//! Arithmetic on vectors, written once for both integer types: numbers and vectors with no
//! geometric meaning of their own. The decisions of the spec are in `predicates`.

use super::integer::Integer;

/// The dot product of two vectors.
pub(crate) fn dot<T: Integer>(left: &[T], right: &[T]) -> T {
    left.iter()
        .zip(right)
        .fold(T::zero(), |sum, (a, b)| sum.add(&a.mul(b)))
}

/// The 2D cross product `left × right`: positive when `right` is counterclockwise from `left`.
pub(crate) fn cross<T: Integer>(left: &[T], right: &[T]) -> T {
    left[0].mul(&right[1]).sub(&left[1].mul(&right[0]))
}

/// Writes the direction from `start` to `end`, `end − start` (MODEL.md, Notation: `uv = v − u`),
/// into `into`. Stored coordinates are at most `2^126 − 1` in absolute value, so the difference
/// fits `i128` (MODEL.md §8.2) and is converted once.
pub(crate) fn direction<T: Integer>(start: &[i128], end: &[i128], into: &mut [T]) {
    for ((component, &from), &to) in into.iter_mut().zip(start).zip(end) {
        *component = T::from_i128(Integer::sub(&to, &from));
    }
}

#[cfg(test)]
mod tests {
    use num_bigint::BigInt;

    use super::*;

    #[test]
    fn dot_sums_the_products() {
        assert_eq!(dot(&[3_i128, 0], &[4, 3]), 12);
        assert_eq!(dot(&[1_i128, 2, 2], &[2, -1, 0]), 0);
    }

    #[test]
    fn cross_is_positive_counterclockwise() {
        assert_eq!(cross(&[1_i128, 0], &[0, 1]), 1);
        assert_eq!(cross(&[0_i128, 1], &[1, 0]), -1);
    }

    #[test]
    fn direction_is_end_minus_start() {
        let mut uv = [BigInt::from(0), BigInt::from(0)];
        direction(&[1, 5], &[4, 1], &mut uv);
        assert_eq!(uv, [BigInt::from(3), BigInt::from(-4)]);
    }
}
