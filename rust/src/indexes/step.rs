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
