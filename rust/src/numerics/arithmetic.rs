//! Which integer type a query computes with, from the size of the graph's coordinate differences
//! (MODEL.md §8.2).

/// The integer type a query computes with (MODEL.md §8.2).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum ArithmeticPath {
    /// Every predicate of the query fits `i128` (checked arithmetic).
    I128,
    /// Some predicate may exceed `i128`: compute with a big integer.
    BigInt,
}

/// Runs `$body` with the type `$T` the integer type of `$view`'s queries (MODEL.md §8.2):
/// `i128`, or the big integer. Each query is then written once, generic over the type, and
/// compiled for both.
macro_rules! in_query_arithmetic {
    ($view:expr, $T:ident => $body:expr) => {
        match $view.query_arithmetic() {
            $crate::numerics::arithmetic::ArithmeticPath::I128 => {
                type $T = i128;
                $body
            }
            $crate::numerics::arithmetic::ArithmeticPath::BigInt => {
                type $T = ::num_bigint::BigInt;
                $body
            }
        }
    };
}
pub(crate) use in_query_arithmetic;

/// The bit length of a non-negative value: the smallest `b` with `value < 2^b`.
pub(crate) fn bit_length(value: i128) -> u32 {
    assert!(
        value >= 0,
        "the bit length is of a non-negative value, not {value}"
    );
    128 - value.leading_zeros()
}

/// The arithmetic of a query on a graph whose coordinate differences are all below `2^bits`
/// in absolute value. The reference mode, for tests, always computes with the big integer.
pub(crate) fn choose(bits: u32, dimension: usize, reference: bool) -> ArithmeticPath {
    assert!(dimension >= 1, "a graph has at least one dimension");
    if reference {
        return ArithmeticPath::BigInt;
    }

    // 2D uses the P2 tangent form: |pq × pb|·(pr·pb) < 2^(2·bits + 1) · 2^(2·bits + 1), which is
    // 2^(4·bits + 2). P1, P3 and the angular order need less: |pq·pb|, |pq × pr| < 2^(2·bits + 1).
    if dimension == 2 {
        return path_for_bound(4 * u64::from(bits) + 2 <= 127);
    }

    // The other dimensions use the P2 cosine form: (pq·pb)²·|pr|² < d³ · 2^(6·bits).
    path_for_bound(fits_below_2_127(dimension, 3, 6 * u64::from(bits)))
}

/// The arithmetic of products of two coordinate differences, summed over the axes: dot products
/// and 2×2 minors (validation, MODEL.md §2 M2). They stay below `d · 2^(2·bits)` in absolute
/// value.
pub(crate) fn choose_degree_two(bits: u32, dimension: usize) -> ArithmeticPath {
    assert!(dimension >= 1, "a graph has at least one dimension");
    path_for_bound(fits_below_2_127(dimension.max(2), 1, 2 * u64::from(bits)))
}

fn path_for_bound(fits: bool) -> ArithmeticPath {
    if fits {
        return ArithmeticPath::I128;
    }
    ArithmeticPath::BigInt
}

/// Whether `factor^power · 2^shift ≤ 2^127`: the bound under which every intermediate value
/// is at most `i128::MAX`, since the values stay strictly below the bound.
fn fits_below_2_127(factor: usize, power: u32, shift: u64) -> bool {
    if shift > 127 {
        return false;
    }
    let Some(product) = (factor as u128).checked_pow(power) else {
        return false;
    };
    product <= 1_u128 << (127 - shift)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn bit_length_is_the_number_of_binary_digits() {
        assert_eq!(bit_length(0), 0);
        assert_eq!(bit_length(1), 1);
        assert_eq!(bit_length(255), 8);
        assert_eq!(bit_length(256), 9);
        assert_eq!(bit_length(i128::MAX), 127);
    }

    #[test]
    fn two_dimensions_use_i128_up_to_31_bits() {
        assert_eq!(choose(31, 2, false), ArithmeticPath::I128);
        assert_eq!(choose(32, 2, false), ArithmeticPath::BigInt);
    }

    #[test]
    fn three_dimensions_use_i128_up_to_20_bits() {
        // d³ · 2^(6·bits) = 27 · 2^120 ≤ 2^127 at 20 bits; 27 · 2^126 is not, at 21.
        assert_eq!(choose(20, 3, false), ArithmeticPath::I128);
        assert_eq!(choose(21, 3, false), ArithmeticPath::BigInt);
    }

    #[test]
    fn one_dimension_uses_the_cosine_bound() {
        assert_eq!(choose(21, 1, false), ArithmeticPath::I128);
        assert_eq!(choose(22, 1, false), ArithmeticPath::BigInt);
    }

    #[test]
    fn the_reference_mode_always_uses_the_big_integer() {
        assert_eq!(choose(0, 2, true), ArithmeticPath::BigInt);
    }

    #[test]
    fn degree_two_products_use_i128_up_to_63_bits_in_2d() {
        // The values stay below the bound: 2 · 2^126 = 2^127 at 63 bits, 2 · 2^128 at 64.
        assert_eq!(choose_degree_two(63, 2), ArithmeticPath::I128);
        assert_eq!(choose_degree_two(64, 2), ArithmeticPath::BigInt);
        // 8 · 2^124 = 2^127 still fits in 8 dimensions; 9 · 2^124 does not.
        assert_eq!(choose_degree_two(62, 8), ArithmeticPath::I128);
        assert_eq!(choose_degree_two(62, 9), ArithmeticPath::BigInt);
    }
}
