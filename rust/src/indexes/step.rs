//! One steepest step: what happens to an object at a vertex (MODEL.md §4, §5).

/// The outcome of one steepest step from a vertex (C#'s `Step` and `StepKind`).
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub(crate) enum Step {
    /// The vertex is the beacon (R7).
    AtBeacon,
    /// The object reaches this vertex, its steepest neighbor.
    Moves(u32),
    /// Two steepest directions tie (R2).
    Tie,
    /// No direction decreases the distance (R3).
    NoDescent,
    /// The object leaves toward this vertex and stops inside their segment (P3).
    DeadPoint(u32),
}

impl Step {
    /// The step as 64 bits, so that threads can share it in an atomic: its kind above, its next
    /// vertex in the low 32 bits.
    pub(crate) fn to_bits(self) -> u64 {
        match self {
            Step::Moves(next) => u64::from(next),
            Step::DeadPoint(next) => 1 << 32 | u64::from(next),
            Step::AtBeacon => 2 << 32,
            Step::Tie => 3 << 32,
            Step::NoDescent => 4 << 32,
        }
    }

    /// The step [`to_bits`](Step::to_bits) gave as `bits`.
    pub(crate) fn from_bits(bits: u64) -> Step {
        let next = bits as u32;
        match bits >> 32 {
            0 => Step::Moves(next),
            1 => Step::DeadPoint(next),
            2 => Step::AtBeacon,
            3 => Step::Tie,
            _ => Step::NoDescent,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn steps_round_trip_through_their_bits() {
        let steps = [
            Step::Moves(0),
            Step::Moves(u32::MAX - 1),
            Step::DeadPoint(7),
            Step::AtBeacon,
            Step::Tie,
            Step::NoDescent,
        ];
        for step in steps {
            assert_eq!(Step::from_bits(step.to_bits()), step);
        }
    }
}
