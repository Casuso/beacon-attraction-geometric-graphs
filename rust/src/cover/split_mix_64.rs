//! The generator of the greedy cover's random draws (MODEL.md §9, "Random draws").

/// The SplitMix64 pseudo-random generator (Steele, Lea and Flood, 2014), as specified for the
/// random draws of the greedy cover (MODEL.md §9, "Random draws"): every language computes the
/// same numbers from the same state.
#[derive(Clone, Debug)]
pub(crate) struct SplitMix64 {
    state: u64,
}

impl SplitMix64 {
    /// The generator at `state`: 0 for each component of the greedy cover.
    pub(crate) fn new(state: u64) -> SplitMix64 {
        SplitMix64 { state }
    }

    /// The next 64-bit output. The arithmetic wraps around, modulo 2⁶⁴, as the specification's.
    pub(crate) fn next_u64(&mut self) -> u64 {
        self.state = self.state.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = self.state;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        z ^ (z >> 31)
    }

    /// A number from 0 to `count − 1`: the next output modulo `count`.
    pub(crate) fn next_below(&mut self, count: usize) -> usize {
        (self.next_u64() % count as u64) as usize
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::testing::conformance::check_every_case;

    #[test]
    fn conformance_random_draws() {
        check_every_case("covers/random-draws.json", |case| {
            let state: u64 = case["state"].as_str().unwrap().parse().unwrap();
            let expected: Vec<u64> = case["expected"]["outputs"]
                .as_array()
                .unwrap()
                .iter()
                .map(|output| output.as_str().unwrap().parse().unwrap())
                .collect();
            let mut generator = SplitMix64::new(state);
            let outputs: Vec<u64> = expected.iter().map(|_| generator.next_u64()).collect();
            if outputs != expected {
                return Err(format!("outputs {outputs:?}, expected {expected:?}"));
            }
            Ok(())
        });
    }
}
