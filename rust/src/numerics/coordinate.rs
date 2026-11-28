//! What a caller may give as a coordinate (docs/RUST-API.md, "Numbers"; MODEL.md §8.3): the
//! integers, decimal text, floats and the crate's [`Decimal`]. Each is read as an exact decimal
//! number first, and then scaled to the graph's precision (`Precision::scale`).

use super::decimal::Decimal;

/// A value that can be a coordinate: any integer type, decimal text (`&str` or `String`, such
/// as `"2.25"` or `"-1e-3"`), `f64` and `f32`, and [`Decimal`]. References to them work too.
///
/// A float is read as its shortest round-trip text, as Python reads `Decimal(repr(x))`: `0.1` is
/// the number as written, not its binary expansion, and a computed `0.30000000000000004` has 17
/// decimals, more than any graph allows. NaN, infinity and text that is not a number are
/// rejected. The trait is sealed: the crate decides which types are coordinates.
///
/// ```
/// use beacon_attraction::Decimal;
/// # fn take<C: beacon_attraction::Coordinate>(_: C) {}
/// take(4);
/// take("2.25");
/// take(0.1);
/// take("0.5".parse::<Decimal>().unwrap());
/// ```
pub trait Coordinate: sealed::Sealed {}

/// A coordinate as an exact decimal number: `±digits × 10^exponent`, normalized so that its
/// digits have no leading or trailing zeros. Zero has no digits.
#[derive(Clone, Debug, PartialEq, Eq)]
pub struct DecimalNumber {
    pub(crate) negative: bool,
    /// The decimal digits, most significant first: `b'0'` to `b'9'`.
    pub(crate) digits: Vec<u8>,
    pub(crate) exponent: i64,
}

impl DecimalNumber {
    /// The number `±digits × 10^exponent`, normalized.
    fn new(negative: bool, mut digits: Vec<u8>, mut exponent: i64) -> DecimalNumber {
        let leading = digits.iter().take_while(|&&digit| digit == b'0').count();
        digits.drain(..leading);
        while digits.last() == Some(&b'0') {
            digits.pop();
            exponent = exponent.saturating_add(1);
        }
        if digits.is_empty() {
            return DecimalNumber {
                negative: false,
                digits,
                exponent: 0,
            };
        }
        DecimalNumber {
            negative,
            digits,
            exponent,
        }
    }

    /// Reads decimal text: an optional sign, digits with an optional decimal point, and an
    /// optional exponent (`2.25`, `-0.5`, `1e-3`, `+7E2`), around optional whitespace. `None` for
    /// anything else, such as `"abc"`, `"1_000"`, `"inf"` or `"NaN"`.
    pub(crate) fn parse(text: &str) -> Option<DecimalNumber> {
        let text = text.trim();
        let (negative, unsigned) = match text.as_bytes().first() {
            Some(b'-') => (true, &text[1..]),
            Some(b'+') => (false, &text[1..]),
            _ => (false, text),
        };
        let (mantissa, exponent) = match unsigned.find(['e', 'E']) {
            Some(at) => (&unsigned[..at], parse_exponent(&unsigned[at + 1..])?),
            None => (unsigned, 0),
        };
        let (whole, fraction) = mantissa.split_once('.').unwrap_or((mantissa, ""));
        let all_digits = |part: &str| part.bytes().all(|byte| byte.is_ascii_digit());
        if whole.is_empty() && fraction.is_empty() || !all_digits(whole) || !all_digits(fraction) {
            return None;
        }

        let digits = [whole.as_bytes(), fraction.as_bytes()].concat();
        let fraction_length = i64::try_from(fraction.len()).unwrap_or(i64::MAX);
        Some(DecimalNumber::new(
            negative,
            digits,
            exponent.saturating_sub(fraction_length),
        ))
    }

    /// An integer, exactly.
    fn from_integer(negative: bool, magnitude: u128) -> DecimalNumber {
        DecimalNumber::new(negative, magnitude.to_string().into_bytes(), 0)
    }
}

/// An exponent's digits, with an optional sign. Exponents too large for `i64` saturate: they
/// are rejected later as too large or as too many decimals, as the number they belong to.
fn parse_exponent(text: &str) -> Option<i64> {
    let (negative, digits) = match text.as_bytes().first() {
        Some(b'-') => (true, &text[1..]),
        Some(b'+') => (false, &text[1..]),
        _ => (false, text),
    };
    if digits.is_empty() || !digits.bytes().all(|byte| byte.is_ascii_digit()) {
        return None;
    }
    let magnitude = digits.parse::<i64>().unwrap_or(i64::MAX);
    if negative {
        return Some(-magnitude);
    }
    Some(magnitude)
}

pub(crate) mod sealed {
    use super::DecimalNumber;

    /// The conversion behind [`Coordinate`](super::Coordinate), out of reach of other crates.
    pub trait Sealed {
        /// The value as an exact decimal number, or `None` if it is not a finite number.
        fn to_decimal_number(&self) -> Option<DecimalNumber>;
    }
}

macro_rules! integer_coordinates {
    ($($integer:ty),*) => {$(
        impl Coordinate for $integer {}

        impl sealed::Sealed for $integer {
            fn to_decimal_number(&self) -> Option<DecimalNumber> {
                Some(DecimalNumber::from_integer(*self < 0, self.unsigned_abs() as u128))
            }
        }
    )*};
}

macro_rules! unsigned_coordinates {
    ($($integer:ty),*) => {$(
        impl Coordinate for $integer {}

        impl sealed::Sealed for $integer {
            fn to_decimal_number(&self) -> Option<DecimalNumber> {
                Some(DecimalNumber::from_integer(false, *self as u128))
            }
        }
    )*};
}

integer_coordinates!(i8, i16, i32, i64, i128, isize);
unsigned_coordinates!(u8, u16, u32, u64, u128, usize);

macro_rules! float_coordinates {
    ($($float:ty),*) => {$(
        impl Coordinate for $float {}

        impl sealed::Sealed for $float {
            fn to_decimal_number(&self) -> Option<DecimalNumber> {
                if !self.is_finite() {
                    return None;
                }
                // `{:e}` writes the shortest digits that read back as the same float, with an
                // exponent: 0.1 is "1e-1", 2.25 is "2.25e0".
                DecimalNumber::parse(&format!("{self:e}"))
            }
        }
    )*};
}

float_coordinates!(f32, f64);

impl Coordinate for str {}

impl sealed::Sealed for str {
    fn to_decimal_number(&self) -> Option<DecimalNumber> {
        DecimalNumber::parse(self)
    }
}

impl Coordinate for String {}

impl sealed::Sealed for String {
    fn to_decimal_number(&self) -> Option<DecimalNumber> {
        DecimalNumber::parse(self)
    }
}

impl Coordinate for Decimal {}

impl sealed::Sealed for Decimal {
    fn to_decimal_number(&self) -> Option<DecimalNumber> {
        let digits = self.mantissa().unsigned_abs().to_string().into_bytes();
        Some(DecimalNumber::new(
            self.mantissa() < 0,
            digits,
            -i64::from(self.scale()),
        ))
    }
}

impl<C: Coordinate + ?Sized> Coordinate for &C {}

impl<C: Coordinate + ?Sized> sealed::Sealed for &C {
    fn to_decimal_number(&self) -> Option<DecimalNumber> {
        (**self).to_decimal_number()
    }
}

#[cfg(test)]
mod tests {
    use super::sealed::Sealed;
    use super::*;

    fn number(negative: bool, digits: &str, exponent: i64) -> Option<DecimalNumber> {
        Some(DecimalNumber {
            negative,
            digits: digits.as_bytes().to_vec(),
            exponent,
        })
    }

    #[test]
    fn text_is_read_exactly() {
        assert_eq!(DecimalNumber::parse("2.25"), number(false, "225", -2));
        assert_eq!(DecimalNumber::parse(" -0.50 "), number(true, "5", -1));
        assert_eq!(DecimalNumber::parse("1e-3"), number(false, "1", -3));
        assert_eq!(DecimalNumber::parse("+7E2"), number(false, "7", 2));
        assert_eq!(DecimalNumber::parse("1200"), number(false, "12", 2));
        assert_eq!(DecimalNumber::parse(".5"), number(false, "5", -1));
        assert_eq!(DecimalNumber::parse("5."), number(false, "5", 0));
        assert_eq!(DecimalNumber::parse("-0.000"), number(false, "", 0));
    }

    #[test]
    fn text_that_is_not_a_number_is_rejected() {
        for text in [
            "", " ", "abc", "1_000", "1.2.3", "--1", "1e", "1e+", ".", "inf", "NaN", "0x10",
        ] {
            assert_eq!(DecimalNumber::parse(text), None, "{text:?}");
        }
    }

    #[test]
    fn integers_are_exact() {
        assert_eq!(4.to_decimal_number(), number(false, "4", 0));
        assert_eq!((-300_i64).to_decimal_number(), number(true, "3", 2));
        assert_eq!(
            i128::MIN.to_decimal_number().map(|n| n.digits.len()),
            Some(39)
        );
        assert_eq!(0_u8.to_decimal_number(), number(false, "", 0));
    }

    #[test]
    fn floats_are_read_as_their_shortest_text() {
        assert_eq!(0.1_f64.to_decimal_number(), number(false, "1", -1));
        assert_eq!(2.25_f32.to_decimal_number(), number(false, "225", -2));
        assert_eq!(
            (0.1_f64 + 0.2).to_decimal_number(),
            number(false, "30000000000000004", -17)
        );
        assert_eq!((-0.0_f64).to_decimal_number(), number(false, "", 0));
        assert_eq!(f64::NAN.to_decimal_number(), None);
        assert_eq!(f64::INFINITY.to_decimal_number(), None);
    }

    #[test]
    fn decimals_and_references_convert_too() {
        let half: Decimal = "-0.5".parse().unwrap();
        assert_eq!(half.to_decimal_number(), number(true, "5", -1));
        assert_eq!((&"2.25").to_decimal_number(), number(false, "225", -2));
        assert_eq!(String::from("3").to_decimal_number(), number(false, "3", 0));
    }
}
