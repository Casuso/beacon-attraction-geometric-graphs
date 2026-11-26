using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// Random graphs on a grid (MODEL.md §6, "Cover"): the cover attracts every vertex and is
/// minimum, checked against a brute force over sets of beacons; every form of a graph gives the
/// same cover. The small graphs are mostly decided by the reductions; the medium ones often need
/// the search.
/// </summary>
public class CoverProperties
{
    private const long Iterations = 400;
    private const long MediumIterations = 200;

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Cover_IsMinimum(int dimension)
    {
        RandomGraphs.Undirected(dimension).Sample(CoverIsMinimum, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Cover_IsMinimum_Directed(int dimension)
    {
        RandomGraphs.Directed(dimension).Sample(CoverIsMinimum, iter: Iterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Cover_IsMinimum_OnMediumGraphs(int dimension)
    {
        RandomGraphs.Medium(dimension).Sample(CoverIsMinimum, iter: MediumIterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Cover_IsMinimum_OnMediumDirectedGraphs(int dimension)
    {
        Gen.Select(RandomGraphs.Medium(dimension), Gen.Int).Sample(
            (g, seed) => CoverIsMinimum(RandomGraphs.WithoutSomeArcs(g.ToDirected(), seed, chance: 0.3)),
            iter: MediumIterations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryFormOfTheGraph_GivesTheSameCover(int dimension)
    {
        RandomGraphs.Medium(dimension).Sample(g =>
        {
            var cover = g.Cover().Beacons;
            Assert.Equal(cover, g.ToFrozen().Cover().Beacons);
            Assert.Equal(cover, g.ToFrozen(NeighborIndexKind.Precomputed).Cover().Beacons);
            Assert.Equal(cover, g.ToDirected().Cover().Beacons);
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
        var cover = g.Cover();
        Assert.Equal(g.VertexCount, cover.Beacons.SelectMany(b => attracted[b]).Distinct().Count());
        Assert.True(cover.IsOptimal);
        Assert.Equal(MinimumSize(attracted), cover.Beacons.Count);

        var unsearched = g.Cover(TimeSpan.Zero);
        Assert.Equal(g.VertexCount, unsearched.Beacons.SelectMany(b => attracted[b]).Distinct().Count());
        Assert.InRange(cover.Beacons.Count, unsearched.LowerBound, unsearched.Beacons.Count);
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
