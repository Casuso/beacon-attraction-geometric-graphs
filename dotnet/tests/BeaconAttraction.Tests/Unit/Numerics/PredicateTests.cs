using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Unit.Numerics;

/// <summary>The worked examples of MODEL.md §5 and the explainer.</summary>
public class PredicateTests
{
    // Explainer example 1: u = (0,0), b = (4,3), neighbors v1 = (3,0) and v4 = (2,2).
    private static readonly Int128[] _ub = [4, 3];
    private static readonly Int128[] _uv1 = [3, 0];
    private static readonly Int128[] _uv4 = [2, 2];

    [Fact]
    public void P1_Example1()
    {
        Assert.Equal((Int128)12, VectorMath.Dot<Int128>(_uv1, _ub));
        Assert.Equal((Int128)14, VectorMath.Dot<Int128>(_uv4, _ub));
        Assert.True(Predicates.P1<Int128>(_uv1, _ub));
        Assert.False(Predicates.P1<Int128>([-4, -3], _ub));   // straight away from the beacon
        Assert.False(Predicates.P1<Int128>([-3, 4], _ub));    // perpendicular: rate zero (R3)
    }

    [Fact]
    public void P2_Example1_BothForms_SayV4IsSteeper()
    {
        // Cosine: 14²·9 = 1764 > 12²·8 = 1152.
        Assert.True(Predicates.P2Cosine<Int128>(_uv4, _uv1, _ub) > 0);
        Assert.True(Predicates.P2Cosine<Int128>(_uv1, _uv4, _ub) < 0);

        // Tangent: |uv4 × ub|·(uv1·ub) = 2·12 = 24 < |uv1 × ub|·(uv4·ub) = 9·14 = 126.
        Assert.True(Predicates.P2Tangent<Int128>(2, 2, 3, 0, 4, 3) > 0);
        Assert.True(Predicates.P2Tangent<Int128>(3, 0, 2, 2, 4, 3) < 0);
    }

    [Fact]
    public void P2_ExactTie_IsZero_InBothForms()
    {
        // The decimal tie of the explainer, scaled by 10: pb = (3,4), pq = (7,1), pr = (−1,7).
        Assert.Equal(0, Predicates.P2Cosine<Int128>([7, 1], [-1, 7], [3, 4]));
        Assert.Equal(0, Predicates.P2Tangent<Int128>(7, 1, -1, 7, 3, 4));
    }

    [Fact]
    public void P2_SameRay_IsATie()
    {
        // Why M2 forbids a vertex inside an edge: (2,0) and (4,0) toward pb = (4,0).
        Assert.Equal(0, Predicates.P2Cosine<Int128>([2, 0], [4, 0], [4, 0]));
    }

    [Fact]
    public void P2_WithoutP1_Throws()
    {
        Assert.Throws<ArgumentException>(() => Predicates.P2Cosine<Int128>([-1, 0], [1, 1], [1, 0]));
        Assert.Throws<ArgumentException>(() => Predicates.P2Tangent<Int128>(1, 1, 0, 1, 1, 0));
    }

    [Theory]
    [InlineData(6, 2, "ReachV")]    // b1 = (6,2): n = 24 ≥ m = 16
    [InlineData(1, 3, "Interior")]  // b2 = (1,3): n = 4, dead point (1,0)
    [InlineData(4, 3, "ReachV")]    // b4 = (4,3): n = m = 16, exactly at the boundary (R9)
    [InlineData(0, 5, "ReachU")]    // n = 0
    [InlineData(-2, 1, "ReachU")]   // n < 0
    public void P3_Example3_EdgeFrom00To40(int bx, int by, string expected)
    {
        Int128[] uv = [4, 0];
        Int128[] ub = [bx, by];
        var n = VectorMath.Dot<Int128>(ub, uv);
        var m = VectorMath.Dot<Int128>(uv, uv);

        Assert.Equal(expected, Predicates.P3(n, m).ToString());
    }

    [Fact]
    public void P3_ZeroLengthEdge_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Predicates.P3<Int128>(1, 0));
    }

    /// <summary>MODEL.md §7 examples: the largest component in absolute value, the lowest axis on ties.</summary>
    [Theory]
    [InlineData(4, 3, 2, 0, 1)]     // face (x, +)
    [InlineData(1, -5, 2, 1, -1)]   // face (y, −)
    [InlineData(-2, 1, 2, 0, -1)]   // x and z tie: face (x, −)
    [InlineData(0, 3, -3, 1, 1)]    // y and z tie: face (y, +)
    [InlineData(0, 0, -7, 2, -1)]   // face (z, −)
    public void Face_IsTheLargestComponent_LowestAxisOnTies(int x, int y, int z, int axis, int sign)
    {
        Assert.Equal(new CubeFace(axis, sign), Predicates.Face<Int128>([x, y, z]));
    }

    /// <summary>
    /// On face (x, −), the face coordinate on y of (−4, 2, 0) is 2/4 and that of (−10, 3, 1) is
    /// 3/10: 2·10 = 20 > 3·4 = 12. (−2, 1, 1) has 1/2 too: a tie.
    /// </summary>
    [Fact]
    public void FaceCoordinateOrder_CrossMultiplies()
    {
        var face = new CubeFace(Axis: 0, Sign: -1);

        Assert.True(Predicates.FaceCoordinateOrder<Int128>([-4, 2, 0], [-10, 3, 1], face, axis: 1) > 0);
        Assert.True(Predicates.FaceCoordinateOrder<Int128>([-10, 3, 1], [-4, 2, 0], face, axis: 1) < 0);
        Assert.Equal(0, Predicates.FaceCoordinateOrder<Int128>([-4, 2, 0], [-2, 1, 1], face, axis: 1));
    }

    /// <summary>
    /// MODEL.md §7 example: <c>ub = (4, 3, 2)</c> and the steepest neighbor so far
    /// <c>uv = (1, 1, 1)</c>, so <c>|uv|² = 3</c> and <c>|uv|²·|ub|² − (uv·ub)² = 6</c>.
    /// </summary>
    [Theory]
    [InlineData(0, -1, 0, true)]    // y ≤ 0: 9·3 = 27 > 1·6
    [InlineData(-1, 0, 0, true)]    // −x ≥ 0: 16·3 = 48 > 1·6
    [InlineData(-1, 1, 0, false)]   // y − x ≥ 0: 1·3 = 3 < 2·6 = 12
    [InlineData(-1, 0, 1, false)]   // z − x ≥ 0: 4·3 = 12 = 2·6, and (1, 1, 1) lies on the plane
    [InlineData(1, 0, 0, false)]    // x ≥ 0 holds ub itself
    public void HalfSpaceLessSteep_Example(int hx, int hy, int hz, bool expected)
    {
        Assert.Equal(expected, Predicates.HalfSpaceLessSteep<Int128>([hx, hy, hz], [1, 1, 1], [4, 3, 2]));
    }

    [Fact]
    public void HalfSpaceLessSteep_WithoutP1_Throws()
    {
        Assert.Throws<ArgumentException>(() => Predicates.HalfSpaceLessSteep<Int128>([0, -1, 0], [-1, 0, 0], [4, 3, 2]));
    }
}
