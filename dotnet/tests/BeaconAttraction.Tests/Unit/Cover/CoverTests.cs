using System.Diagnostics;

namespace BeaconAttraction.Tests.Unit.Cover;

public class CoverTests
{
    [Fact]
    public void EmptyGraph_HasAnEmptyCover()
    {
        var cover = new GeometricGraph(2, 0).MinimumCover();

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

        var cover = g.MinimumCover();

        Assert.Equal([1], cover.Beacons);
        Assert.Equal(1, cover.LowerBound);
    }

    [Fact]
    public void ADisconnectedGraph_GetsABeaconPerComponent()
    {
        // Two separate acute triangles: each is its own kernel.
        var g = new GeometricGraph(2, 0);
        foreach (var (x, y) in new[] { (0, 0), (4, 0), (2, 3), (10, 0), (14, 0), (12, 3) })
        {
            g.AddVertex(x, y);
        }

        foreach (var (u, v) in new[] { (0, 1), (1, 2), (2, 0), (3, 4), (4, 5), (5, 3) })
        {
            g.AddEdge(u, v);
        }

        var cover = g.MinimumCover();

        Assert.Equal([0, 3], cover.Beacons);
        Assert.True(cover.IsOptimal);
    }

    [Fact]
    public void CutWheel_NeedsHalfItsVertices_TheRim()
    {
        // MODEL.md §6, result 9: each inner vertex is attracted only by itself and its rim
        // vertex, which attracts more, so the reductions choose the whole rim.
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

        var cover = g.MinimumCover();

        Assert.Equal([0, 1, 2, 3, 4, 5], cover.Beacons);
        Assert.True(cover.IsOptimal);
    }

    [Fact]
    public void DirectedOutStar_NeedsEveryLeaf()
    {
        // No arc leaves a leaf, so only the leaf itself attracts it.
        var g = new DirectedGeometricGraph(2, 0);
        foreach (var (x, y) in new[] { (0, 0), (4, 0), (0, 4), (-4, 0), (0, -4) })
        {
            g.AddVertex(x, y);
        }

        for (var leaf = 1; leaf <= 4; leaf++)
        {
            g.AddArc(0, leaf);
        }

        Assert.Equal([1, 2, 3, 4], g.MinimumCover().Beacons);
    }

    [Fact]
    public void WithNoTimeToSearch_TheCoverIsGreedy_AndMayNotBeMinimum()
    {
        // conformance/covers, "search-beats-greedy".
        var g = new GeometricGraph(2, 0);
        foreach (var (x, y) in new[]
        {
            (4, 0), (5, 1), (3, 0), (5, 2), (-1, 0), (-3, -1), (0, 2), (4, 3), (2, -2), (-2, -4), (2, 1), (-2, -3), (5, -1), (5, -4),
        })
        {
            g.AddVertex(x, y);
        }

        foreach (var (u, v) in new[]
        {
            (6, 9), (6, 12), (1, 5), (10, 4), (11, 12), (13, 6), (8, 11), (0, 9), (2, 3), (1, 4), (2, 10), (9, 5), (6, 4),
            (0, 7), (13, 8), (12, 0), (9, 4), (8, 0), (9, 3), (10, 1), (1, 6),
        })
        {
            g.AddEdge(u, v);
        }

        var greedy = g.MinimumCover(TimeSpan.Zero);
        var minimum = g.MinimumCover();

        Assert.Equal(4, greedy.Beacons.Count);
        Assert.Equal(2, greedy.LowerBound);
        Assert.False(greedy.IsOptimal);
        Assert.Equal(3, minimum.Beacons.Count);
        Assert.Equal(3, minimum.LowerBound);
        Assert.True(minimum.IsOptimal);
    }

    [Fact]
    public void NegativeTimeLimit_Throws()
    {
        var g = new GeometricGraph(2, 0);
        g.AddVertex(0, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => g.MinimumCover(TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void Reductions_CanDecideTheWholeProblem()
    {
        // A chain of sets: 0, 2, 4 and 6 are dominated by 1, 3 and 5, then elements 0 and 6 are
        // left with a single set each, 1 and 5, which cover everything.
        var setCover = new SetCover(Sets(7, [0, 1, 2], [0, 1, 2, 3], [1, 2], [3, 4, 5], [3, 4], [4, 5, 6], [5, 6]));

        setCover.Reduce(TestContext.Current.CancellationToken);

        Assert.Equal([1, 5], setCover.Chosen);
        Assert.True(setCover.ToCover.IsEmpty);
        Assert.Empty(setCover.Parts());
    }

    [Fact]
    public void Search_BeatsTheGreedyCover()
    {
        // No reduction applies. Greedy takes 3 (4 elements), then 0 and 1: three sets, which
        // neither the prune nor a swap makes fewer. The lower bound is 2: elements 0 and 1
        // share no set. The search tries the sets that cover element 0, 2 first (it covers
        // more), and then 4 covers the rest: {2, 4}.
        var setCover = new SetCover(Sets(6, [0, 4], [1, 2], [0, 2, 3], [2, 3, 4, 5], [1, 4, 5], [1, 3, 5]));
        var token = TestContext.Current.CancellationToken;
        setCover.Reduce(token);
        var (elements, sets) = Assert.Single(setCover.Parts());

        var greedy = new CoverSearch(setCover, elements, sets, Stopwatch.GetTimestamp(), TimeSpan.Zero, token).Run();
        var minimum = new CoverSearch(setCover, elements, sets, Stopwatch.GetTimestamp(), TimeSpan.MaxValue, token).Run();

        Assert.Empty(setCover.Chosen);
        Assert.Equal([0, 1, 3], greedy.Sets);
        Assert.Equal(2, greedy.LowerBound);
        Assert.Equal([2, 4], minimum.Sets);
        Assert.Equal(2, minimum.LowerBound);
    }

    [Fact]
    public void StartingCover_IsPrunedAndSwapped()
    {
        // Not reduced, so the search starts from the greedy cover of the part of elements 0, 1, 3
        // and 4. Greedy takes 1 (two elements, the smallest of the ties), then 0 and 3: three
        // sets, none redundant. Set 4 holds the elements that 0 and 1 cover alone, 0 and 4, so it
        // replaces both: {3, 4}, which meets the lower bound of 2, with no search.
        var setCover = new SetCover(Sets(5, [0], [1, 4], [2], [1, 3], [0, 4]));
        var (elements, sets) = setCover.Parts()[0];

        var start = new CoverSearch(
            setCover, elements, sets, Stopwatch.GetTimestamp(), TimeSpan.Zero, TestContext.Current.CancellationToken).Run();

        Assert.Equal([0, 1, 3, 4], elements);
        Assert.Equal([3, 4], start.Sets);
        Assert.Equal(2, start.LowerBound);
    }

    [Fact]
    public void Parts_ShareNoSet()
    {
        // Elements 0 and 1 are covered only by sets 0 and 1, and 2 and 3 only by 2 and 3: two parts.
        var setCover = new SetCover(Sets(4, [0, 1], [0, 1], [2, 3], [2, 3]));

        var parts = setCover.Parts();

        Assert.Equal(2, parts.Count);
        Assert.Equal([0, 1], parts[0].Elements);
        Assert.Equal([0, 1], parts[0].Sets);
        Assert.Equal([2, 3], parts[1].Elements);
        Assert.Equal([2, 3], parts[1].Sets);
    }

    [Fact]
    public void BitSet_CombinesAndCountsWordByWord()
    {
        var a = new BitSet(130);
        var b = new BitSet(130);
        foreach (var number in new[] { 0, 63, 64, 129 })
        {
            a.Add(number);
        }

        foreach (var number in new[] { 63, 64, 100 })
        {
            b.Add(number);
        }

        Assert.Equal([0, 63, 64, 129], a);
        Assert.Equal(4, a.Count);
        Assert.False(a.Add(63));
        Assert.Equal([63, 64], a.Intersection(b));
        Assert.Equal(2, a.CountIntersection(b));
        Assert.Equal([0, 129], a.Difference(b));
        Assert.True(a.Overlaps(b));
        Assert.True(a.Intersection(b).IsSubsetOf(b));
        Assert.False(a.IsSubsetOf(b));
        a.ExceptWith(b);
        Assert.Equal([0, 129], a);
        a.UnionWith(b);
        Assert.Equal([0, 63, 64, 100, 129], a);
        Assert.True(a.Remove(0));
        Assert.False(a.Remove(0));
        Assert.False(a.Contains(0));
        Assert.Equal(130, BitSet.All(130).Count);
        Assert.True(new BitSet(130).IsEmpty);
    }

    /// <summary>Sets over the elements 0 to <paramref name="n"/> − 1, given by their elements.</summary>
    private static BitSet[] Sets(int n, params int[][] elementsOfEachSet) =>
        [.. elementsOfEachSet.Select(elements =>
        {
            var set = new BitSet(n);
            foreach (var element in elements)
            {
                set.Add(element);
            }

            return set;
        })];
}
