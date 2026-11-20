using BeaconAttraction.KernelCompute;

namespace BeaconAttraction.Tests.Unit;

public class KernelTests
{
    [Fact]
    public void EmptyAndSingleVertex()
    {
        Assert.Empty(new GeometricGraph(2, 0).Kernel());

        var one = new GeometricGraph(2, 0);
        one.AddVertex(3, 3);
        Assert.Equal([0], one.Kernel());
        Assert.True(one.IsInKernel(0));
        Assert.Equal([0], one.ComponentKernel(0));
        Assert.True(one.IsInComponentKernel(0));
    }

    [Fact]
    public void TwoTriangles_GraphKernelEmpty_EachTriangleItsOwnKernel()
    {
        var g = new GeometricGraph(2, 0);
        foreach (var (x, y) in new[] { (0, 0), (4, 0), (2, 3), (10, 0), (14, 0), (12, 3) })
        {
            g.AddVertex(x, y);
        }

        foreach (var (u, v) in new[] { (0, 1), (1, 2), (2, 0), (3, 4), (4, 5), (5, 3) })
        {
            g.AddEdge(u, v);
        }

        Assert.Empty(g.Kernel());
        Assert.False(g.IsInKernel(0));                  // no connectivity check needed: the test fails on its own
        Assert.Equal([0, 1, 2], g.ComponentKernel(1));
        Assert.Equal([3, 4, 5], g.ComponentKernel(5));
        Assert.True(g.IsInComponentKernel(4));
    }

    [Fact]
    public void Path_OnlyTheMiddleVertexIsInTheKernel()
    {
        // (0,0) – (2,3) – (4,0): from either end, the far end slides toward the middle and stops.
        var g = new GeometricGraph(2, 0);
        g.AddVertex(0, 0);
        g.AddVertex(2, 3);
        g.AddVertex(4, 0);
        g.AddEdge(0, 1);
        g.AddEdge(1, 2);

        Assert.Equal([1], g.Kernel());
        Assert.Equal([false, true, false], Enumerable.Range(0, 3).Select(b => g.IsInKernel(b)));
    }

    [Fact]
    public void KingsGrid_EveryVertexIsInTheKernel()
    {
        const int k = 4;
        var g = new GeometricGraph(2, 0);
        for (var y = 0; y < k; y++)
        {
            for (var x = 0; x < k; x++)
            {
                g.AddVertex(x, y);
            }
        }

        for (var y = 0; y < k; y++)
        {
            for (var x = 0; x < k; x++)
            {
                foreach (var (dx, dy) in new[] { (1, 0), (0, 1), (1, 1), (1, -1) })
                {
                    if (x + dx < k && y + dy >= 0 && y + dy < k)
                    {
                        g.AddEdge((y * k) + x, ((y + dy) * k) + x + dx);
                    }
                }
            }
        }

        Assert.Equal(Enumerable.Range(0, k * k), g.Kernel());
    }

    [Fact]
    public void WitnessOrder_MovesToTheFront()
    {
        var order = new WitnessOrder([4, 1, 3, 0], vertexCount: 5);

        Assert.Equal([4, 1, 3, 0], order.All());
        order.MoveToFront(3);
        Assert.Equal([3, 4, 1, 0], order.All());
        order.MoveToFront(0);   // the last one
        Assert.Equal([0, 3, 4, 1], order.All());
        order.MoveToFront(0);   // already first
        Assert.Equal([0, 3, 4, 1], order.All());
        Assert.Equal(4, order.Next(3));
        Assert.Equal(-1, order.Next(1));
    }

    [Fact]
    public void UnknownVertex_Throws()
    {
        var g = new GeometricGraph(2, 0);
        g.AddVertex(0, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => g.IsInKernel(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => g.ComponentKernel(-1));
    }
}
