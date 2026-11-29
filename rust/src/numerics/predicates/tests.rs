//! The predicates against the conformance suite (`conformance/predicates/`), in both integer
//! types, and the shared predicate properties (`conformance/PROPERTIES.md`, "Predicates").

use std::cmp::Ordering;

use num_bigint::BigInt;
use proptest::prelude::*;
use serde_json::Value;

use super::*;
use crate::numerics::integer::Integer;
use crate::numerics::rational::Rational;
use crate::numerics::vector_math::{cross, dot};
use crate::testing::conformance::{check_every_case, integers};

/// A case's vector in the integer type `T`.
fn vector<T: Integer>(case: &Value, key: &str) -> Vec<T> {
    integers(&case[key]).into_iter().map(T::from_i128).collect()
}

/// The suite's `1`, `-1` or `0` for a comparison.
fn ordering(expected: &Value) -> Ordering {
    match expected.as_i64() {
        Some(1) => Ordering::Greater,
        Some(-1) => Ordering::Less,
        Some(0) => Ordering::Equal,
        _ => panic!("not a comparison: {expected}"),
    }
}

fn agree<A: PartialEq + std::fmt::Debug>(name: &str, actual: A, expected: A) -> Result<(), String> {
    if actual != expected {
        return Err(format!("{name} gave {actual:?}, expected {expected:?}"));
    }
    Ok(())
}

// Conformance, in i128 and in the big integer.

fn p1_case<T: Integer>(case: &Value) -> Result<(), String> {
    let (pq, pb) = (vector::<T>(case, "pq"), vector::<T>(case, "pb"));
    agree("P1", p1(&pq, &pb), case["expected"].as_bool().unwrap())
}

fn p2_case<T: Integer>(case: &Value) -> Result<(), String> {
    let (pq, pr, pb) = (
        vector::<T>(case, "pq"),
        vector::<T>(case, "pr"),
        vector::<T>(case, "pb"),
    );
    let expected = ordering(&case["expected"]);
    agree("P2", p2(&pq, &pr, &pb), expected)?;
    let cosine = p2_cosine(
        &dot(&pq, &pb),
        &dot(&pq, &pq),
        &dot(&pr, &pb),
        &dot(&pr, &pr),
    );
    agree("the cosine form", cosine, expected)?;
    if pb.len() == 2 {
        // Runners check both forms in 2D (conformance/README.md).
        let tangent = p2_tangent(
            &dot(&pq, &pb),
            &cross(&pq, &pb).abs(),
            &dot(&pr, &pb),
            &cross(&pr, &pb).abs(),
        );
        agree("the tangent form", tangent, expected)?;
    }
    Ok(())
}

fn p3_case<T: Integer>(case: &Value) -> Result<(), String> {
    let (u, v, b) = (
        vector::<T>(case, "u"),
        vector::<T>(case, "v"),
        vector::<T>(case, "b"),
    );
    let uv: Vec<T> = v.iter().zip(&u).map(|(vi, ui)| vi.sub(ui)).collect();
    let ub: Vec<T> = b.iter().zip(&u).map(|(bi, ui)| bi.sub(ui)).collect();
    let (n, m) = (dot(&ub, &uv), dot(&uv, &uv));
    let region = match p3(&n, &m) {
        P3Region::ReachU => "reach_u",
        P3Region::Interior => "interior",
        P3Region::ReachV => "reach_v",
    };
    agree("P3", region, case["expected"]["region"].as_str().unwrap())?;
    let t = Rational::new(n.to_big(), m.to_big()).to_string();
    agree("t", t.as_str(), case["expected"]["t"].as_str().unwrap())
}

fn angular_order_case<T: Integer>(case: &Value) -> Result<(), String> {
    let (pq, pr) = (vector::<T>(case, "pq"), vector::<T>(case, "pr"));
    agree(
        "the angular order",
        angular_order(&pq, &pr),
        ordering(&case["expected"]),
    )
}

fn cube_face_case<T: Integer>(case: &Value) -> Result<(), String> {
    let pq = vector::<T>(case, "pq");
    let expected = CubeFace {
        axis: case["expected"]["axis"].as_u64().unwrap() as usize,
        sign: case["expected"]["sign"].as_i64().unwrap() as i8,
    };
    agree("the face", face(&pq), expected)
}

fn half_space_case<T: Integer>(case: &Value) -> Result<(), String> {
    let (normal, pq, pb) = (
        vector::<T>(case, "h"),
        vector::<T>(case, "pq"),
        vector::<T>(case, "pb"),
    );
    let expected = case["expected"].as_bool().unwrap();
    agree(
        "the half-space test",
        half_space_less_steep(&normal, &pq, &pb),
        expected,
    )?;
    let (pq_dot, squared_length) = (dot(&pq, &pb), dot(&pq, &pq));
    let sine_term = squared_length.mul(&dot(&pb, &pb)).sub(&pq_dot.mul(&pq_dot));
    let from_terms = half_space_less_steep_from_terms(
        &dot(&normal, &pb),
        &dot(&normal, &normal),
        &squared_length,
        &sine_term,
    );
    agree("the half-space test from its terms", from_terms, expected)
}

/// Every case of `file`, in both integer types.
fn conformance(
    file: &str,
    i128_check: fn(&Value) -> Result<(), String>,
    big_check: fn(&Value) -> Result<(), String>,
) {
    check_every_case(file, |case| {
        i128_check(case).map_err(|reason| format!("i128: {reason}"))?;
        big_check(case).map_err(|reason| format!("big integer: {reason}"))
    });
}

#[test]
fn conformance_p1() {
    conformance("predicates/p1.json", p1_case::<i128>, p1_case::<BigInt>);
}

#[test]
fn conformance_p2() {
    conformance("predicates/p2.json", p2_case::<i128>, p2_case::<BigInt>);
}

#[test]
fn conformance_p3() {
    conformance("predicates/p3.json", p3_case::<i128>, p3_case::<BigInt>);
}

#[test]
fn conformance_angular_order() {
    conformance(
        "predicates/angular-order.json",
        angular_order_case::<i128>,
        angular_order_case::<BigInt>,
    );
}

#[test]
fn conformance_cube_face() {
    conformance(
        "predicates/cube-face.json",
        cube_face_case::<i128>,
        cube_face_case::<BigInt>,
    );
}

#[test]
fn conformance_half_space() {
    conformance(
        "predicates/half-space.json",
        half_space_case::<i128>,
        half_space_case::<BigInt>,
    );
}

// Examples.

#[test]
fn cube_faces_are_numbered_by_axis_then_sign() {
    for number in 0..8 {
        assert_eq!(CubeFace::from_number(number).number(), number);
    }
    assert_eq!(CubeFace::from_number(3), CubeFace { axis: 1, sign: -1 });
}

#[test]
#[should_panic(expected = "only for directions that pass P1")]
fn p2_needs_directions_that_pass_p1() {
    p2(&[-1_i128, 0], &[1, 0], &[1, 0]);
}

#[test]
#[should_panic(expected = "m = |uv|² must be positive")]
fn p3_needs_a_segment() {
    p3(&1_i128, &0);
}

// Properties (conformance/PROPERTIES.md, "Predicates"): the "Components" recipe mixes small
// components, for ties and right angles, with components up to the dimension's bound of
// MODEL.md §8.2, and the bound itself.

const MAX_2D: i128 = (1 << 31) - 1; // bits = 31
const MAX_3D: i128 = (1 << 20) - 1; // bits = 20

fn component(bound: i128) -> impl Strategy<Value = i128> {
    prop_oneof![3 => -6..=6_i128, 1 => -bound..=bound, 1 => prop::sample::select(vec![-bound, bound])]
}

fn vector_2d() -> impl Strategy<Value = Vec<i128>> {
    prop::collection::vec(component(MAX_2D), 2)
}

fn vector_3d() -> impl Strategy<Value = Vec<i128>> {
    prop::collection::vec(component(MAX_3D), 3)
}

fn big(vector: &[i128]) -> Vec<BigInt> {
    vector.iter().map(|&x| BigInt::from(x)).collect()
}

fn nonzero(vector: &[i128]) -> bool {
    vector.iter().any(|&x| x != 0)
}

/// `pq`, or `−pq` when that one passes P1 toward `pb`: most random directions then descend, so
/// few cases are rejected. A direction at a right angle to `pb` passes neither way.
fn toward(pq: Vec<i128>, pb: &[i128]) -> Vec<i128> {
    if dot(&pq, pb) < 0 {
        return pq.iter().map(|x| -x).collect();
    }
    pq
}

/// Two directions and `pb`, each from `vector`, both directions turned to descend where they can.
fn descending<S: Strategy<Value = Vec<i128>>>(
    vector: impl Fn() -> S,
) -> impl Strategy<Value = (Vec<i128>, Vec<i128>, Vec<i128>)> {
    (vector(), vector(), vector()).prop_map(|(pq, pr, pb)| (toward(pq, &pb), toward(pr, &pb), pb))
}

/// The direction turned clockwise by quarter turns until `x > 0` and `y ≥ 0`, and the number of
/// turns: an independent key for the angle.
fn quarter_turns(direction: &[i128]) -> (u32, i128, i128) {
    let (mut x, mut y, mut turns) = (direction[0], direction[1], 0);
    while !(x > 0 && y >= 0) {
        (x, y) = (y, -x);
        turns += 1;
    }
    (turns, x, y)
}

proptest! {
    #[test]
    fn p1_in_i128_is_p1_in_the_big_integer(pq in vector_2d(), pb in vector_2d()) {
        prop_assert_eq!(p1(&pq, &pb), p1(&big(&pq), &big(&pb)));
    }

    #[test]
    fn in_2d_the_tangent_form_is_the_cosine_form((pq, pr, pb) in descending(vector_2d)) {
        prop_assume!(p1(&pq, &pb) && p1(&pr, &pb));
        let (pq_big, pr_big, pb_big) = (big(&pq), big(&pr), big(&pb));
        let tangent = p2(&pq, &pr, &pb);
        let tangent_big = p2(&pq_big, &pr_big, &pb_big);
        let cosine_big = p2_cosine(&dot(&pq_big, &pb_big), &dot(&pq_big, &pq_big), &dot(&pr_big, &pb_big), &dot(&pr_big, &pr_big));
        prop_assert_eq!(tangent, tangent_big);
        prop_assert_eq!(tangent, cosine_big);
    }

    #[test]
    fn in_3d_the_cosine_form_in_i128_is_that_in_the_big_integer((pq, pr, pb) in descending(vector_3d)) {
        prop_assume!(p1(&pq, &pb) && p1(&pr, &pb));
        prop_assert_eq!(p2(&pq, &pr, &pb), p2(&big(&pq), &big(&pr), &big(&pb)));
    }

    #[test]
    fn p2_is_antisymmetric((pq, pr, pb) in descending(vector_2d)) {
        prop_assume!(p1(&pq, &pb) && p1(&pr, &pb));
        prop_assert_eq!(p2(&pq, &pr, &pb), p2(&pr, &pq, &pb).reverse());
    }

    #[test]
    fn the_angular_order_is_the_same_in_both_types_and_antisymmetric(pq in vector_2d(), pr in vector_2d()) {
        prop_assume!(nonzero(&pq) && nonzero(&pr));
        let order = angular_order(&pq, &pr);
        prop_assert_eq!(order, angular_order(&big(&pq), &big(&pr)));
        prop_assert_eq!(order, angular_order(&pr, &pq).reverse());
    }

    #[test]
    fn the_angular_order_follows_the_angle(pq in prop::collection::vec(-6..=6_i128, 2), pr in prop::collection::vec(-6..=6_i128, 2)) {
        prop_assume!(nonzero(&pq) && nonzero(&pr));
        let (turns_q, xq, yq) = quarter_turns(&pq);
        let (turns_r, xr, yr) = quarter_turns(&pr);
        // The same number of turns: compare the slopes, yq/xq against yr/xr (both x > 0).
        let expected = turns_q.cmp(&turns_r).then((yq * xr).cmp(&(yr * xq)));
        prop_assert_eq!(angular_order(&pq, &pr), expected);
    }

    #[test]
    fn the_half_space_test_is_the_same_in_both_types(normal in vector_3d(), (pq, _, pb) in descending(vector_3d)) {
        prop_assume!(p1(&pq, &pb));
        prop_assert_eq!(half_space_less_steep(&normal, &pq, &pb), half_space_less_steep(&big(&normal), &big(&pq), &big(&pb)));
    }

    #[test]
    fn the_half_space_test_rules_out_only_strictly_less_steep_directions(
        normal in prop::collection::vec(-4..=4_i128, 3),
        (pq, pr, pb) in descending(|| prop::collection::vec(-4..=4_i128, 3)),
    ) {
        // pr in the half-space: turned to it where it is not.
        let pr = toward(pr, &normal);
        prop_assume!(p1(&pq, &pb) && dot(&normal, &pr) >= 0 && nonzero(&pr));
        // Ruled out means every pr in the half-space fails P1, or P2 prefers pq.
        if half_space_less_steep(&normal, &pq, &pb) {
            prop_assert!(!p1(&pr, &pb) || p2(&pq, &pr, &pb) == Ordering::Greater);
        }
    }

    #[test]
    fn p3_in_i128_is_p3_in_the_big_integer(uv in vector_2d(), ub in vector_2d()) {
        prop_assume!(nonzero(&uv));
        let (n, m) = (dot(&ub, &uv), dot(&uv, &uv));
        let (n_big, m_big) = (dot(&big(&ub), &big(&uv)), dot(&big(&uv), &big(&uv)));
        prop_assert_eq!(p3(&n, &m), p3(&n_big, &m_big));
    }
}
