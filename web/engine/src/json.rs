//! The JSON the engine reads and writes: graphs in the conformance format
//! (`conformance/README.md`, "Graphs"), the ends of the attraction forest, and the library's
//! errors, named as the conformance suite names them.

use beacon_attraction::{AttractionEnd, GraphError, Rational, StuckReason, Violation};
use serde_json::{Value, json};

/// A graph read from the conformance format: its vertices' coordinates as decimal text, and
/// its links, `edges` or `arcs`.
pub(crate) struct GraphSpec {
    pub(crate) dimension: usize,
    pub(crate) decimals: u8,
    pub(crate) directed: bool,
    pub(crate) vertices: Vec<Vec<String>>,
    pub(crate) links: Vec<(u32, u32)>,
}

/// Reads a graph in the conformance format. The dimension is the length of each vertex's
/// coordinates; a graph with no vertices may give it as `"dimension"` (2 otherwise). Coordinates
/// may be text or JSON numbers; text keeps them exact, as `"0.1"`.
pub(crate) fn parse_graph(text: &str) -> Result<GraphSpec, String> {
    let value: Value =
        serde_json::from_str(text).map_err(|error| format!("Not valid JSON: {error}."))?;
    let Some(object) = value.as_object() else {
        return Err("A graph is a JSON object, with decimals, vertices, and edges or arcs.".into());
    };

    let decimals = match object.get("decimals") {
        None => 0,
        Some(decimals) => decimals
            .as_u64()
            .and_then(|decimals| u8::try_from(decimals).ok())
            .ok_or("\"decimals\" must be a whole number from 0 to 28.")?,
    };

    let vertices: Vec<Vec<String>> = match object.get("vertices") {
        None => Vec::new(),
        Some(vertices) => vertices
            .as_array()
            .ok_or("\"vertices\" must be a list of coordinate lists.")?
            .iter()
            .enumerate()
            .map(|(vertex, coordinates)| {
                parse_coordinates(coordinates).map_err(|error| format!("Vertex {vertex}: {error}"))
            })
            .collect::<Result<_, _>>()?,
    };

    let directed = object.contains_key("arcs");
    if directed && object.contains_key("edges") {
        return Err("A graph lists either \"edges\" or \"arcs\", not both.".into());
    }
    let links = match object.get(if directed { "arcs" } else { "edges" }) {
        None => Vec::new(),
        Some(links) => links
            .as_array()
            .ok_or("The links must be a list of [u, v] pairs.")?
            .iter()
            .map(parse_link)
            .collect::<Result<_, _>>()?,
    };

    let dimension = match vertices.first() {
        Some(first) => first.len(),
        None => match object.get("dimension") {
            None => 2,
            Some(dimension) => dimension
                .as_u64()
                .and_then(|dimension| usize::try_from(dimension).ok())
                .ok_or("\"dimension\" must be a whole number.")?,
        },
    };

    Ok(GraphSpec {
        dimension,
        decimals,
        directed,
        vertices,
        links,
    })
}

/// Reads one vertex's coordinates, a JSON list of decimal text or numbers.
pub(crate) fn parse_coordinates(value: &Value) -> Result<Vec<String>, String> {
    let Some(list) = value.as_array() else {
        return Err("coordinates are a list, as [\"1.5\", \"2\"].".into());
    };
    list.iter()
        .map(|coordinate| match coordinate {
            Value::String(text) => Ok(text.clone()),
            Value::Number(number) => Ok(number.to_string()),
            _ => Err("each coordinate is a decimal number, as \"1.5\".".into()),
        })
        .collect()
}

/// Reads one link, `[u, v]`.
fn parse_link(value: &Value) -> Result<(u32, u32), String> {
    let pair = value.as_array().filter(|pair| pair.len() == 2);
    let id = |index: usize| {
        pair.and_then(|pair| pair[index].as_u64())
            .and_then(|id| u32::try_from(id).ok())
    };
    match (id(0), id(1)) {
        (Some(u), Some(v)) => Ok((u, v)),
        _ => Err(format!(
            "A link is a pair of vertex ids, as [0, 1], not {value}."
        )),
    }
}

/// A call's success, with the fields of its answer.
pub(crate) fn success(mut fields: Value) -> Value {
    fields["ok"] = Value::Bool(true);
    fields
}

/// A call's failure: `{"ok": false, "message": …, "violations": […]}`.
pub(crate) fn failure(message: impl Into<String>, violations: Vec<Value>) -> Value {
    json!({"ok": false, "message": message.into(), "violations": violations})
}

/// The library's error as a failure: its message, after `context` when there is one, and each
/// violation as the conformance suite names it.
pub(crate) fn graph_error(error: &GraphError, context: &str) -> Value {
    let violations = match error {
        GraphError::Violations(violations) => violations.iter().map(violation).collect(),
        _ => Vec::new(),
    };
    let message = if context.is_empty() {
        capitalized(&error.to_string())
    } else {
        format!("{context}{error}")
    };
    failure(format!("{message}."), violations)
}

/// `text` with its first letter capitalized: the library's messages start in lowercase, so that
/// they can follow a context, as "Vertex 4: the operation would…".
fn capitalized(text: &str) -> String {
    let mut letters = text.chars();
    letters.next().map_or_else(String::new, |first| {
        first.to_uppercase().chain(letters).collect()
    })
}

/// One violation, as the conformance suite names it (`conformance/README.md`, "Validation
/// cases").
fn violation(violation: &Violation) -> Value {
    match *violation {
        Violation::CoincidentVertices { first, second } => {
            json!({"kind": "coincident_vertices", "vertices": [first, second]})
        }
        Violation::VertexInsideSegment { vertex, segment } => json!({
            "kind": "vertex_inside_segment",
            "vertex": vertex,
            "segment": [segment.u(), segment.v()],
        }),
        Violation::PrecisionExceeded { vertex } => {
            json!({"kind": "precision_exceeded", "vertex": vertex})
        }
        Violation::CoordinateOutOfRange { vertex } => {
            json!({"kind": "coordinate_out_of_range", "vertex": vertex})
        }
        Violation::SelfLoop { vertex } => {
            json!({"kind": "self_loop", "vertex": vertex, "edge": [vertex, vertex]})
        }
    }
}

/// An end of the attraction forest (MODEL.md §6), as the conformance suite writes it. A dead
/// point also gives `"at"`, its coordinates in floating point, for drawing only.
pub(crate) fn end(end: &AttractionEnd) -> Value {
    match end {
        AttractionEnd::Beacon { vertex } => json!({"kind": "beacon", "vertex": vertex}),
        AttractionEnd::DeadVertex { vertex, reason } => json!({
            "kind": "dead_vertex",
            "vertex": vertex,
            "reason": match reason {
                StuckReason::Tie => "tie",
                StuckReason::NoDescent => "no_descent",
            },
        }),
        AttractionEnd::DeadPoint { segment, point } => json!({
            "kind": "dead_point",
            "segment": [segment.u(), segment.v()],
            "point": point.iter().map(ToString::to_string).collect::<Vec<_>>(),
            "at": point.iter().map(Rational::to_f64).collect::<Vec<_>>(),
        }),
    }
}
