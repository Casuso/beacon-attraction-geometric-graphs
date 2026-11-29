//! The random graphs of the property tests (`conformance/PROPERTIES.md`, "Recipes"), as proptest
//! strategies. Small integer coordinates make collinear points, ties, right angles and dead
//! points frequent, which is where exact arithmetic matters. The graphs are built with
//! validation, so they are valid: a link the graph rejects is skipped. The large graphs of the
//! parallel properties are not: only the comparison with the sequential run matters there.
//!
//! Shared by the unit tests and the tests in `tests/`, so it uses only the public API, through
//! the crate's own name.

use std::collections::HashSet;

use beacon_attraction::{DirectedGeometricGraph, DirectedGraph, GeometricGraph, UndirectedGraph};
use proptest::prelude::*;

pub type Point = Vec<i64>;

/// `fewest` to `most` points of `[−side, side]^d`, distinct: repeated points are dropped, so a
/// list may come out shorter, but never empty.
pub fn distinct_points(
    dimension: usize,
    side: i64,
    fewest: usize,
    most: usize,
) -> impl Strategy<Value = Vec<Point>> {
    prop::collection::vec(
        prop::collection::vec(-side..=side, dimension),
        fewest..=most,
    )
    .prop_map(|points| {
        let mut distinct: Vec<Point> = Vec::new();
        for point in points {
            if !distinct.contains(&point) {
                distinct.push(point);
            }
        }
        distinct
    })
}

/// `fewest` to `most` random links among `n` vertices.
pub fn links(n: usize, fewest: usize, most: usize) -> impl Strategy<Value = Vec<(u32, u32)>> {
    let vertex = 0..n as u32;
    prop::collection::vec((vertex.clone(), vertex), fewest..=most)
}

/// A graph with these points and the edges among them that it accepts.
pub fn undirected(points: &[Point], edges: &[(u32, u32)]) -> GeometricGraph {
    let mut graph = GeometricGraph::new(points[0].len(), 0).unwrap();
    for point in points {
        graph.add_vertex(point).unwrap();
    }
    for &(u, v) in edges {
        let _ = graph.add_edge(u, v); // a rejected edge is skipped
    }
    graph
}

/// A directed graph with these points and the links it accepts: one arc, or both ways.
pub fn directed(points: &[Point], chosen: &[(u32, u32, bool)]) -> DirectedGeometricGraph {
    let mut graph = DirectedGeometricGraph::new(points[0].len(), 0).unwrap();
    for point in points {
        graph.add_vertex(point).unwrap();
    }
    for &(u, v, both_ways) in chosen {
        // A rejected arc is skipped; once one is in, its opposite is never rejected.
        if graph.add_arc(u, v).is_ok() && both_ways {
            graph.add_arc(v, u).unwrap();
        }
    }
    graph
}

/// Small: 1 to 9 distinct points of `[−3, 3]^d` and up to 20 random edges.
pub fn small(dimension: usize) -> impl Strategy<Value = GeometricGraph> {
    distinct_points(dimension, 3, 1, 9)
        .prop_flat_map(|points| {
            let edges = links(points.len(), 0, 20);
            (Just(points), edges)
        })
        .prop_map(|(points, edges)| undirected(&points, &edges))
}

/// Small, directed: up to 24 random links, about a third of them two-way.
pub fn small_directed(dimension: usize) -> impl Strategy<Value = DirectedGeometricGraph> {
    distinct_points(dimension, 3, 1, 9)
        .prop_flat_map(|points| {
            let vertex = 0..points.len() as u32;
            let two_way = prop::sample::select(vec![false, false, true]);
            let chosen = prop::collection::vec((vertex.clone(), vertex, two_way), 0..=24);
            (Just(points), chosen)
        })
        .prop_map(|(points, chosen)| directed(&points, &chosen))
}

/// Medium: 12 to 20 distinct points of `[−4, 4]^d` and 30 to 90 random edges.
pub fn medium(dimension: usize) -> impl Strategy<Value = GeometricGraph> {
    distinct_points(dimension, 4, 12, 20)
        .prop_flat_map(|points| {
            let edges = links(points.len(), 30, 90);
            (Just(points), edges)
        })
        .prop_map(|(points, edges)| undirected(&points, &edges))
}

/// Medium, directed: each edge's two arcs, then each arc removed with probability 0.3.
pub fn medium_directed(dimension: usize) -> impl Strategy<Value = DirectedGeometricGraph> {
    medium(dimension)
        .prop_flat_map(|graph| {
            let arcs = 2 * graph.edge_count();
            let removed = prop::collection::vec(prop::bool::weighted(0.3), arcs);
            (Just(graph), removed)
        })
        .prop_map(|(graph, removed)| {
            let mut directed = graph.to_directed();
            let arcs: Vec<_> = directed.arcs().collect();
            for (arc, remove) in arcs.into_iter().zip(removed) {
                if remove {
                    directed.remove_arc(arc.u(), arc.v());
                }
            }
            directed
        })
}

/// Grid: up to 20 distinct points of `[−4, 4]²` with up to 80 random edges (2D), or up to 40
/// points of `[−3, 3]^d` with up to 300 (from 3D). Many edges per vertex, so the indexes search
/// rather than scan. Each graph is also scaled by 2^40, so the arithmetic changes (MODEL.md §8.2)
/// but no result may.
pub fn grid(dimension: usize) -> impl Strategy<Value = GeometricGraph> {
    let (side, most_points, most_edges) = if dimension == 2 {
        (4, 20, 80)
    } else {
        (3, 40, 300)
    };
    let scale = prop::sample::select(vec![1_i64, 1 << 40]);
    (distinct_points(dimension, side, 1, most_points), scale)
        .prop_flat_map(move |(points, scale)| {
            let scaled: Vec<Point> = points
                .iter()
                .map(|point| point.iter().map(|x| x * scale).collect())
                .collect();
            let edges = links(points.len(), 0, most_edges);
            (Just(scaled), edges)
        })
        .prop_map(|(points, edges)| undirected(&points, &edges))
}

/// Hub: vertex 0 at the origin with 20 to 80 neighbors at random points of `[−1000, 1000]^d`, and
/// up to 20 more vertices as beacons. Deep trees and few ties. Points and edges the graph rejects
/// are skipped.
pub fn hub(dimension: usize) -> impl Strategy<Value = GeometricGraph> {
    let point = move || prop::collection::vec(-1000..=1000_i64, dimension);
    let neighbors = prop::collection::vec(point(), 20..=80);
    let beacons = prop::collection::vec(point(), 1..=20);
    (neighbors, beacons).prop_map(move |(neighbor_points, beacon_points)| {
        let mut graph = GeometricGraph::new(dimension, 0).unwrap();
        graph.add_vertex(vec![0; dimension]).unwrap();
        let added: Vec<u32> = neighbor_points
            .iter()
            .filter_map(|point| graph.add_vertex(point).ok())
            .collect();
        for point in &beacon_points {
            let _ = graph.add_vertex(point); // a rejected point is skipped
        }
        for v in added {
            let _ = graph.add_edge(0, v); // a rejected edge is skipped
        }
        graph
    })
}

/// A small generator for the recipes that draw from a seed rather than from proptest: the
/// SplitMix64 steps, as the greedy cover's own generator.
struct Seeded(u64);

impl Seeded {
    fn next_u64(&mut self) -> u64 {
        self.0 = self.0.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mut z = self.0;
        z = (z ^ (z >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        z = (z ^ (z >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        z ^ (z >> 31)
    }

    /// A number from 0 to `most`.
    fn up_to(&mut self, most: u64) -> u64 {
        self.next_u64() % (most + 1)
    }

    /// A number in [0, 1).
    fn fraction(&mut self) -> f64 {
        (self.next_u64() >> 11) as f64 / (1_u64 << 53) as f64
    }
}

/// Random geometric: `n` distinct random points of `[0, 10 000]^d`, each joined to the points
/// within the radius whose ball holds `degree` points on average. Too large for the brute force,
/// and with components of more than 256 vertices, which the greedy cover does not hand to the
/// exact one. The radius is a float: it only picks the pairs to join.
pub fn random_geometric(dimension: usize, n: usize, degree: usize, seed: u64) -> GeometricGraph {
    let extent = 10_000;
    let mut generator = Seeded(seed);
    let mut points: Vec<Point> = Vec::new();
    while points.len() < n {
        let point: Point = (0..dimension)
            .map(|_| generator.up_to(extent) as i64)
            .collect();
        if !points.contains(&point) {
            points.push(point);
        }
    }
    let unit_ball = if dimension == 2 {
        std::f64::consts::PI
    } else {
        4.0 * std::f64::consts::PI / 3.0
    };
    let radius =
        extent as f64 * (degree as f64 / (n as f64 * unit_ball)).powf(1.0 / dimension as f64);
    let distance = |p: &Point, q: &Point| {
        p.iter()
            .zip(q)
            .map(|(a, b)| ((a - b) as f64).powi(2))
            .sum::<f64>()
            .sqrt()
    };
    let mut edges = Vec::new();
    for u in 0..n {
        for v in u + 1..n {
            if distance(&points[u], &points[v]) <= radius {
                edges.push((u as u32, v as u32));
            }
        }
    }
    undirected(&points, &edges)
}

/// Large: 1,100 to 1,500 distinct random points of `[−10⁴, 10⁴]^d`, scaled by 1 or by 2^40 (so
/// that the queries compute in `i128` or in big integers), each vertex joined to 1 to 6 random
/// vertices, and vertex 0 to 60 more. Enough vertices for every loop to go parallel. Built
/// without validation, to keep generation fast.
pub fn large(dimension: usize) -> impl Strategy<Value = GeometricGraph> {
    let scale = prop::sample::select(vec![1_i64, 1 << 40]);
    (1100..=1500_usize, any::<u64>(), scale).prop_map(move |(n, seed, scale)| {
        let mut generator = Seeded(seed);
        let mut graph = GeometricGraph::without_validation(dimension, 0).unwrap();
        let mut points = HashSet::new();
        while points.len() < n {
            let point: Point = (0..dimension)
                .map(|_| generator.up_to(20_000) as i64 - 10_000)
                .collect();
            if points.insert(point.clone()) {
                graph.add_vertex(point.iter().map(|x| x * scale)).unwrap();
            }
        }
        for u in 0..n as u32 {
            let links = if u == 0 { 60 } else { 1 + generator.up_to(5) };
            for _ in 0..links {
                let v = generator.up_to(n as u64 - 1) as u32;
                let _ = graph.add_edge(u, v); // a loop or a repeated edge is skipped
            }
        }
        graph
    })
}

/// A king's grid: `side^d` points spaced 10 apart, each joined to every neighbor of its cell (8
/// in 2D, 26 in 3D), and its center vertex. With a seed, each point moves by up to 3 on each
/// axis, which adds dead points and uneven trees, but can put a point inside an edge (MODEL.md
/// §2, M2): such edges are left out. Built without validation, to keep generation fast.
pub fn kings_grid(dimension: usize, side: usize, jitter: Option<u64>) -> (GeometricGraph, u32) {
    let mut generator = jitter.map(Seeded);
    let count = side.pow(dimension as u32);
    // The cell of a vertex: its index on each axis, the first axis changing fastest.
    let cell_of = |id: usize| -> Vec<usize> {
        (0..dimension)
            .map(|axis| id / side.pow(axis as u32) % side)
            .collect()
    };
    let id_of = |cell: &[usize]| -> usize {
        cell.iter()
            .enumerate()
            .map(|(axis, &i)| i * side.pow(axis as u32))
            .sum()
    };

    let mut graph = GeometricGraph::without_validation(dimension, 0).unwrap();
    let mut points: Vec<Point> = Vec::new();
    for id in 0..count {
        let point: Point = cell_of(id)
            .iter()
            .map(|&i| {
                let moved = generator
                    .as_mut()
                    .map_or(0, |generator| generator.up_to(6) as i64 - 3);
                10 * i as i64 + moved
            })
            .collect();
        graph.add_vertex(&point).unwrap();
        points.push(point);
    }

    // The neighbor cells of a cell, by their offsets in {−1, 0, 1}^d except 0.
    let offsets: Vec<Vec<i64>> = (0..3_usize.pow(dimension as u32))
        .map(|code| {
            (0..dimension)
                .map(|axis| (code / 3_usize.pow(axis as u32) % 3) as i64 - 1)
                .collect::<Vec<i64>>()
        })
        .filter(|offset| offset.iter().any(|&x| x != 0))
        .collect();
    let neighbors = |id: usize| -> Vec<usize> {
        let cell = cell_of(id);
        offsets
            .iter()
            .filter_map(|offset| {
                let near: Vec<i64> = cell
                    .iter()
                    .zip(offset)
                    .map(|(&i, x)| i as i64 + x)
                    .collect();
                let inside = near.iter().all(|&i| 0 <= i && i < side as i64);
                inside.then(|| id_of(&near.iter().map(|&i| i as usize).collect::<Vec<usize>>()))
            })
            .collect()
    };
    // Whether `w` lies strictly inside the segment from `u` to `v`: uw is a multiple of uv
    // between 0 and 1 (MODEL.md §2, M2).
    let is_inside = |u: usize, v: usize, w: usize| {
        let uv: Vec<i64> = points[v]
            .iter()
            .zip(&points[u])
            .map(|(a, b)| a - b)
            .collect();
        let uw: Vec<i64> = points[w]
            .iter()
            .zip(&points[u])
            .map(|(a, b)| a - b)
            .collect();
        let dot: i64 = uv.iter().zip(&uw).map(|(a, b)| a * b).sum();
        let (uv_squared, uw_squared): (i64, i64) = (
            uv.iter().map(|a| a * a).sum(),
            uw.iter().map(|a| a * a).sum(),
        );
        uv_squared * uw_squared == dot * dot && 0 < dot && dot < uv_squared
    };
    for u in 0..count {
        let near = neighbors(u);
        for &v in &near {
            // Only a point of a cell next to u's can lie inside the edge; each edge is added once.
            if v > u && !near.iter().any(|&w| w != v && is_inside(u, v, w)) {
                graph.add_edge(u as u32, v as u32).unwrap();
            }
        }
    }
    let center = id_of(&vec![side / 2; dimension]);
    (graph, center as u32)
}

/// Line: `vertices` (such as 200 to 400) at distinct random points of the x axis, in
/// `[−10⁶, 10⁶]`, joined in order along it. Every vertex is in the kernel, so every kernel
/// candidate tests every witness: the worst case. Built without validation, to keep generation
/// fast.
pub fn line(
    dimension: usize,
    vertices: std::ops::RangeInclusive<usize>,
) -> impl Strategy<Value = GeometricGraph> {
    prop::collection::btree_set(-1_000_000..=1_000_000_i64, vertices).prop_map(move |xs| {
        let mut graph = GeometricGraph::without_validation(dimension, 0).unwrap();
        for &x in &xs {
            let mut point = vec![0; dimension];
            point[0] = x;
            graph.add_vertex(point).unwrap();
        }
        for v in 1..xs.len() as u32 {
            graph.add_edge(v - 1, v).unwrap();
        }
        graph
    })
}

/// `graph`, with each arc removed with probability `chance`.
pub fn without_some_arcs(
    mut graph: DirectedGeometricGraph,
    seed: u64,
    chance: f64,
) -> DirectedGeometricGraph {
    let mut generator = Seeded(seed);
    let arcs: Vec<_> = graph.arcs().collect();
    for arc in arcs {
        if generator.fraction() < chance {
            graph.remove_arc(arc.u(), arc.v());
        }
    }
    graph
}
