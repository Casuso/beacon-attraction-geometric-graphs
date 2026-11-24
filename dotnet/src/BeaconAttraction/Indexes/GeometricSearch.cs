using System.Diagnostics;
using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Indexes;

/// <summary>
/// A search that computes each steepest step (MODEL.md §4, §5) from the coordinates, written
/// once for <see cref="Int128"/> and <see cref="BigInteger"/>. Each index's search writes
/// only <see cref="FindSteepest"/>: a walk over its structure that calls
/// <see cref="Consider"/> on every neighbor that can be the steepest. The selection (P1, P2,
/// ties) and P3 are here.
/// </summary>
/// <remarks>
/// Not thread-safe: it keeps the steepest neighbor so far and reuses scratch vectors. Use one
/// per thread (for example through <c>Parallel.For</c>'s per-thread initializer).
/// </remarks>
internal abstract class GeometricSearch<T> : NeighborSearch<T>
    where T : IBinaryInteger<T>
{
    private readonly T[] _ub;          // b − u, for the current step

    // The current vertex to find a step from.
    private int _u;                    // the vertex of the current step
    private bool _inStep;              // Debug check: a step is not re-entered or shared
    private readonly T[] _uv;          // v − u, for the neighbor being considered

    // The steepest neighbor so far, with its numbers, each measured once (MODEL.md §5).
    private int _steepest;             // -1 while no neighbor descends
    private bool _steepestTie;         // another neighbor is exactly as steep
    private T _steepestDot = T.Zero;   // uv·ub: P1, P2, and P3's n
    private T _steepestTerm = T.Zero;  // P2's second number: |uv × ub| (2D) or |uv|²
    private T _steepestSquaredLength = T.Zero;   // |uv|²: P3's m

    protected GeometricSearch(IGraphView graph, int beacon)
        : base(beacon)
    {
        Graph = graph;
        _ub = new T[graph.Dimension];
        _uv = new T[graph.Dimension];
    }

    protected IGraphView Graph { get; }

    /// <summary>The direction <c>ub = b − u</c> of the current step.</summary>
    protected ReadOnlySpan<T> UB => _ub;

    /// <summary>Whether a neighbor considered so far descends (passes P1), so there is a steepest one.</summary>
    protected bool HasSteepest => _steepest >= 0;

    /// <summary><c>uv·ub</c> for the steepest neighbor <c>v</c> so far. Read it only when <see cref="HasSteepest"/>.</summary>
    protected T SteepestDot => _steepestDot;

    /// <summary><c>|uv|²</c> for the steepest neighbor <c>v</c> so far. Read it only when <see cref="HasSteepest"/>.</summary>
    protected T SteepestSquaredLength => _steepestSquaredLength;

    /// <summary>
    /// R1–R3 and P1–P3 at vertex <paramref name="u"/>: the steepest neighbor, a tie, or none;
    /// then P3 toward the chosen neighbor. Sealed: every geometric search decides the same
    /// way, and differs only in <see cref="FindSteepest"/>.
    /// </summary>
    public sealed override Step Steepest(int u)
    {
        if (u == Beacon)
        {
            return Step.Of(StepKind.AtBeacon);
        }

        Debug.Assert(!_inStep, "A search serves one thread, and FindSteepest must not call Steepest.");
        _inStep = true;
        _u = u;
        Direction(u, Beacon, _ub);
        _steepest = -1;
        _steepestTie = false;
        FindSteepest(u);
        _inStep = false;

        if (_steepest < 0)
        {
            return Step.Of(StepKind.NoDescent);
        }

        if (_steepestTie)
        {
            return Step.Of(StepKind.Tie);
        }

        // P3 toward the chosen neighbor: n = ub·uv is the dot product of P1, m = |uv|².
        // P1 gave n > 0, so P3 is Interior or ReachV, never ReachU.
        if (Predicates.P3(_steepestDot, _steepestSquaredLength) == P3Region.Interior)
        {
            return new Step(StepKind.DeadPoint, _steepest);   // it stops inside the segment
        }

        return new Step(StepKind.Moves, _steepest);           // it reaches the neighbor
    }

    /// <summary>
    /// The walk of the index: calls <see cref="Consider"/> on every neighbor of
    /// <paramref name="u"/> that can be the steepest (at least those). <see cref="UB"/>
    /// holds <c>ub</c>.
    /// </summary>
    protected abstract void FindSteepest(int u);

    /// <summary>
    /// Offers neighbor <paramref name="v"/> of the current vertex: P1, then P2 against the
    /// steepest so far, with ties (R2). The order of the offers does not matter, and a
    /// neighbor may be offered more than once. Returns whether <paramref name="v"/> is now the
    /// steepest so far.
    /// </summary>
    protected bool Consider(int v)
    {
        Debug.Assert(_inStep, "Consider is called only from FindSteepest.");
        if (v == _steepest)
        {
            return false;   // already the steepest: comparing it with itself would look like a tie
        }

        Direction(_u, v, _uv);
        var dot = VectorMath.Dot(_uv, _ub);

        if (!Predicates.P1(dot))
        {
            return false;   // moving toward v does not decrease the distance
        }

        // P2's second number: |uv × ub| for the tangent form (2D), |uv|² for the cosine form.
        var term = Graph.Dimension == 2
            ? T.Abs(VectorMath.Cross(_uv[0], _uv[1], _ub[0], _ub[1]))
            : VectorMath.Dot(_uv, _uv);

        if (_steepest >= 0)
        {
            var steeper = Graph.Dimension == 2
                ? Predicates.P2Tangent(dot, term, _steepestDot, _steepestTerm)
                : Predicates.P2Cosine(dot, term, _steepestDot, _steepestTerm);

            if (steeper < 0)
            {
                return false;   // less steep than the steepest so far
            }

            if (steeper == 0)
            {
                _steepestTie = true;   // a tie, unless a later, steeper neighbor clears it (P2 is a strict weak order)
                return false;
            }
        }

        // V is the steepest so far.
        _steepest = v;
        _steepestTie = false;
        _steepestDot = dot;
        _steepestTerm = term;
        _steepestSquaredLength = Graph.Dimension == 2 ? VectorMath.Dot(_uv, _uv) : term;
        return true;
    }

    /// <summary>Writes the direction <c>uv = v − u</c> into <paramref name="into"/>.</summary>
    protected void Direction(int u, int v, Span<T> into)
    {
        VectorMath.Direction(Graph.ScaledCoordinates(u), Graph.ScaledCoordinates(v), into);
    }
}
