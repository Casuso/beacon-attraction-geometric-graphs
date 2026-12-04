# Beacon attraction in geometric graphs

[![C#](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/dotnet.yml/badge.svg)](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/dotnet.yml)
[![Python](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/python.yml/badge.svg)](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/python.yml)
[![Rust](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/rust.yml/badge.svg)](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/rust.yml)
[![Site](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/site.yml/badge.svg)](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/site.yml)
[![Repository](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/repository.yml/badge.svg)](https://github.com/Casuso/beacon-attraction-geometric-graphs/actions/workflows/repository.yml)
[![NuGet](https://img.shields.io/nuget/v/BeaconAttraction)](https://www.nuget.org/packages/BeaconAttraction)
[![PyPI](https://img.shields.io/pypi/v/beacon-attraction)](https://pypi.org/project/beacon-attraction/)
[![crates.io](https://img.shields.io/crates/v/beacon-attraction)](https://crates.io/crates/beacon-attraction)

Put a beacon on a vertex of a geometric graph. An object at any other vertex moves along the
edge that brings it closer to the beacon fastest, and keeps moving while its distance shrinks;
it has no memory and no momentum. It reaches the beacon, or it stops: at a vertex, or inside an
edge. This repository computes where every object ends, the vertices a beacon attracts, the
kernel and covers, with every decision made exactly, in C#, Python and Rust.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/playground-dark.png">
  <img alt="The web playground: a graph of nine vertices with the beacon at vertex 0. Vertices 3 and 8 reach it; 1, 2, 4 and 5 stop at the dead vertex 1; 6 and 7 stop inside the edge from 6 to 8, at the dead point (40/17, 160/17)." src="docs/images/playground-light.png">
</picture>

**Try it:** draw a graph and watch it in the
[playground](https://casuso.github.io/beacon-attraction-geometric-graphs/playground/), or
work the predicates by hand in the
[explainer](https://casuso.github.io/beacon-attraction-geometric-graphs/explainer/attraction-predicates.html).

## The model in brief

- **The step.** From a vertex, the object takes the edge whose direction makes its distance
  to the beacon shrink fastest. On that edge it keeps going while the distance shrinks.
- **Three ends.** It reaches the beacon (the vertex is *attracted*); it stops at a vertex
  where two edges are equally steep or none descends (a *dead vertex*); or it stops inside an
  edge, at the edge's point closest to the beacon (a *dead point*).
- **Sets.** A beacon's *attracted set*; the *kernel*, the vertices that attract every vertex
  on their own; a *cover*, a set of beacons that together attract every vertex.
- **Exact.** Coordinates are decimals with a fixed number of digits, and every decision is
  made with integers. Ties are real: no tolerances, no epsilons.
- **Graphs** are undirected or directed, in any dimension.

The specification is [docs/MODEL.md](docs/MODEL.md): the rules, the exact predicates and the
algorithms.

## Three libraries

| Language | Package | Install | API |
|---|---|---|---|
| C# (.NET 10) | [`BeaconAttraction`](https://www.nuget.org/packages/BeaconAttraction) | `dotnet add package BeaconAttraction` | [README](dotnet/README.md), [design](docs/CSHARP-API.md) |
| Python 3.14, pure | [`beacon-attraction`](https://pypi.org/project/beacon-attraction/) | `pip install beacon-attraction` | [README](python/README.md), [design](docs/PYTHON-API.md) |
| Rust | [`beacon-attraction`](https://crates.io/crates/beacon-attraction) | `cargo add beacon-attraction` | [README](rust/README.md), [design](docs/RUST-API.md) |

## An example

![A graph of five vertices: beacon 0 attracts 1 and 3; the objects at 2 and 4 slide toward each other along their edge and stop at the dead point (28/5, 11/5).](docs/images/readme-example.svg)

In Python; the same example is in the [C#](dotnet/README.md) and [Rust](rust/README.md)
READMEs.

```pycon
>>> from beacon_attraction import GeometricGraph
>>> graph = GeometricGraph.from_points(
...     [(2, 4), (8, 4), (5, 1), (7, 6), (7, 5)],  # vertices 0 to 4
...     [(0, 1), (0, 3), (1, 3), (1, 4), (2, 4)],  # edges
...     decimals=0,
... )
>>> graph.attraction_beacon_tree(0).vertices  # the vertices beacon 0 attracts
(0, 1, 3)
>>> end = graph.attraction_path(0, 4).end  # where the object at 4 stops
>>> end.segment, end.point
((2, 4), (Fraction(28, 5), Fraction(11, 5)))
>>> graph.kernel()  # no single beacon attracts every vertex
()
>>> cover = graph.minimum_cover()  # but two do, and no fewer can
>>> cover.beacons, cover.is_optimal
((1, 4), True)
```

## One behavior, three implementations

The three libraries answer the same questions with the same exact predicates, and the same
language-neutral suite, [conformance/](conformance/README.md), checks every one of them:
predicates, validation, attraction, components, kernels and covers, as JSON cases that a
Python reference generates. Property tests in each language check the definitions on random
graphs. Measured costs, on graphs up to a million vertices, are in
[docs/PERFORMANCE.md](docs/PERFORMANCE.md).

## The repository

| Folder | Holds |
|---|---|
| [docs/](docs/) | the model, the API designs, performance, the explainer, research notes |
| [conformance/](conformance/) | the language-neutral test suite |
| [dotnet/](dotnet/), [python/](python/), [rust/](rust/) | the three libraries, with their tests and benchmarks |
| [web/](web/README.md) | the playground: a static page over the Rust crate in WebAssembly |
| [tools/](tools/) | the generators of the conformance cases and of the benchmark scenarios |
| [scenarios/](scenarios/README.md) | the benchmark scenarios' catalog (the graphs are generated) |

## Background

The model comes from the author's MSc thesis, supervised by Dr. Jorge Urrutia Galicia
(Instituto de Matemáticas, UNAM):

> Leandro Casuso Montero. [*Cobertura por Beacons en Gráficas
> Geométricas*](https://ru.dgb.unam.mx/items/b44ba5a9-7e0f-4080-9e20-f588691a2391). Master's
> thesis, Posgrado en Ciencia e Ingeniería de la Computación, Universidad Nacional Autónoma de
> México, August 2017. In Spanish.

<details>
<summary>BibTeX</summary>

```bibtex
@mastersthesis{casuso2017beacons,
  author = {Leandro Casuso Montero},
  title  = {Cobertura por Beacons en Gr{\'a}ficas Geom{\'e}tricas},
  school = {Universidad Nacional Aut{\'o}noma de M{\'e}xico},
  year   = {2017},
  month  = aug,
  type   = {Master's thesis},
  url    = {https://ru.dgb.unam.mx/items/b44ba5a9-7e0f-4080-9e20-f588691a2391},
  note   = {Tutor: Dr. Jorge Urrutia Galicia, Instituto de Matem{\'a}ticas, UNAM. In Spanish.}
}
```

</details>

The library restates the model with vector algebra and extends it: directed graphs, exact
predicates, the greedy cover. [docs/MODEL.md](docs/MODEL.md), section 10, maps the two.

## Citing

To cite the software, use GitHub's "Cite this repository" button, which reads
[CITATION.cff](CITATION.cff).

## License

[MIT](LICENSE).
