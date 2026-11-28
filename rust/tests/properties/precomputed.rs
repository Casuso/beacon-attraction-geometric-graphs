//! Precomputed steps (`conformance/PROPERTIES.md`, "Frozen copies and neighbor indexes"): a
//! precomputed copy answers every query as the copy that computes its steps, in 1D to 4D,
//! undirected and directed. That its steps are the linear scan's is a unit test of the crate.

use beacon_attraction::{
    DirectedGeometricGraph, GeometricGraph, NeighborIndexKind, ParallelOptions,
};
use proptest::prelude::*;

use crate::answers::answers;
use crate::recipes::{medium, medium_directed, small, small_directed};

fn check(g: &GeometricGraph, d: &DirectedGeometricGraph) -> Result<(), TestCaseError> {
    let (precomputed, options) = (NeighborIndexKind::Precomputed, ParallelOptions::default());
    prop_assert_eq!(
        answers(&g.to_frozen_with(precomputed, &options).unwrap()),
        answers(&g.to_frozen())
    );
    prop_assert_eq!(
        answers(&d.to_frozen_with(precomputed, &options).unwrap()),
        answers(&d.to_frozen())
    );
    Ok(())
}

proptest! {
    /// 1D has too few distinct points for the Medium recipe, so it takes the Small one.
    #[test]
    fn a_precomputed_copy_answers_every_query_as_the_computing_copy_in_1d(g in small(1), d in small_directed(1)) {
        check(&g, &d)?;
    }

    #[test]
    fn a_precomputed_copy_answers_every_query_as_the_computing_copy_in_2d(g in medium(2), d in medium_directed(2)) {
        check(&g, &d)?;
    }

    #[test]
    fn a_precomputed_copy_answers_every_query_as_the_computing_copy_in_3d(g in medium(3), d in medium_directed(3)) {
        check(&g, &d)?;
    }

    #[test]
    fn a_precomputed_copy_answers_every_query_as_the_computing_copy_in_4d(g in medium(4), d in medium_directed(4)) {
        check(&g, &d)?;
    }
}
