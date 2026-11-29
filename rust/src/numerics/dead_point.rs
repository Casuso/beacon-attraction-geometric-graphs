//! Where an object stops inside an edge (MODEL.md §5, P3; C#'s `DeadPoint`).

use num_bigint::BigInt;

use super::precision::Precision;
use super::rational::Rational;
use super::vector_math::{direction, dot};

/// The dead point on the edge from `u` toward `v`, with the beacon at `b` (scaled coordinates):
/// the foot of the perpendicular from the beacon, `f = (m·u + n·uv) / m` with P3's integers
/// `n = ub·uv` and `m = |uv|²`, exactly, in original units. It is the same from either end.
pub(crate) fn dead_point(
    u: &[i128],
    v: &[i128],
    b: &[i128],
    precision: Precision,
) -> Vec<Rational> {
    let mut uv = vec![BigInt::from(0); u.len()];
    let mut ub = vec![BigInt::from(0); u.len()];
    direction(u, v, &mut uv);
    direction(u, b, &mut ub);
    let (n, m) = (dot(&ub, &uv), dot(&uv, &uv));
    u.iter()
        .zip(&uv)
        .map(|(&x, component)| precision.to_rational(&m * x + &n * component, &m))
        .collect()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn the_foot_of_the_perpendicular_is_exact() {
        // MODEL.md §5: u = (0, 0), v = (4, 1), b = (1, 0) gives n = 4, m = 17, f = (16, 4)/17.
        let precision = Precision::new(0).unwrap();
        let point = dead_point(&[0, 0], &[4, 1], &[1, 0], precision);
        assert_eq!(point, [Rational::new(16, 17), Rational::new(4, 17)]);
        assert_eq!(
            dead_point(&[4, 1], &[0, 0], &[1, 0], precision),
            point,
            "from either end"
        );
    }

    #[test]
    fn it_is_in_original_units() {
        let precision = Precision::new(1).unwrap(); // the same picture, scaled by 10
        let point = dead_point(&[0, 0], &[40, 10], &[10, 0], precision);
        assert_eq!(point, [Rational::new(16, 17), Rational::new(4, 17)]);
    }
}
