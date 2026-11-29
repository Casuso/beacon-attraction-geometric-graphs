//! The integer types a query computes with (MODEL.md §8.2): `i128` with every operation checked,
//! or [`BigInt`] when the graph's coordinates could make `i128` overflow.

use std::fmt::Debug;

use num_bigint::BigInt;
use num_traits::{Signed, Zero};

/// An integer type the predicates compute with, so that they are written once (C#'s
/// `IBinaryInteger<T>`). A query chooses the type from the size of the graph's coordinates
/// (`arithmetic::choose`).
///
/// Every `i128` operation is checked: an overflow panics instead of wrapping. The bounds of
/// MODEL.md §8.2 choose [`BigInt`] wherever an overflow could happen, so a panic here is a bug.
/// Cargo's `overflow-checks` setting cannot be relied on for this: it belongs to whoever builds
/// the program.
pub(crate) trait Integer: Clone + Ord + Debug {
    /// A stored coordinate or a coordinate difference, which always fits `i128`.
    fn from_i128(value: i128) -> Self;

    fn zero() -> Self;

    fn add(&self, other: &Self) -> Self;

    fn sub(&self, other: &Self) -> Self;

    fn mul(&self, other: &Self) -> Self;

    fn abs(&self) -> Self;

    fn neg(&self) -> Self;

    /// Whether the value is greater than zero.
    fn is_positive(&self) -> bool;

    /// Whether the value is less than zero.
    fn is_negative(&self) -> bool;

    /// Tests only: the value as a [`BigInt`], to compare the two types' results.
    #[cfg(test)]
    fn to_big(&self) -> BigInt;
}

impl Integer for i128 {
    fn from_i128(value: i128) -> Self {
        value
    }

    fn zero() -> Self {
        0
    }

    fn add(&self, other: &Self) -> Self {
        self.checked_add(*other).unwrap_or_else(|| overflow())
    }

    fn sub(&self, other: &Self) -> Self {
        self.checked_sub(*other).unwrap_or_else(|| overflow())
    }

    fn mul(&self, other: &Self) -> Self {
        self.checked_mul(*other).unwrap_or_else(|| overflow())
    }

    fn abs(&self) -> Self {
        self.checked_abs().unwrap_or_else(|| overflow())
    }

    fn neg(&self) -> Self {
        self.checked_neg().unwrap_or_else(|| overflow())
    }

    fn is_positive(&self) -> bool {
        *self > 0
    }

    fn is_negative(&self) -> bool {
        *self < 0
    }

    #[cfg(test)]
    fn to_big(&self) -> BigInt {
        BigInt::from(*self)
    }
}

impl Integer for BigInt {
    fn from_i128(value: i128) -> Self {
        BigInt::from(value)
    }

    fn zero() -> Self {
        Zero::zero()
    }

    fn add(&self, other: &Self) -> Self {
        self + other
    }

    fn sub(&self, other: &Self) -> Self {
        self - other
    }

    fn mul(&self, other: &Self) -> Self {
        self * other
    }

    fn abs(&self) -> Self {
        Signed::abs(self)
    }

    fn neg(&self) -> Self {
        -self
    }

    fn is_positive(&self) -> bool {
        Signed::is_positive(self)
    }

    fn is_negative(&self) -> bool {
        Signed::is_negative(self)
    }

    #[cfg(test)]
    fn to_big(&self) -> BigInt {
        self.clone()
    }
}

#[cold]
fn overflow() -> ! {
    panic!("i128 overflow: the bounds of MODEL.md §8.2 should have chosen the big integer")
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    #[should_panic(expected = "i128 overflow")]
    fn an_i128_addition_that_overflows_panics() {
        Integer::add(&i128::MAX, &1);
    }

    #[test]
    #[should_panic(expected = "i128 overflow")]
    fn an_i128_product_that_overflows_panics() {
        Integer::mul(&i128::MAX, &2);
    }

    #[test]
    #[should_panic(expected = "i128 overflow")]
    fn the_absolute_value_of_the_smallest_i128_panics() {
        Integer::abs(&i128::MIN);
    }

    #[test]
    fn both_types_compute_the_same() {
        let (a, b) = (-7_i128, 3_i128);
        let (big_a, big_b) = (BigInt::from(a), BigInt::from(b));
        assert_eq!(Integer::add(&a, &b).to_big(), Integer::add(&big_a, &big_b));
        assert_eq!(Integer::sub(&a, &b).to_big(), Integer::sub(&big_a, &big_b));
        assert_eq!(Integer::mul(&a, &b).to_big(), Integer::mul(&big_a, &big_b));
        assert_eq!(Integer::abs(&a).to_big(), Integer::abs(&big_a));
        assert!(Integer::is_negative(&big_a) && Integer::is_positive(&big_b));
    }
}
