namespace BeaconAttraction.Benchmarks;

/// <summary>
/// The graph families of the tuning experiments, the ones behind the numbers in
/// docs/research/, built once per run (benchmarks run in one process) and frozen. The query
/// benchmarks and the performance report use the shared scenarios instead (<see cref="Scenario"/>);
/// these stay as they were, so those notes stay reproducible. Integer coordinates, no decimals; every family's coordinate spread stays below
/// 2^20, so 2D and 3D queries run in Int128. Built without validation, for speed: the
/// generators avoid the cases validation would reject where they can.
/// </summary>
internal static class TuningGraphs
{
    private static readonly Dictionary<(string, double), (FrozenGeometricGraph Graph, int Beacon)> _cache = [];

    /// <summary>
    /// The family's frozen graph and a beacon near its middle. At <paramref name="size"/> 1, the
    /// families have about 64,000 to 100,000 vertices (the line: 2,000). Built once per run.
    /// </summary>
    public static (FrozenGeometricGraph Graph, int Beacon) Frozen(string family, double size = 1.0)
    {
        lock (_cache)
        {
            if (!_cache.TryGetValue((family, size), out var entry))
            {
                var (graph, beacon) = Source(family, size);
                entry = (graph.ToFrozen(), beacon);
                _cache[(family, size)] = entry;
            }

            return entry;
        }
    }

    /// <summary>The family's mutable graph, built anew (for ToFrozen).</summary>
    public static (GeometricGraph Graph, int Beacon) Mutable(string family, double size = 1.0) => Source(family, size);

    private static (GeometricGraph Graph, int Beacon) Source(string family, double size) => family switch
    {
        "grid2d" => KingGrid2D((int)(300 * Math.Sqrt(size)), seed: 1),
        "grid3d" => Grid3D((int)(40 * Math.Cbrt(size))),
        "rgg-dense" => RandomGeometric((int)(100_000 * size), averageDegree: 10, seed: 2),
        "rgg-sparse" => RandomGeometric((int)(100_000 * size), averageDegree: 3, seed: 3),
        "cycle" => Cycle((int)(100_000 * size)),
        "line" => Line((int)(2_000 * size)),
        _ => throw new ArgumentException($"Unknown family '{family}'.", nameof(family)),
    };

    /// <summary>
    /// A side × side king's grid (each point joined to its 8 neighbors), spaced 10 apart, each
    /// point moved by up to 3 per axis. An edge with a point exactly inside it is left out (M2).
    /// The beacon is the center.
    /// </summary>
    private static (GeometricGraph, int) KingGrid2D(int side, int seed)
    {
        var random = new Random(seed);
        var g = new GeometricGraph(dimension: 2, decimals: 0, validate: false);
        var points = new long[side * side][];
        for (var id = 0; id < points.Length; id++)
        {
            points[id] = [((id % side) * 10L) + random.Next(-3, 4), ((id / side) * 10L) + random.Next(-3, 4)];
            g.AddVertex(points[id][0], points[id][1]);
        }

        for (var id = 0; id < points.Length; id++)
        {
            var (x, y) = (id % side, id / side);
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 1), (0, 1), (1, 1) })
            {
                var (nx, ny) = (x + dx, y + dy);
                if (nx < 0 || nx >= side || ny >= side)
                {
                    continue;
                }

                var other = (ny * side) + nx;
                if (!AnyNearbyInside(points, id, other, side))
                {
                    g.AddEdge(id, other);
                }
            }
        }

        return (g, ((side / 2) * side) + (side / 2));
    }

    /// <summary>Whether a point of the 3×3 cells around <paramref name="u"/> lies exactly inside the edge u–v.</summary>
    private static bool AnyNearbyInside(long[][] points, int u, int v, int side)
    {
        var (x, y) = (u % side, u / side);
        for (var dy = -1; dy <= 2; dy++)
        {
            for (var dx = -1; dx <= 2; dx++)
            {
                var (nx, ny) = (x + dx, y + dy);
                if (nx < 0 || ny < 0 || nx >= side || ny >= side)
                {
                    continue;
                }

                var w = (ny * side) + nx;
                if (w == u || w == v)
                {
                    continue;
                }

                var (uvX, uvY) = (points[v][0] - points[u][0], points[v][1] - points[u][1]);
                var (uwX, uwY) = (points[w][0] - points[u][0], points[w][1] - points[u][1]);
                var dot = (uvX * uwX) + (uvY * uwY);
                if ((uvX * uwY) - (uvY * uwX) == 0 && dot > 0 && dot < (uvX * uvX) + (uvY * uvY))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// A side³ grid with every point joined to its 26 neighbors, spaced 10 apart (no point lies
    /// inside an edge). Its vertices have more than 12 neighbors, so the cone k-d tree is used.
    /// The beacon is the center.
    /// </summary>
    private static (GeometricGraph, int) Grid3D(int side)
    {
        var g = new GeometricGraph(dimension: 3, decimals: 0, validate: false);
        for (var id = 0; id < side * side * side; id++)
        {
            g.AddVertex(id % side * 10, id / side % side * 10, id / (side * side) * 10);
        }

        for (var id = 0; id < side * side * side; id++)
        {
            var (x, y, z) = (id % side, id / side % side, id / (side * side));
            for (var dz = -1; dz <= 1; dz++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var (nx, ny, nz) = (x + dx, y + dy, z + dz);
                        var other = (nz * side * side) + (ny * side) + nx;
                        if (nx >= 0 && ny >= 0 && nz >= 0 && nx < side && ny < side && nz < side && other > id)
                        {
                            g.AddEdge(id, other);
                        }
                    }
                }
            }
        }

        var middle = side / 2;
        return (g, (middle * side * side) + (middle * side) + middle);
    }

    /// <summary>
    /// <paramref name="n"/> random points in [0, 10⁶]², each joined to every point within the
    /// radius that gives the average degree. Exact collinear triples are rare at this scale.
    /// The beacon is the point nearest the center.
    /// </summary>
    private static (GeometricGraph, int) RandomGeometric(int n, double averageDegree, int seed)
    {
        const int Extent = 1_000_000;
        var random = new Random(seed);
        var g = new GeometricGraph(dimension: 2, decimals: 0, validate: false);
        var points = new (long X, long Y)[n];
        var seen = new HashSet<(long, long)>();
        for (var i = 0; i < n; i++)
        {
            do
            {
                points[i] = (random.Next(Extent + 1), random.Next(Extent + 1));
            }
            while (!seen.Add(points[i]));

            g.AddVertex(points[i].X, points[i].Y);
        }

        // Expected degree = n·π·r²/Extent², so r = Extent·√(degree / (π·n)). Buckets of side r.
        var radius = Extent * Math.Sqrt(averageDegree / (Math.PI * n));
        var squaredRadius = radius * radius;
        var buckets = new Dictionary<(long, long), List<int>>();
        for (var i = 0; i < n; i++)
        {
            var key = ((long)(points[i].X / radius), (long)(points[i].Y / radius));
            if (!buckets.TryGetValue(key, out var list))
            {
                list = [];
                buckets[key] = list;
            }

            list.Add(i);
        }

        for (var i = 0; i < n; i++)
        {
            var (bx, by) = ((long)(points[i].X / radius), (long)(points[i].Y / radius));
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    if (!buckets.TryGetValue((bx + dx, by + dy), out var list))
                    {
                        continue;
                    }

                    foreach (var j in list)
                    {
                        var (ex, ey) = (points[j].X - points[i].X, points[j].Y - points[i].Y);
                        if (j > i && (ex * ex) + (ey * ey) <= squaredRadius)
                        {
                            g.AddEdge(i, j);
                        }
                    }
                }
            }
        }

        var center = Enumerable.Range(0, n).MinBy(i => Math.Abs(points[i].X - (Extent / 2)) + Math.Abs(points[i].Y - (Extent / 2)));
        return (g, center);
    }

    /// <summary>
    /// <paramref name="n"/> points on a circle of radius 10⁶, rounded to integers, each joined
    /// to the next: one long, narrow attracted tree. The beacon is vertex 0.
    /// </summary>
    private static (GeometricGraph, int) Cycle(int n)
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0, validate: false);
        for (var i = 0; i < n; i++)
        {
            var angle = 2 * Math.PI * i / n;
            g.AddVertex((decimal)Math.Round(1_000_000 * Math.Cos(angle)), (decimal)Math.Round(1_000_000 * Math.Sin(angle)));
        }

        for (var i = 0; i < n; i++)
        {
            g.AddEdge(i, (i + 1) % n);
        }

        return (g, 0);
    }

    /// <summary>
    /// <paramref name="n"/> points on the x axis, joined in order: every vertex is in the
    /// kernel, the kernel's worst case. The beacon is the middle one.
    /// </summary>
    private static (GeometricGraph, int) Line(int n)
    {
        var g = new GeometricGraph(dimension: 2, decimals: 0, validate: false);
        for (var i = 0; i < n; i++)
        {
            g.AddVertex(i * 10, 0);
        }

        for (var i = 1; i < n; i++)
        {
            g.AddEdge(i - 1, i);
        }

        return (g, n / 2);
    }
}
