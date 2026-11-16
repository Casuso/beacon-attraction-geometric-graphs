using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Attraction;

/// <summary>The outcome of one greedy step from a vertex (MODEL.md §4, §5).</summary>
internal enum StepKind : byte
{
    /// <summary>Not computed yet (a cache slot).</summary>
    Unknown,

    /// <summary>The vertex is the beacon (R7).</summary>
    AtBeacon,

    /// <summary>The object moves along the steepest edge and reaches <see cref="Step.Next"/>.</summary>
    Moves,

    /// <summary>Two steepest directions tie (R2).</summary>
    Tie,

    /// <summary>No direction decreases the distance (R3).</summary>
    NoDescent,

    /// <summary>The object leaves along the edge to <see cref="Step.Next"/> and stops inside it (P3).</summary>
    DeadPoint,
}

/// <summary>One greedy step: what happens to an object at a vertex.</summary>
/// <param name="Kind">The outcome.</param>
/// <param name="Next">The chosen neighbor (for <see cref="StepKind.Moves"/> and <see cref="StepKind.DeadPoint"/>), or -1.</param>
internal readonly record struct Step(StepKind Kind, int Next)
{
    public static Step Of(StepKind kind) => new(kind, -1);
}

/// <summary>The greedy step, written once for <see cref="Int128"/> and <see cref="BigInteger"/>.</summary>
internal sealed class GreedyStep<T>
    where T : IBinaryInteger<T>
{
    private readonly IGraphView _graph;
    private readonly int _beacon;
    private readonly T[] _g;
    private readonly T[] _r;
    private readonly T[] _best;

    public GreedyStep(IGraphView graph, int beacon)
    {
        _graph = graph;
        _beacon = beacon;
        _g = new T[graph.Dimension];
        _r = new T[graph.Dimension];
        _best = new T[graph.Dimension];
    }

    /// <summary>
    /// R1–R3 and P1–P3 at vertex <paramref name="v"/>: the steepest direction among those that
    /// decrease the distance, a tie, or none; then P3 on the chosen edge.
    /// </summary>
    public Step From(int v)
    {
        if (v == _beacon)
        {
            return Step.Of(StepKind.AtBeacon);
        }

        var d = _graph.Dimension;
        var pv = _graph.Position(v);
        var pb = _graph.Position(_beacon);
        for (var i = 0; i < d; i++)
        {
            _g[i] = checked(T.CreateTruncating(pb[i]) - T.CreateTruncating(pv[i]));
        }

        var best = -1;
        var bestDot = T.Zero;
        var tie = false;
        foreach (var w in _graph.NeighborSpan(v))
        {
            var pw = _graph.Position(w);
            for (var i = 0; i < d; i++)
            {
                _r[i] = checked(T.CreateTruncating(pw[i]) - T.CreateTruncating(pv[i]));
            }

            var dot = Predicates.Dot<T>(_r, _g);
            if (dot <= T.Zero)
            {
                continue;   // P1: this direction does not decrease the distance
            }

            var steeper = best < 0 ? 1 : Compare();
            if (steeper > 0)
            {
                best = w;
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

        // P3 on the chosen edge: n = (b − v)·(w − v) is the r·g of P1, m = |w − v|².
        var m = Predicates.Dot<T>(_best, _best);
        return new Step(Predicates.P3(bestDot, m) == P3Region.ReachV ? StepKind.Moves : StepKind.DeadPoint, best);
    }

    // P2 between the current direction _r and the best so far: positive when _r is steeper.
    private int Compare() => _graph.Dimension == 2
        ? Predicates.P2Tangent(_r[0], _r[1], _best[0], _best[1], _g[0], _g[1])
        : Predicates.P2Cosine<T>(_r, _best, _g);
}
