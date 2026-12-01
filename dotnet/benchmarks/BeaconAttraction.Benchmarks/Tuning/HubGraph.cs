using BeaconAttraction.Indexes;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// A graph for timing steps from one vertex: the hub (vertex 0, at the origin) joined to
/// <c>degree</c> neighbors in random directions, and isolated beacons farther out. The
/// benchmark chooses its neighbor index. Coordinates stay small, so queries run in Int128,
/// unless the graph is made for BigInteger.
/// </summary>
internal sealed class HubGraph : IGraphView
{
    private readonly Int128[] _coords;
    private readonly int[] _start;
    private readonly int[] _neighbors;
    private NeighborIndex? _index;

    /// <param name="dimension">The graph's dimension.</param>
    /// <param name="degree">The hub's number of neighbors.</param>
    /// <param name="beacons">The number of beacons.</param>
    /// <param name="seed">The seed of the random directions.</param>
    /// <param name="bigInteger">
    /// Scales the same points just past the Int128 bound of the dimension (MODEL.md §8.2), so
    /// queries run in BigInteger: coordinate differences of about 2^34 in 2D and 2^22 from 3D,
    /// the smallest graphs that need it.
    /// </param>
    public HubGraph(int dimension, int degree, int beacons, int seed, bool bigInteger = false)
    {
        Dimension = dimension;
        var random = new Random(seed);
        var points = new List<Int128[]> { new Int128[dimension] };
        for (var k = 0; k < degree; k++)
        {
            points.Add(RandomPoint(random, dimension, radius: 1000));
        }

        for (var k = 0; k < beacons; k++)
        {
            points.Add(RandomPoint(random, dimension, radius: 4000));
        }

        var scale = (Int128)1;
        if (bigInteger)
        {
            scale = dimension == 2 ? 1 << 21 : 1 << 9;
        }

        _coords = [.. points.SelectMany(p => p).Select(x => x * scale)];

        // The arithmetic the library would choose for these coordinates.
        var largestDifference = Enumerable.Range(0, dimension)
            .Max(axis => points.Max(p => p[axis]) - points.Min(p => p[axis])) * scale;
        QueryArithmetic = ArithmeticBounds.Choose(ArithmeticBounds.BitLength(largestDifference), dimension, reference: false);
        if ((QueryArithmetic == ArithmeticPath.BigInteger) != bigInteger)
        {
            throw new InvalidOperationException($"The hub graph runs in {QueryArithmetic}, not the arithmetic asked for.");
        }

        // The hub's run lists its neighbors; each neighbor's run lists the hub; beacons have none.
        _start = new int[points.Count + 1];
        _start[1] = degree;
        for (var v = 1; v < points.Count; v++)
        {
            _start[v + 1] = _start[v] + (v <= degree ? 1 : 0);
        }

        _neighbors = [.. Enumerable.Range(1, degree), .. Enumerable.Repeat(0, degree)];
        FirstBeacon = degree + 1;
    }

    public int Dimension { get; }

    public int VertexCount => _start.Length - 1;

    public GraphKind Kind => GraphKind.Undirected;

    public Precision Precision { get; } = Precision.Create(0);

    public ArithmeticPath QueryArithmetic { get; }

    public NeighborIndex NeighborIndex => _index ?? throw new InvalidOperationException("Call UseIndex first.");

    public ReadOnlyMemory<int> VerticesByOutDegree() => this.SortByOutDegree([.. Enumerable.Range(0, VertexCount)]);

    public ComponentTable? KeptComponents => null;

    public ComponentTable Components() => new(this);

    /// <summary>The first beacon; the beacons are the last vertices.</summary>
    public int FirstBeacon { get; }

    /// <summary>
    /// Builds the index: <c>Linear</c>, <c>Circular</c> (2D) or <c>KDTree</c> with the given
    /// leaf size. The circular index and the tree never scan (scan out-degree 0), so the benchmark
    /// times their structures against the linear scan at every degree.
    /// </summary>
    public void UseIndex(string kind, int leafSize)
    {
        _index = kind switch
        {
            "Linear" => new LinearIndex(this),
            "Circular" => CircularIndex.Build(this, _neighbors, _start, scanOutDegree: 0),
            "KDTree" => KDTreeIndex.Build(this, _neighbors, _start, scanOutDegree: 0, leafSize),
            _ => throw new ArgumentException($"Unknown index '{kind}'.", nameof(kind)),
        };
    }

    public ReadOnlySpan<Int128> ScaledCoordinates(int vertex) => _coords.AsSpan(vertex * Dimension, Dimension);

    public ReadOnlySpan<int> OutNeighborSpan(int vertex) => _neighbors.AsSpan(_start[vertex], _start[vertex + 1] - _start[vertex]);

    public ReadOnlySpan<int> InNeighborSpan(int vertex) => OutNeighborSpan(vertex);

    /// <summary>A nonzero integer point, uniform in the ball of the given radius (so its direction is uniform).</summary>
    private static Int128[] RandomPoint(Random random, int dimension, int radius)
    {
        while (true)
        {
            var p = new Int128[dimension];
            long squaredLength = 0;
            for (var i = 0; i < dimension; i++)
            {
                var x = random.Next(-radius, radius + 1);
                p[i] = x;
                squaredLength += (long)x * x;
            }

            if (squaredLength > 0 && squaredLength <= (long)radius * radius)
            {
                return p;
            }
        }
    }
}
