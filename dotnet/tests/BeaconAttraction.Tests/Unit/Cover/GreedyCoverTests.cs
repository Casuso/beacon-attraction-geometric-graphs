namespace BeaconAttraction.Tests.Unit.Cover;

public class GreedyCoverTests
{
    [Fact]
    public void EmptyGraph_HasAnEmptyGreedyCover()
    {
        var cover = new GeometricGraph(2, 0).GreedyCover();

        Assert.Empty(cover.Beacons);
        Assert.Equal(0, cover.LowerBound);
        Assert.True(cover.IsOptimal);
    }

    [Fact]
    public void AGraphWithAKernel_IsCoveredByItsSmallestKernelVertex()
    {
        // (0,0) – (2,3) – (4,0): only the middle vertex attracts both ends.
        var g = new GeometricGraph(2, 0);
        g.AddVertex(0, 0);
        g.AddVertex(2, 3);
        g.AddVertex(4, 0);
        g.AddEdge(0, 1);
        g.AddEdge(1, 2);

        var cover = g.GreedyCover();

        Assert.Equal([1], cover.Beacons);
        Assert.Equal(1, cover.LowerBound);
    }

    [Fact]
    public void NegativeTimeLimit_Throws()
    {
        var g = new GeometricGraph(2, 0);
        g.AddVertex(0, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => g.GreedyCover(TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void CutWheel_IsSmall_SoItGetsAMinimumCover()
    {
        // MODEL.md §6, result 9: the rim, 6 beacons, is a minimum cover. The wheel has 12
        // vertices, at most 256, so it gets the exact cover, proven minimum.
        const int spokes = 6;
        var g = new GeometricGraph(2, 0);
        foreach (var radius in new[] { 1000, 60 })
        {
            for (var i = 0; i < spokes; i++)
            {
                var angle = 2 * Math.PI * i / spokes;
                g.AddVertex((decimal)Math.Round(radius * Math.Cos(angle)), (decimal)Math.Round(radius * Math.Sin(angle)));
            }
        }

        for (var i = 0; i < spokes; i++)
        {
            g.AddEdge(i, (i + 1) % spokes);
            g.AddEdge(i, spokes + i);
        }

        var cover = g.GreedyCover();

        Assert.Equal([0, 1, 2, 3, 4, 5], cover.Beacons);
        Assert.True(cover.IsOptimal);
    }

    [Fact]
    public void ADisconnectedGraph_GetsABeaconPerComponent()
    {
        // Two separate acute triangles: every vertex of each attracts all of it.
        var g = new GeometricGraph(2, 0);
        foreach (var (x, y) in new[] { (0, 0), (4, 0), (2, 3), (10, 0), (14, 0), (12, 3) })
        {
            g.AddVertex(x, y);
        }

        foreach (var (u, v) in new[] { (0, 1), (1, 2), (2, 0), (3, 4), (4, 5), (5, 3) })
        {
            g.AddEdge(u, v);
        }

        var cover = g.GreedyCover();

        Assert.Equal(2, cover.Beacons.Count);
        Assert.Equal(2, cover.LowerBound);
        Assert.True(cover.IsOptimal);
    }

    [Fact]
    public void DirectedOutStar_NeedsEveryLeaf_WhichTheLowerBoundCounts()
    {
        // No arc leaves a leaf, so only the leaf itself attracts it: the lower bound counts
        // the four leaves, and the cover meets it.
        var g = new DirectedGeometricGraph(2, 0);
        foreach (var (x, y) in new[] { (0, 0), (4, 0), (0, 4), (-4, 0), (0, -4) })
        {
            g.AddVertex(x, y);
        }

        for (var leaf = 1; leaf <= 4; leaf++)
        {
            g.AddArc(0, leaf);
        }

        var cover = g.GreedyCover();

        Assert.Equal([1, 2, 3, 4], cover.Beacons);
        Assert.Equal(4, cover.LowerBound);
        Assert.True(cover.IsOptimal);
    }

    [Fact]
    public void GreedySetCover_GrowsItsPool_ThenPrunesAndSwaps()
    {
        // Seven made-up sets; each element's known set is its own, and the seeds go 0 to 6.
        //   Round 1, seed 0: the draws bring in every set but 3. Sets 0, 1, 4, 5 and 6 each
        //     cover 2 elements, so 0 wins the tie.
        //   Round 2, seed 1: the draws bring in 3, which covers only element 2 now. Set 1 wins.
        //   Rounds 3 to 5 take 2, 4 and 6, one element each: the greedy chose 0, 1, 2, 4, 6.
        //   Prune: 1 goes, since 6 covers element 1 and 4 covers 4.
        //   Swap: 3 covers 0, 2 and 3, so it replaces 0 and 2. The cover {3, 4, 6} is minimum:
        //     6 alone covers element 6, and no other set covers 0, 2, 3, 4 and 5 together.
        int[][] sets = [[0, 3], [1, 4], [2], [0, 2, 3], [4, 5], [1, 5], [1, 6]];
        var computed = new List<int[]>();
        var greedy = new GreedySetCover(
            sets.Length,
            [0, 1, 2, 3, 4, 5, 6],
            element => [element],
            batch =>
            {
                computed.Add(batch);
                return [.. batch.Select(set => sets[set])];
            },
            TestContext.Current.CancellationToken);

        var cover = greedy.Run();

        Assert.Equal([3, 4, 6], cover);
        Assert.Equal([0, 2, 1, 4, 5, 6], computed[0]);
        Assert.Equal([3], computed[1]);
        Assert.All(computed.Skip(2), Assert.Empty);   // every set is in the pool by then
    }
}
