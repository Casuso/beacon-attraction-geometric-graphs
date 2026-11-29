//! A graph's fixed precision (MODEL.md §8.1, §8.2): coordinates in, scaled integers inside, and
//! exact numbers out. Every coordinate has at most `k` decimals and is stored as the integer
//! `X = value × 10^k`, with `|X| ≤ 2^126 − 1`; every decision is made on those integers.

use num_bigint::BigInt;

use super::coordinate::DecimalNumber;
use super::decimal::Decimal;
use super::rational::Rational;

/// The most decimals a graph may have, as in every implementation: the most a C# `decimal`
/// holds (MODEL.md §8.1).
pub(crate) const MAX_DECIMALS: u8 = 28;

/// The largest scaled coordinate, in absolute value: `2^126 − 1`, so that the difference of any
/// two coordinates fits `i128` (MODEL.md §8.2).
pub(crate) const LIMIT: i128 = (1 << 126) - 1;

/// Why a coordinate cannot be scaled (MODEL.md §8.1, §8.2).
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum ScaleError {
    /// It has more decimals than the graph's precision `k`.
    TooManyDecimals,
    /// Its scaled value exceeds [`LIMIT`] in absolute value.
    OverLimit,
}

/// The fixed number of decimals `k` of a graph, and the conversions it implies.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) struct Precision {
    decimals: u8,
}

impl Precision {
    /// The precision of `decimals` places, or `None` above [`MAX_DECIMALS`].
    pub(crate) fn new(decimals: u8) -> Option<Precision> {
        if decimals > MAX_DECIMALS {
            return None;
        }
        Some(Precision { decimals })
    }

    /// `k`, the number of decimals every coordinate may have.
    pub(crate) fn decimals(self) -> u8 {
        self.decimals
    }

    /// `value × 10^k`, exactly.
    pub(crate) fn scale(self, value: &DecimalNumber) -> Result<i128, ScaleError> {
        if value.digits.is_empty() {
            return Ok(0);
        }
        // value × 10^k = digits × 10^shift, and the digits end in a nonzero digit.
        let shift = value.exponent.saturating_add(i64::from(self.decimals));
        if shift < 0 {
            return Err(ScaleError::TooManyDecimals);
        }
        // LIMIT has 38 digits, so any longer value is over it.
        let length = i64::try_from(value.digits.len()).unwrap_or(i64::MAX);
        if length.saturating_add(shift) > 38 {
            return Err(ScaleError::OverLimit);
        }

        let digits = std::str::from_utf8(&value.digits).expect("decimal digits are ASCII");
        let magnitude: i128 = digits.parse().expect("at most 38 digits fit i128");
        let factor = 10_i128.pow(u32::try_from(shift).expect("the shift is at most 37"));
        let scaled = magnitude
            .checked_mul(factor)
            .filter(|&scaled| scaled <= LIMIT);
        let Some(scaled) = scaled else {
            return Err(ScaleError::OverLimit);
        };
        if value.negative {
            return Ok(-scaled);
        }
        Ok(scaled)
    }

    /// The stored coordinate `scaled` in original units, `scaled / 10^k`, exactly.
    pub(crate) fn to_decimal(self, scaled: i128) -> Decimal {
        Decimal::new(scaled, self.decimals)
    }

    /// The point coordinate `numerator / (denominator · 10^k)` in original units, exactly: how
    /// a dead point is reported (MODEL.md §5, P3).
    pub(crate) fn to_rational(self, numerator: BigInt, denominator: &BigInt) -> Rational {
        let unit = BigInt::from(10).pow(u32::from(self.decimals));
        Rational::new(numerator, denominator * unit)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn scale(text: &str, decimals: u8) -> Result<i128, ScaleError> {
        let number = DecimalNumber::parse(text).unwrap();
        Precision::new(decimals).unwrap().scale(&number)
    }

    #[test]
    fn coordinates_are_scaled_exactly() {
        assert_eq!(scale("2.25", 2), Ok(225));
        assert_eq!(scale("-2.25", 4), Ok(-22500));
        assert_eq!(scale("2.250", 2), Ok(225)); // trailing zeros are not decimals
        assert_eq!(scale("12e2", 0), Ok(1200));
        assert_eq!(scale("0", 28), Ok(0));
    }

    #[test]
    fn more_decimals_than_the_precision_are_rejected() {
        assert_eq!(scale("2.255", 2), Err(ScaleError::TooManyDecimals));
        assert_eq!(scale("1e-29", 28), Err(ScaleError::TooManyDecimals));
        assert_eq!(
            scale("0.30000000000000004", 4),
            Err(ScaleError::TooManyDecimals)
        );
    }

    #[test]
    fn the_limit_is_2_to_the_126_minus_1() {
        assert_eq!(scale(&LIMIT.to_string(), 0), Ok(LIMIT));
        assert_eq!(scale(&(-LIMIT).to_string(), 0), Ok(-LIMIT));
        assert_eq!(
            scale(&(LIMIT + 1).to_string(), 0),
            Err(ScaleError::OverLimit)
        );
        assert_eq!(scale("1e38", 0), Err(ScaleError::OverLimit));
        assert_eq!(scale("1", 28), Ok(10_i128.pow(28)));
        assert_eq!(scale("1e10", 28), Err(ScaleError::OverLimit));
        assert_eq!(
            scale("123456789012345678901234567890123456789012345", 0),
            Err(ScaleError::OverLimit)
        );
    }

    #[test]
    fn the_precision_is_at_most_28_decimals() {
        assert!(Precision::new(28).is_some());
        assert!(Precision::new(29).is_none());
    }

    #[test]
    fn stored_values_come_back_exactly() {
        let precision = Precision::new(2).unwrap();
        assert_eq!(precision.to_decimal(225).to_string(), "2.25");
        assert_eq!(precision.to_decimal(-10).to_string(), "-0.1");
        assert_eq!(
            precision
                .to_rational(BigInt::from(16), &BigInt::from(17))
                .to_string(),
            "4/425"
        );
    }
}
