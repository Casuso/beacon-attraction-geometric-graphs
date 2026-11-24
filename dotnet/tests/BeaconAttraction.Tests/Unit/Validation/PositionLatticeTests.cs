using BeaconAttraction.Validation;

namespace BeaconAttraction.Tests.Unit.Validation;

/// <summary>The lattice points of a segment (MODEL.md §2, "Validation"), on the spec's examples.</summary>
public class PositionLatticeTests
{
    [Fact]
    public void IntegerLattice_ThePointsInsideFollowTheGcd()
    {
        // (1,1) makes the lattice spacing 1 on both axes.
        var lattice = Lattice([0, 0], [6, 4], [1, 1]);

        // (6,4) has gcd 2: the only point inside is (3,2).
        var (points, step) = PointsInside(lattice, [0, 0], [6, 4]);
        Assert.Equal(1, points);
        Assert.Equal<Int128>([3, 2], step);

        // (7,4) has gcd 1: no point inside.
        Assert.Equal(0, PointsInside(lattice, [0, 0], [7, 4]).Points);
    }

    [Fact]
    public void CoarseLattice_LeavesOnlyThePositionsAVertexCanHave()
    {
        // Six decimals and whole coordinates: every scaled coordinate is a multiple of 10⁶.
        var lattice = Lattice([0, 0], [3_000_000, 0], [1_000_000, 1_000_000]);

        var (points, step) = PointsInside(lattice, [0, 0], [3_000_000, 0]);

        Assert.Equal(2, points);    // (1,0) and (2,0), scaled
        Assert.Equal<Int128>([1_000_000, 0], step);
    }

    [Fact]
    public void LatticeWithOnlyTheEnds_HasNoPointInside()
    {
        // Spacing (6,4): no other vertex can exist between the two.
        var lattice = Lattice([0, 0], [6, 4]);

        Assert.Equal(0, PointsInside(lattice, [0, 0], [6, 4]).Points);
    }

    [Fact]
    public void OneEndOffTheLattice_UsesAFinerLatticeThroughBothEnds()
    {
        // Every vertex has even coordinates; a vertex moves to (1,3), off the lattice.
        var lattice = Lattice([0, 0], [4, 0], [2, 2]);

        var (points, step) = PointsInside(lattice, [1, 3], [4, 0]);

        Assert.Equal(2, points);    // (2,2) and (3,1)
        Assert.Equal<Int128>([1, -1], step);
    }

    [Fact]
    public void AxisWhereEveryCoordinateIsEqual_IsLeftOut()
    {
        // Every vertex has y = 5: the spacing is (2, 0).
        var lattice = Lattice([0, 5], [4, 5], [2, 5]);

        var (points, step) = PointsInside(lattice, [0, 5], [4, 5]);

        Assert.Equal(1, points);
        Assert.Equal<Int128>([2, 0], step);
    }

    [Fact]
    public void ThreeDimensions()
    {
        var lattice = Lattice([0, 0, 0], [2, 4, 6], [1, 1, 1]);

        var (points, step) = PointsInside(lattice, [0, 0, 0], [2, 4, 6]);

        Assert.Equal(1, points);
        Assert.Equal<Int128>([1, 2, 3], step);
    }

    [Fact]
    public void SamePoint_HasNoPointInside()
    {
        var lattice = Lattice([0, 0], [1, 1]);

        Assert.Equal(0, PointsInside(lattice, [1, 1], [1, 1]).Points);
    }

    private static PositionLattice Lattice(params Int128[][] positions)
    {
        var lattice = new PositionLattice(positions[0].Length);
        foreach (var position in positions)
        {
            lattice.Extend(position);
        }

        return lattice;
    }

    private static (int Points, Int128[] Step) PointsInside(PositionLattice lattice, Int128[] p, Int128[] q)
    {
        var step = new Int128[p.Length];
        var points = lattice.PointsInside(p, q, step);
        return ((int)points, step);
    }
}
