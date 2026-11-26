using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Random graphs on a grid (MODEL.md §6, "Cover"; §9): the minimum cover attracts every vertex
/// and is minimum, checked against a brute force over sets of beacons; the greedy cover attracts
/// every vertex, keeps no redundant beacon, and is no smaller than the minimum; every form of a
/// graph gives the same covers. The small graphs are mostly decided by the reductions; the
/// medium ones often need the search.
/// </summary>
public class CoverProperties
{
    private const long Iterations = 400;
    private const long MediumIterations = 200;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void MinimumCover_IsMinimum(int dimension)
    {
        RandomGraphs.Undirected(dimension).Sample(CoverIsMinimum, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void MinimumCover_IsMinimum_Directed(int dimension)
    {
        RandomGraphs.Directed(dimension).Sample(CoverIsMinimum, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void MinimumCover_IsMinimum_OnMediumGraphs(int dimension)
    {
        RandomGraphs.Medium(dimension).Sample(CoverIsMinimum, iter: MediumIterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void MinimumCover_IsMinimum_OnMediumDirectedGraphs(int dimension)
    {
        Gen.Select(RandomGraphs.Medium(dimension), Gen.Int).Sample(
            (g, seed) => CoverIsMinimum(RandomGraphs.WithoutSomeArcs(g.ToDirected(), seed, chance: 0.3)),
            iter: MediumIterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryFormOfTheGraph_GivesTheSameMinimumCover(int dimension)
    {
        RandomGraphs.Medium(dimension).Sample(g =>
        {
            var cover = g.MinimumCover().Beacons;
            Assert.Equal(cover, g.ToFrozen().MinimumCover().Beacons);
            Assert.Equal(cover, g.ToFrozen(NeighborIndexKind.Precomputed).MinimumCover().Beacons);
            Assert.Equal(cover, g.ToDirected().MinimumCover().Beacons);
        }, iter: MediumIterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void GreedyCover_IsAnIrredundantCover(int dimension)
    {
        RandomGraphs.Undirected(dimension).Sample(GreedyCoverIsIrredundant, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void GreedyCover_IsAnIrredundantCover_Directed(int dimension)
    {
        RandomGraphs.Directed(dimension).Sample(GreedyCoverIsIrredundant, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void GreedyCover_IsAnIrredundantCover_OnMediumGraphs(int dimension)
    {
        RandomGraphs.Medium(dimension).Sample(GreedyCoverIsIrredundant, iter: MediumIterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void GreedyCover_IsAnIrredundantCover_OnMediumDirectedGraphs(int dimension)
    {
        Gen.Select(RandomGraphs.Medium(dimension), Gen.Int).Sample(
            (g, seed) => GreedyCoverIsIrredundant(RandomGraphs.WithoutSomeArcs(g.ToDirected(), seed, chance: 0.3)),
            iter: MediumIterations);
    }

    /// <summary>
    /// Valid random geometric graphs of 200 to 800 vertices at average degree 3 to 9, and their
    /// directed copies with up to a third of their arcs removed: many rounds, and swaps that
    /// replace beacons. Too large for the brute force, so only what a single cover shows.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void GreedyCover_IsAnIrredundantCover_OnRandomGeometricGraphs(int dimension)
    {
        Gen.Select(Gen.Int[200, 800], Gen.Int[3, 9], Gen.UInt, Gen.Int[0, 3]).Sample((n, degree, seed, removed) =>
        {
            var g = RandomGraphs.RandomGeometric(dimension, n, degree, (int)seed, validate: true);
            var d = RandomGraphs.WithoutSomeArcs(g.ToDirected(), (int)seed, removed / 10.0);
            AssertIrredundantCover(g, g.GreedyCover());
            AssertIrredundantCover(d, d.GreedyCover());
        }, iter: 20);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryFormOfTheGraph_GivesTheSameGreedyCover(int dimension)
    {
        RandomGraphs.Medium(dimension).Sample(g =>
        {
            var cover = g.GreedyCover().Beacons;
            Assert.Equal(cover, g.ToFrozen().GreedyCover().Beacons);
            Assert.Equal(cover, g.ToFrozen(NeighborIndexKind.Precomputed).GreedyCover().Beacons);
            Assert.Equal(cover, g.ToDirected().GreedyCover().Beacons);
        }, iter: MediumIterations);
    }

    /// <summary>
    /// The cover attracts every vertex, is proven minimum, and has the brute force's size.
    /// Without time to search, the cover still attracts every vertex, and its lower bound and
    /// size bracket the minimum.
    /// </summary>
    private static void CoverIsMinimum(IAttractionGraph g)
    {
        var attracted = Enumerable.Range(0, g.VertexCount).Select(b => g.AttractionBeaconTree(b).Vertices.ToHashSet()).ToArray();
        var cover = g.MinimumCover();
        Assert.Equal(g.VertexCount, cover.Beacons.SelectMany(b => attracted[b]).Distinct().Count());
        Assert.True(cover.IsOptimal);
        Assert.Equal(MinimumSize(attracted), cover.Beacons.Count);

        var unsearched = g.MinimumCover(TimeSpan.Zero);
        Assert.Equal(g.VertexCount, unsearched.Beacons.SelectMany(b => attracted[b]).Distinct().Count());
        Assert.InRange(cover.Beacons.Count, unsearched.LowerBound, unsearched.Beacons.Count);
    }

    /// <summary>
    /// The greedy cover is an irredundant cover (<see cref="AssertIrredundantCover"/>), and a
    /// minimum cover, by brute force, is no larger, and no smaller than its lower bound.
    /// </summary>
    private static void GreedyCoverIsIrredundant(IAttractionGraph g)
    {
        var attracted = Enumerable.Range(0, g.VertexCount).Select(b => g.AttractionBeaconTree(b).Vertices.ToHashSet()).ToArray();
        var cover = g.GreedyCover();
        AssertIrredundantCover(g, cover);
        Assert.InRange(MinimumSize(attracted), cover.LowerBound, cover.Beacons.Count);
    }

    /// <summary>
    /// The beacons attract every vertex, and each attracts a vertex that no other beacon of the
    /// cover attracts: the prune and the swaps leave no redundant beacon.
    /// </summary>
    private static void AssertIrredundantCover(IAttractionGraph g, Cover cover)
    {
        var attracted = cover.Beacons.ToDictionary(b => b, b => g.AttractionBeaconTree(b).Vertices);
        var attractors = attracted.Values.SelectMany(vertices => vertices).CountBy(v => v).ToDictionary();
        Assert.Equal(g.VertexCount, attractors.Count);
        foreach (var b in cover.Beacons)
        {
            Assert.True(attracted[b].Any(v => attractors[v] == 1), $"Beacon {b} is redundant.");
        }
    }

    /// <summary>
    /// The size of a minimum cover, by brute force: the smallest number of beacons that can
    /// attract every vertex. Every cover holds an attractor of the smallest uncovered vertex,
    /// so the search tries each of them.
    /// </summary>
    private static int MinimumSize(HashSet<int>[] attracted)
    {
        var size = 0;
        while (!CoversWith(Enumerable.Range(0, attracted.Length).ToHashSet(), size))
        {
            size++;
        }

        return size;

        bool CoversWith(HashSet<int> uncovered, int beacons)
        {
            if (uncovered.Count == 0)
            {
                return true;
            }

            if (beacons == 0)
            {
                return false;
            }

            var v = uncovered.Min();
            return Enumerable.Range(0, attracted.Length)
                .Where(b => attracted[b].Contains(v))
                .Any(b => CoversWith([.. uncovered.Except(attracted[b])], beacons - 1));
        }
    }
}
