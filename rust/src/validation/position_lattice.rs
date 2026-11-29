//! The lattice of a graph's positions (MODEL.md §2, "A coarser lattice").

use crate::numerics::integer::Integer;

/// The lattice, axis by axis, that holds every position a graph's vertices have had. On axis
/// `i`, each such coordinate is the first vertex's plus a multiple of `gᵢ`, the gcd of their
/// differences. A vertex strictly inside a segment sits on one of the segment's lattice points,
/// so only those need to be looked up.
#[derive(Clone, Debug)]
pub(crate) struct PositionLattice {
    /// The first position, or `None` before any.
    origin: Option<Vec<i128>>,
    /// `gᵢ` per axis; 0 where every position so far has the origin's coordinate.
    spacing: Vec<i128>,
}

impl PositionLattice {
    pub(crate) fn new(dimension: usize) -> PositionLattice {
        PositionLattice {
            origin: None,
            spacing: vec![0; dimension],
        }
    }

    /// Makes the lattice hold `position` too. It only gets finer.
    pub(crate) fn extend(&mut self, position: &[i128]) {
        let Some(origin) = &self.origin else {
            self.origin = Some(position.to_vec());
            return;
        };
        for ((spacing, &x), &o) in self.spacing.iter_mut().zip(position).zip(origin) {
            *spacing = gcd(*spacing, Integer::sub(&x, &o));
        }
    }

    /// The number of lattice points strictly inside the segment from `p` to `q`, and the step
    /// between them: they are `p + t·step` for `t = 1, 2, …`. One end must be on the lattice;
    /// the other may be off it (a moving vertex's new position), and then the points are those
    /// of a finer lattice through both ends, which still holds every vertex.
    pub(crate) fn points_inside(&self, p: &[i128], q: &[i128]) -> (i128, Vec<i128>) {
        let mut step: Vec<i128> = q.iter().zip(p).map(|(b, a)| Integer::sub(b, a)).collect();

        // On each axis, pq in units of h = gcd(g, |pq|), the spacing of the finer lattice. The
        // segment crosses m lattice cells, where m is the gcd of those units.
        let mut m = 0;
        for (&spacing, &component) in self.spacing.iter().zip(&step) {
            let h = gcd(spacing, component);
            if h != 0 {
                m = gcd(m, component / h);
            }
        }
        if m == 0 {
            return (0, step); // p = q
        }
        for component in &mut step {
            *component /= m;
        }
        (m - 1, step)
    }
}

/// The greatest common divisor of `|a|` and `|b|`, with `gcd(a, 0) = |a|`. The values are
/// coordinate differences, below `2^127` in absolute value.
fn gcd(a: i128, b: i128) -> i128 {
    let (mut a, mut b) = (Integer::abs(&a), Integer::abs(&b));
    while b != 0 {
        (a, b) = (b, a % b);
    }
    a
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_segment_with_coprime_steps_has_no_points_inside() {
        let lattice = PositionLattice::new(2);
        assert_eq!(lattice.points_inside(&[0, 0], &[7, 4]).0, 0);
    }

    #[test]
    fn integer_points_inside_are_found() {
        // MODEL.md §2: from (0, 0) to (6, 4), the only candidate is (3, 2).
        let mut lattice = PositionLattice::new(2);
        lattice.extend(&[0, 0]);
        lattice.extend(&[1, 1]);
        assert_eq!(lattice.points_inside(&[0, 0], &[6, 4]), (1, vec![3, 2]));
    }

    #[test]
    fn a_coarser_lattice_has_fewer_points() {
        // MODEL.md §2: whole coordinates at six decimals. The edge from (0, 0) to (3, 0) has
        // 2999999 integer points inside, but only two lattice points: (1, 0) and (2, 0).
        let million = 1_000_000;
        let mut lattice = PositionLattice::new(2);
        for position in [[0, 0], [million, 0], [0, million]] {
            lattice.extend(&position);
        }
        assert_eq!(
            lattice.points_inside(&[0, 0], &[3 * million, 0]),
            (2, vec![million, 0])
        );
    }

    #[test]
    fn the_same_point_has_nothing_inside() {
        let lattice = PositionLattice::new(3);
        assert_eq!(lattice.points_inside(&[1, 2, 3], &[1, 2, 3]).0, 0);
    }

    #[test]
    fn gcd_ignores_signs() {
        assert_eq!(gcd(-12, 18), 6);
        assert_eq!(gcd(0, -5), 5);
        assert_eq!(gcd(0, 0), 0);
    }
}
