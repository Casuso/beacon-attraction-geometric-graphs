using System.Numerics;
using BeaconAttraction.Indexes;
using BenchmarkDotNet.Attributes;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// One steepest step from a vertex of a given degree, by each neighbor index, in Int128 or
/// BigInteger (<typeparamref name="T"/>): the average over 256 beacons in random directions.
/// The linear scan and the index see the same graph, so their times compare directly. Used to
/// choose the degree below which an index scans instead of searching, and the cone k-d tree's
/// leaf size. The BigInteger graphs have the same directions as the Int128 ones, scaled just
/// past the Int128 bound (<see cref="HubGraph"/>).
/// </summary>
/// <typeparam name="T">The arithmetic of the steps.</typeparam>
[GenericTypeArguments(typeof(Int128))]
[GenericTypeArguments(typeof(BigInteger))]
public class NeighborSearchBenchmarks<T>
    where T : IBinaryInteger<T>
{
    private const int Beacons = 256;

    private NeighborSearch<T>[] _searches = [];

    [ParamsSource(nameof(Cases))]
    public SearchCase Case { get; set; } = new(2, 2, "Linear", 0);

    /// <summary>
    /// 2D: the circular index around its crossover. 3D–6D: the cone k-d tree with leaves of 4
    /// and 8 around its crossover (where the linear scan is timed too), then at large degrees.
    /// </summary>
    public IEnumerable<SearchCase> Cases()
    {
        foreach (var degree in new[] { 2, 3, 4, 5, 6, 8, 12, 16, 32 })
        {
            yield return new(2, degree, "Linear", 0);
            yield return new(2, degree, "Circular", 0);
        }

        var nearCrossover = new Dictionary<int, int[]>
        {
            [3] = [8, 10, 12, 14, 16, 24],
            [4] = [16, 20, 24, 28, 32, 40],
            [5] = [24, 32, 40, 48, 56, 64],
            [6] = [40, 48, 56, 64, 80, 96],
        };
        foreach (var (dimension, degrees) in nearCrossover)
        {
            foreach (var degree in degrees.Concat([256, 1024]))
            {
                if (degree <= 96)
                {
                    yield return new(dimension, degree, "Linear", 0);
                }

                yield return new(dimension, degree, "KDTree", 4);
                yield return new(dimension, degree, "KDTree", 8);
            }
        }
    }

    [GlobalSetup]
    public void Setup()
    {
        var bigInteger = typeof(T) == typeof(BigInteger);
        var graph = new HubGraph(Case.Dimension, Case.Degree, Beacons, seed: (Case.Dimension * 10_007) + Case.Degree, bigInteger);
        graph.UseIndex(Case.Index, Case.LeafSize);
        _searches = [.. Enumerable.Range(graph.FirstBeacon, Beacons).Select(b => graph.NeighborIndex.CreateSearch<T>(b))];
    }

    [Benchmark(OperationsPerInvoke = Beacons)]
    public int Step()
    {
        var sum = 0;
        foreach (var search in _searches)
        {
            sum += search.Steepest(0).Next;
        }

        return sum;
    }

    /// <summary>One benchmark case: the graph's dimension, the hub's degree, the index and its leaf size.</summary>
    public sealed record SearchCase(int Dimension, int Degree, string Index, int LeafSize)
    {
        public override string ToString() => $"{Dimension}D {Degree} {(Index == "KDTree" ? $"K{LeafSize}" : Index)}";
    }
}
