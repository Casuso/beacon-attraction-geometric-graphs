using System.Numerics;
using BeaconAttraction.Numerics;
using BeaconAttraction.Parallelism;

namespace BeaconAttraction.Indexes;

/// <summary>
/// Every steepest step, computed once (MODEL.md §7, "Precomputed"): for each beacon, a row
/// with the step of every vertex toward it, found by the index the graph would use otherwise.
/// A step is then a lookup. It holds <c>V²</c> steps of 4 bytes each.
/// </summary>
/// <remarks>
/// A step is stored as one <see cref="int"/>: the next vertex (≥ 0) for a move; −1 at the
/// beacon, −2 a tie, −3 no descent; <c>−4 − next</c> for a dead point on the edge to
/// <c>next</c>. One array per row keeps each array far below .NET's limit (about 2³¹
/// entries) and lets the rows be built in parallel.
/// </remarks>
internal sealed class PrecomputedIndex : NeighborIndex
{
    /// <summary>
    /// The rows are built in parallel from this many: each row costs <c>V</c> steps, so 16
    /// rows of a 16-vertex graph are already 256 steps, about twice a parallel loop's start.
    /// </summary>
    private const int MinParallelRows = 16;

    /// <summary>A threshold no loop reaches: the loop always runs sequentially.</summary>
    private const int Never = int.MaxValue;

    private const int AtBeaconCode = -1;
    private const int TieCode = -2;
    private const int NoDescentCode = -3;
    private const int DeadPointCode = -4;   // minus the next vertex

    private readonly int[][] _stepsByBeacon;   // _stepsByBeacon[b][u]: the step of u toward b, encoded
    private readonly ParallelThresholds _thresholds;

    private PrecomputedIndex(IGraphView graph, int[][] stepsByBeacon, ParallelThresholds thresholds)
        : base(graph)
    {
        _stepsByBeacon = stepsByBeacon;
        _thresholds = thresholds;
    }

    /// <summary>
    /// The thresholds for steps that are lookups, measured on graphs of 1,728 to 16,129 vertices
    /// (docs/research/precomputed-index.md). The forest's steps and <c>IsInKernel</c>'s witnesses
    /// never go parallel: a lookup costs a few nanoseconds, and their parallel loops were
    /// slower at every size measured. The kernel's candidates go parallel from 64, as with
    /// computed steps: each one can cost thousands of lookups.
    /// </summary>
    public static ParallelThresholds DefaultThresholds { get; } =
        new(StepLoop: Never, TreeLevel: 256, KernelLoop: 64, SequentialWitnesses: Never);

    public override ParallelThresholds Thresholds => _thresholds;

    public override bool StoresSteps => true;

    public override NeighborSearch<T> CreateSearch<T>(int beacon) => new PrecomputedSearch<T>(beacon, _stepsByBeacon[beacon]);

    /// <summary>
    /// Computes every step of <paramref name="graph"/> with <paramref name="computed"/>, one
    /// row per beacon, in parallel when <paramref name="parallel"/> is given.
    /// <paramref name="thresholds"/> replaces <see cref="DefaultThresholds"/> (for benchmarks).
    /// </summary>
    public static PrecomputedIndex Build(
        IGraphView graph, NeighborIndex computed, ParallelThresholds? thresholds = null, ParallelOptions? parallel = null)
    {
        var stepsByBeacon = new int[graph.VertexCount][];
        if (graph.QueryArithmetic == ArithmeticPath.BigInteger)
        {
            FillRows<BigInteger>(computed, stepsByBeacon, parallel);
        }
        else
        {
            FillRows<Int128>(computed, stepsByBeacon, parallel);
        }

        return new PrecomputedIndex(graph, stepsByBeacon, thresholds ?? DefaultThresholds);
    }

    /// <summary>The step as stored in a row.</summary>
    public static int Encode(Step step) => step.Kind switch
    {
        StepKind.Moves => step.Next,
        StepKind.AtBeacon => AtBeaconCode,
        StepKind.Tie => TieCode,
        StepKind.NoDescent => NoDescentCode,
        StepKind.DeadPoint => DeadPointCode - step.Next,
        _ => throw new ArgumentOutOfRangeException(nameof(step), step.Kind, "Unknown step kind."),
    };

    /// <summary>The step a row stores as <paramref name="code"/>.</summary>
    public static Step Decode(int code)
    {
        if (code <= DeadPointCode)
        {
            return new Step(StepKind.DeadPoint, DeadPointCode - code);
        }

        if (code < 0)
        {
            return Step.Of(code switch
            {
                AtBeaconCode => StepKind.AtBeacon,
                TieCode => StepKind.Tie,
                _ => StepKind.NoDescent,
            });
        }

        return new Step(StepKind.Moves, code);
    }

    private static void FillRows<T>(NeighborIndex computed, int[][] stepsByBeacon, ParallelOptions? parallel)
        where T : IBinaryInteger<T>
    {
        ParallelLoop.For(
            stepsByBeacon.Length,
            parallel,
            b =>
            {
                var search = computed.CreateSearch<T>(b);
                var row = new int[stepsByBeacon.Length];
                for (var u = 0; u < row.Length; u++)
                {
                    row[u] = Encode(search.Steepest(u));
                }

                stepsByBeacon[b] = row;
            },
            MinParallelRows);
    }
}
