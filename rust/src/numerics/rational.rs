//! The crate's exact rational number: what dead points come back as (MODEL.md §5, P3).

use std::fmt;
use std::str::FromStr;

use num_bigint::BigInt;
use num_rational::BigRational;
use num_traits::ToPrimitive;

/// An exact rational number, kept in lowest terms with a positive denominator: a dead point's
/// coordinate (MODEL.md §5, P3), as Python's `Fraction` and the conformance suite (`"16/17"`).
/// C# rounds it to a `decimal`; Rust has no decimal to round to, and the exact value can need
/// integers larger than `i128`.
///
/// ```
/// use beacon_attraction::Rational;
///
/// let x = Rational::new(32, 34);
/// assert_eq!(x.to_string(), "16/17");
/// assert_eq!(Rational::new(6, 2).to_string(), "3");
/// assert!((x.to_f64() - 0.941_176_470_588_235_3).abs() < 1e-15);
/// assert_eq!("16/17".parse::<Rational>(), Ok(x));
/// ```
#[derive(Clone, PartialEq, Eq, PartialOrd, Ord, Hash)]
pub struct Rational(BigRational);

impl Rational {
    /// The number `numerator / denominator`, in lowest terms.
    ///
    /// # Panics
    ///
    /// If `denominator` is zero.
    pub fn new(numerator: impl Into<BigInt>, denominator: impl Into<BigInt>) -> Rational {
        let (numerator, denominator) = (numerator.into(), denominator.into());
        assert!(
            denominator != BigInt::from(0),
            "a rational number's denominator is not zero"
        );
        Rational(BigRational::new(numerator, denominator))
    }

    /// The numerator, in lowest terms: 16 for 16/17, −1 for −1/2.
    pub fn numerator(&self) -> &BigInt {
        self.0.numer()
    }

    /// The denominator, in lowest terms and positive: 17 for 16/17, 1 for 3.
    pub fn denominator(&self) -> &BigInt {
        self.0.denom()
    }

    /// The nearest `f64`, or the nearest infinity if the number is beyond `f64`'s range.
    pub fn to_f64(&self) -> f64 {
        self.0.to_f64().expect("a big rational converts to a float")
    }
}

/// `n/d` in lowest terms, or `n` when the denominator is 1: `16/17`, `-1/2`, `3`.
impl fmt::Display for Rational {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        if self.denominator() == &BigInt::from(1) {
            return write!(formatter, "{}", self.numerator());
        }
        write!(formatter, "{}/{}", self.numerator(), self.denominator())
    }
}

impl fmt::Debug for Rational {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(formatter, "Rational({self})")
    }
}

/// Reads `n/d` or `n`, as [`Display`](fmt::Display) writes them.
impl FromStr for Rational {
    type Err = ParseRationalError;

    fn from_str(text: &str) -> Result<Rational, ParseRationalError> {
        let (numerator, denominator) = text.trim().split_once('/').unwrap_or((text.trim(), "1"));
        let numerator: BigInt = numerator.parse().map_err(|_| ParseRationalError)?;
        let denominator: BigInt = denominator.parse().map_err(|_| ParseRationalError)?;
        if denominator == BigInt::from(0) {
            return Err(ParseRationalError);
        }
        Ok(Rational::new(numerator, denominator))
    }
}

/// Text that is not `n/d` or `n` with integers, or has a zero denominator.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct ParseRationalError;

impl fmt::Display for ParseRationalError {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter.write_str("not a rational number n/d")
    }
}

impl std::error::Error for ParseRationalError {}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn it_is_kept_in_lowest_terms() {
        let x = Rational::new(-4, -8);
        assert_eq!(
            (x.numerator(), x.denominator()),
            (&BigInt::from(1), &BigInt::from(2))
        );
        assert_eq!(Rational::new(2, -4).to_string(), "-1/2");
        assert_eq!(Rational::new(0, 5).to_string(), "0");
    }

    #[test]
    fn it_orders_by_value() {
        assert!(Rational::new(1, 3) < Rational::new(1, 2));
        assert!(Rational::new(-1, 2) < Rational::new(0, 1));
    }

    #[test]
    fn text_round_trips() {
        for text in ["16/17", "-1/2", "3", "0"] {
            assert_eq!(text.parse::<Rational>().unwrap().to_string(), text);
        }
        assert_eq!("1/0".parse::<Rational>(), Err(ParseRationalError));
        assert_eq!("a/b".parse::<Rational>(), Err(ParseRationalError));
    }

    #[test]
    #[should_panic(expected = "denominator is not zero")]
    fn a_zero_denominator_panics() {
        Rational::new(1, 0);
    }
}
