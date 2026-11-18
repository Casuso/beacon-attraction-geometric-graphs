using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.AttractionCompute;

/// <summary>The greedy step, written once for <see cref="Int128"/> and <see cref="BigInteger"/>.</summary>
/// <remarks>
/// Not thread-safe: <see cref="From"/> reuses scratch vectors. Use one instance per thread
/// (for example through <c>Parallel.For</c>'s per-thread initializer).
/// </remarks>
internal sealed class GreedyStep<T>
    where T : IBinaryInteger<T>
{
    private readonly IGraphView _graph;
    private readonly T[] _g;
    private readonly T[] _r;
    private readonly T[] _best;

    public GreedyStep(IGraphView graph)
    {
        _graph = graph;
        _g = new T[graph.Dimension];
        _r = new T[graph.Dimension];
        _best = new T[graph.Dimension];
    }

    /// <summary>
    /// R1–R3 and P1–P3 at vertex <paramref name="u"/> under <paramref name="beacon"/>: the
    /// steepest direction among those that decrease the distance, a tie, or none; then P3 on
    /// the chosen edge.
    /// </summary>
    public Step From(int u, int beacon)
    {
        if (u == beacon)
        {
            return Step.Of(StepKind.AtBeacon);
        }

        var d = _graph.Dimension;
        var pu = _graph.ScaledCoordinates(u);
        var pb = _graph.ScaledCoordinates(beacon);
        for (var i = 0; i < d; i++)
        {
            _g[i] = checked(T.CreateTruncating(pb[i]) - T.CreateTruncating(pu[i]));
        }

        var best = -1;
        var bestDot = T.Zero;
        var tie = false;
        foreach (var v in _graph.NeighborSpan(u))
        {
            var pv = _graph.ScaledCoordinates(v);
            for (var i = 0; i < d; i++)
            {
                _r[i] = checked(T.CreateTruncating(pv[i]) - T.CreateTruncating(pu[i]));
            }

            var dot = Predicates.Dot<T>(_r, _g);
            if (dot <= T.Zero)
            {
                continue;   // P1: this direction does not decrease the distance
            }

            var steeper = best < 0 ? 1 : Compare();
            if (steeper > 0)
            {
                best = v;
                bestDot = dot;
                tie = false;
                _r.CopyTo(_best, 0);
            }
            else if (steeper == 0)
            {
                tie = true;   // P2 is a strict weak order: a later, steeper edge clears it
            }
        }

        if (best < 0)
        {
            return Step.Of(StepKind.NoDescent);
        }

        if (tie)
        {
            return Step.Of(StepKind.Tie);
        }

        // P3 on the chosen edge: n = (b − u)·(v − u) is the r·g of P1, m = |v − u|².
        // P1 gave n > 0, so P3 is Interior or ReachV, never ReachU.
        var m = Predicates.Dot<T>(_best, _best);
        if (Predicates.P3(bestDot, m) == P3Region.Interior)
        {
            return new Step(StepKind.DeadPoint, best);   // it stops inside the edge
        }

        return new Step(StepKind.Moves, best);           // it reaches the neighbor
    }

    // P2 between the current direction _r and the best so far: positive when _r is steeper.
    private int Compare() => _graph.Dimension == 2
        ? Predicates.P2Tangent(_r[0], _r[1], _best[0], _best[1], _g[0], _g[1])
        : Predicates.P2Cosine<T>(_r, _best, _g);
}
