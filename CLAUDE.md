# CLAUDE.md

Guidance for working in this repository.

## Project

A library for **beacon attraction in geometric graphs**: attracted sets, kernels and
(later) coverage, based on the author's MSc thesis (UNAM, 2017). The thesis is written in
Spanish. **Everything in this repository is in English**: code, docs, comments, commits,
and discussion.

- Specification: [`docs/MODEL.md`](docs/MODEL.md). It is the source of truth for behavior.
- Roadmap: [`PLAN.md`](PLAN.md). Open questions: [`TODO.md`](TODO.md).
- Implementations: `dotnet/` (C#, first), `python/` (later), `rust/` (optional).

## Working rules

- **Discuss before coding.** Each phase in `PLAN.md` starts with a design discussion. Do not
  write implementation code until the relevant design is agreed.
- **Spec first.** A change in behavior is made in `docs/MODEL.md` first, then in code.
- **Exactness.** Never use `float`/`double` in a predicate or decision. All decisions use
  the exact integer predicates P1–P3 (MODEL.md §5, §8).
- **Ties are real.** Never introduce tolerances or epsilons in decisions.
- **Conformance.** Every new behavior gets a language-neutral case in `conformance/`.
- **Thesis source.** The thesis LaTeX folder is the author's only copy: read it, never
  modify it. Its local path is in `CLAUDE.local.md` (not committed).
- **Explaining math.** The author prefers small worked examples with concrete numbers,
  and visuals where they help.

## C# conventions (to be completed in Phase 1)

- Coordinates stored as `Int128` (`value × 10^k`, fixed `k` per graph).
- Predicates are generic over `IBinaryInteger<T>`. Each evaluation uses `Int128` when the
  bit-length bound allows it, otherwise `BigInteger`.
- The `Int128` path uses `checked` arithmetic.
- Build, test and benchmark commands: to be added when the projects exist.
