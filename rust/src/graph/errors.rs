//! Why an operation on a graph is rejected (docs/RUST-API.md, "Errors"): the violations of
//! MODEL.md §2, M2, and input that is not a coordinate.

use std::fmt;

use super::links::Segment;

/// Why a graph operation was rejected. A rejected operation leaves the graph unchanged.
///
/// An unknown vertex id is not an error but a bug in the calling code, so it panics, as
/// `slice[i]` does.
#[derive(Clone, Debug, PartialEq, Eq)]
#[non_exhaustive]
pub enum GraphError {
    /// The operation would make the graph invalid (MODEL.md §2, M2): every violation it would
    /// cause.
    Violations(Vec<Violation>),
    /// A coordinate is not a finite number: NaN, infinity, or text such as `"abc"`. `index` is
    /// its position among the vertex's coordinates.
    InvalidCoordinate {
        /// The position of the coordinate, from 0.
        index: usize,
    },
    /// A vertex has the wrong number of coordinates.
    WrongDimension {
        /// The graph's dimension.
        expected: usize,
        /// The number of coordinates given.
        found: usize,
    },
    /// A graph needs at least one dimension; `from_points` found no points to take it from.
    InvalidDimension(usize),
    /// A graph has 0 to 28 decimals (MODEL.md §8.1).
    InvalidDecimals(u8),
}

/// One way an operation would make a graph invalid (MODEL.md §2, M2). A vertex being added is
/// named by the id it would get.
#[derive(Clone, Copy, Debug, PartialEq, Eq, Hash)]
pub enum Violation {
    /// Two vertices at the same position, smaller id first.
    CoincidentVertices {
        /// The smaller id.
        first: u32,
        /// The larger id.
        second: u32,
    },
    /// A vertex inside a segment it is not an endpoint of (an edge's, or an arc's).
    VertexInsideSegment {
        /// The vertex.
        vertex: u32,
        /// The segment, smaller id first.
        segment: Segment,
    },
    /// A coordinate with more decimals than the graph's precision. Nothing else is checked.
    PrecisionExceeded {
        /// The vertex.
        vertex: u32,
    },
    /// A coordinate whose scaled value is beyond `±(2^126 − 1)` (MODEL.md §8.2).
    CoordinateOutOfRange {
        /// The vertex.
        vertex: u32,
    },
    /// A link from a vertex to itself. Nothing else is checked.
    SelfLoop {
        /// The vertex.
        vertex: u32,
    },
}

impl fmt::Display for Violation {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Violation::CoincidentVertices { first, second } => {
                write!(formatter, "vertices {first} and {second} coincide")
            }
            Violation::VertexInsideSegment { vertex, segment } => {
                write!(formatter, "vertex {vertex} lies inside segment {segment}")
            }
            Violation::PrecisionExceeded { vertex } => {
                write!(
                    formatter,
                    "vertex {vertex} has more decimals than the graph's precision"
                )
            }
            Violation::CoordinateOutOfRange { vertex } => {
                write!(
                    formatter,
                    "vertex {vertex} has a coordinate beyond ±(2^126 − 1) once scaled"
                )
            }
            Violation::SelfLoop { vertex } => {
                write!(formatter, "a link from vertex {vertex} to itself")
            }
        }
    }
}

impl fmt::Display for GraphError {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            GraphError::Violations(violations) => {
                let described: Vec<String> = violations.iter().map(ToString::to_string).collect();
                write!(
                    formatter,
                    "the operation would make the graph invalid: {}",
                    described.join("; ")
                )
            }
            GraphError::InvalidCoordinate { index } => {
                write!(
                    formatter,
                    "coordinate {index} is not a finite decimal number"
                )
            }
            GraphError::WrongDimension { expected, found } => {
                write!(formatter, "expected {expected} coordinates, got {found}")
            }
            GraphError::InvalidDimension(dimension) => {
                write!(
                    formatter,
                    "a graph has at least one dimension, not {dimension}"
                )
            }
            GraphError::InvalidDecimals(decimals) => {
                write!(formatter, "a graph has 0 to 28 decimals, not {decimals}")
            }
        }
    }
}

impl std::error::Error for GraphError {}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn errors_say_what_is_wrong() {
        let error = GraphError::Violations(vec![
            Violation::VertexInsideSegment {
                vertex: 4,
                segment: Segment::new(1, 0),
            },
            Violation::CoincidentVertices {
                first: 1,
                second: 4,
            },
        ]);
        assert_eq!(
            error.to_string(),
            "the operation would make the graph invalid: vertex 4 lies inside segment (0, 1); \
             vertices 1 and 4 coincide"
        );
        assert_eq!(
            GraphError::WrongDimension {
                expected: 2,
                found: 3
            }
            .to_string(),
            "expected 2 coordinates, got 3"
        );
    }
}
