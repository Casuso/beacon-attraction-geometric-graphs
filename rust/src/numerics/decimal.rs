//! The crate's exact decimal number: what vertex coordinates come back as (MODEL.md §8.1).

use std::cmp::Ordering;
use std::fmt;
use std::str::FromStr;

use num_bigint::BigInt;

use super::coordinate::DecimalNumber;

/// An exact decimal number, `mantissa × 10^-scale`: how a vertex coordinate comes back, in its
/// original units, as C#'s `decimal` and Python's `Decimal` do. It is also a coordinate the
/// graphs accept.
///
/// A `Decimal` is kept without trailing zeros, so `2.50` and `2.5` are the same value, equal,
/// and print the same.
///
/// ```
/// use beacon_attraction::Decimal;
///
/// let x: Decimal = "2.250".parse().unwrap();
/// assert_eq!(x.to_string(), "2.25");
/// assert_eq!((x.mantissa(), x.scale()), (225, 2));
/// assert_eq!(x, Decimal::new(225, 2));
/// assert_eq!(x.to_f64(), 2.25);
/// ```
#[derive(Clone, Copy, PartialEq, Eq, Hash)]
pub struct Decimal {
    mantissa: i128,
    scale: u8,
}

impl Decimal {
    /// The most decimal places a `Decimal` holds: `10^38` is the largest power of 10 below
    /// `i128::MAX`.
    pub const MAX_SCALE: u8 = 38;

    /// The number `mantissa × 10^-scale`.
    ///
    /// # Panics
    ///
    /// If `scale` is above [`MAX_SCALE`](Decimal::MAX_SCALE).
    pub fn new(mantissa: i128, scale: u8) -> Decimal {
        assert!(
            scale <= Decimal::MAX_SCALE,
            "a Decimal has at most {} decimals, not {scale}",
            Decimal::MAX_SCALE
        );
        let (mut mantissa, mut scale) = (mantissa, scale);
        while scale > 0 && mantissa % 10 == 0 {
            mantissa /= 10;
            scale -= 1;
        }
        Decimal { mantissa, scale }
    }

    /// The integer whose digits the number has: 225 for 2.25.
    pub fn mantissa(&self) -> i128 {
        self.mantissa
    }

    /// The number of decimal places: 2 for 2.25.
    pub fn scale(&self) -> u8 {
        self.scale
    }

    /// The nearest `f64`, as Rust reads the number's text.
    pub fn to_f64(&self) -> f64 {
        let text = format!("{}e-{}", self.mantissa, self.scale);
        text.parse()
            .expect("a decimal number in exponent form is a float")
    }

    /// The value as a fraction of big integers, for comparisons across scales.
    fn to_fraction(self) -> (BigInt, BigInt) {
        (
            BigInt::from(self.mantissa),
            BigInt::from(10).pow(u32::from(self.scale)),
        )
    }
}

impl Ord for Decimal {
    fn cmp(&self, other: &Decimal) -> Ordering {
        if self.scale == other.scale {
            return self.mantissa.cmp(&other.mantissa);
        }
        let (a, b) = self.to_fraction();
        let (c, d) = other.to_fraction();
        (a * d).cmp(&(c * b))
    }
}

impl PartialOrd for Decimal {
    fn partial_cmp(&self, other: &Decimal) -> Option<Ordering> {
        Some(self.cmp(other))
    }
}

/// The exact number: `2.25`, `-0.5`, `3`.
impl fmt::Display for Decimal {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        let sign = if self.mantissa < 0 { "-" } else { "" };
        let digits = self.mantissa.unsigned_abs().to_string();
        let scale = usize::from(self.scale);
        if scale == 0 {
            return write!(formatter, "{sign}{digits}");
        }
        let padded = format!("{digits:0>width$}", width = scale + 1);
        let (whole, fraction) = padded.split_at(padded.len() - scale);
        write!(formatter, "{sign}{whole}.{fraction}")
    }
}

impl fmt::Debug for Decimal {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        write!(formatter, "Decimal({self})")
    }
}

/// Reads decimal text, as [`Coordinate`](crate::Coordinate) does: `"2.25"`, `"-0.5"`,
/// `"1e-3"`.
impl FromStr for Decimal {
    type Err = ParseDecimalError;

    fn from_str(text: &str) -> Result<Decimal, ParseDecimalError> {
        let number = DecimalNumber::parse(text).ok_or(ParseDecimalError)?;
        if number.digits.is_empty() {
            return Ok(Decimal::new(0, 0));
        }
        let digits = std::str::from_utf8(&number.digits).expect("decimal digits are ASCII");
        let magnitude: i128 = digits.parse().map_err(|_| ParseDecimalError)?;
        let mantissa = if number.negative {
            -magnitude
        } else {
            magnitude
        };

        if number.exponent < 0 {
            // A fraction: its decimals are the scale.
            let scale = u8::try_from(-number.exponent).map_err(|_| ParseDecimalError)?;
            if scale > Decimal::MAX_SCALE {
                return Err(ParseDecimalError);
            }
            return Ok(Decimal::new(mantissa, scale));
        }

        // An integer: the exponent's zeros join the mantissa.
        let exponent = u32::try_from(number.exponent).map_err(|_| ParseDecimalError)?;
        let factor = 10_i128.checked_pow(exponent).ok_or(ParseDecimalError)?;
        let mantissa = mantissa.checked_mul(factor).ok_or(ParseDecimalError)?;
        Ok(Decimal::new(mantissa, 0))
    }
}

/// Text that is not a decimal number, or one too large for a [`Decimal`] (39 digits or more).
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct ParseDecimalError;

impl fmt::Display for ParseDecimalError {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        formatter.write_str("not a decimal number that fits a Decimal")
    }
}

impl std::error::Error for ParseDecimalError {}

#[cfg(test)]
mod tests {
    use super::*;

    fn decimal(text: &str) -> Decimal {
        text.parse().unwrap()
    }

    #[test]
    fn trailing_zeros_are_dropped() {
        assert_eq!(Decimal::new(2500, 3), Decimal::new(25, 1));
        assert_eq!(Decimal::new(0, 5), Decimal::new(0, 0));
        assert_eq!(decimal("2.250").scale(), 2);
    }

    #[test]
    fn it_prints_the_exact_number() {
        assert_eq!(Decimal::new(225, 2).to_string(), "2.25");
        assert_eq!(Decimal::new(-5, 1).to_string(), "-0.5");
        assert_eq!(Decimal::new(5, 3).to_string(), "0.005");
        assert_eq!(Decimal::new(-3, 0).to_string(), "-3");
        assert_eq!(Decimal::new(0, 0).to_string(), "0");
        assert_eq!(format!("{:?}", Decimal::new(1, 1)), "Decimal(0.1)");
    }

    #[test]
    fn text_round_trips() {
        for text in [
            "2.25",
            "-0.5",
            "0.005",
            "-3",
            "0",
            "170141183460469231731687303715884105727",
        ] {
            assert_eq!(decimal(text).to_string(), text);
        }
        assert_eq!(decimal("1e-3"), Decimal::new(1, 3));
        assert_eq!(decimal("12e2"), Decimal::new(1200, 0));
    }

    #[test]
    fn text_that_does_not_fit_is_rejected() {
        assert_eq!("abc".parse::<Decimal>(), Err(ParseDecimalError));
        assert_eq!("1e39".parse::<Decimal>(), Err(ParseDecimalError));
        assert_eq!("1e-39".parse::<Decimal>(), Err(ParseDecimalError));
        assert_eq!(
            "170141183460469231731687303715884105728".parse::<Decimal>(),
            Err(ParseDecimalError)
        );
    }

    #[test]
    fn values_order_across_scales() {
        assert!(decimal("2.25") < decimal("2.3"));
        assert!(decimal("-0.5") < decimal("0"));
        assert!(decimal("10") > decimal("9.999"));
        assert_eq!(decimal("1.50").cmp(&decimal("1.5")), Ordering::Equal);
    }

    #[test]
    fn floats_are_the_nearest() {
        assert_eq!(decimal("0.1").to_f64(), 0.1);
        assert_eq!(decimal("-2.25").to_f64(), -2.25);
    }
}
