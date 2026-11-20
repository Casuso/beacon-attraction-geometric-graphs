using System.Numerics;
using BeaconAttraction.Numerics;
using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// The Int128 path agrees with BigInteger (reference mode), and the two P2 forms agree in 2D.
/// Components go up to the 2D bound of MODEL.md §8.2 (bits = 31), mixed with small values so
/// that ties and right angles occur.
/// </summary>
public class PredicateProperties
{
    private const long Iterations = 20_000;

    private const long Max2D = (1L << 31) - 1;   // bits = 31
    private const long Max3D = (1L << 20) - 1;   // bits = 20

    private static readonly Gen<long> _component2D = Gen.Frequency(
        (3, Gen.Long[-6, 6]),
        (1, Gen.Long[-Max2D, Max2D]),
        (1, Gen.OneOf(Gen.Const(-Max2D), Gen.Const(Max2D))));

    private static readonly Gen<long> _component3D = Gen.Frequency(
        (3, Gen.Long[-6, 6]),
        (1, Gen.Long[-Max3D, Max3D]),
        (1, Gen.OneOf(Gen.Const(-Max3D), Gen.Const(Max3D))));

    private static Int128[] AsInt128(long[] v) => [.. v.Select(x => (Int128)x)];

    private static BigInteger[] AsBig(long[] v) => [.. v.Select(x => (BigInteger)x)];

    /// <summary>The direction turned clockwise by 90° until <c>x &gt; 0, y ≥ 0</c>, and the number of turns.</summary>
    private static (int Turns, long Y, long X) QuarterTurns(long x, long y)
    {
        var turns = 0;
        while (!(x > 0 && y >= 0))
        {
            (x, y) = (y, -x);
            turns++;
        }

        return (turns, y, x);
    }

    [Fact]
    public void P1_Int128_Equals_BigInteger()
    {
        Gen.Select(_component2D.Array[2], _component2D.Array[2]).Sample((pq, pb) =>
            Predicates.P1<Int128>(AsInt128(pq), AsInt128(pb)) == Predicates.P1<BigInteger>(AsBig(pq), AsBig(pb)), iter: Iterations);
    }

    [Fact]
    public void P2_TangentForm_Equals_CosineForm_And_Int128_Equals_BigInteger_In2D()
    {
        Gen.Select(_component2D.Array[2], _component2D.Array[2], _component2D.Array[2])
            .Where((pq, pr, pb) =>
                VectorMath.Dot<BigInteger>(AsBig(pq), AsBig(pb)) > 0 && VectorMath.Dot<BigInteger>(AsBig(pr), AsBig(pb)) > 0)
            .Sample((pq, pr, pb) =>
            {
                var tangent = Math.Sign(Predicates.P2Tangent<Int128>(pq[0], pq[1], pr[0], pr[1], pb[0], pb[1]));
                var tangentBig = Math.Sign(Predicates.P2Tangent<BigInteger>(pq[0], pq[1], pr[0], pr[1], pb[0], pb[1]));
                var cosineBig = Math.Sign(Predicates.P2Cosine<BigInteger>(AsBig(pq), AsBig(pr), AsBig(pb)));
                return tangent == tangentBig && tangent == cosineBig;
            }, iter: Iterations);
    }

    [Fact]
    public void P2_CosineForm_Int128_Equals_BigInteger_In3D()
    {
        Gen.Select(_component3D.Array[3], _component3D.Array[3], _component3D.Array[3])
            .Where((pq, pr, pb) =>
                VectorMath.Dot<BigInteger>(AsBig(pq), AsBig(pb)) > 0 && VectorMath.Dot<BigInteger>(AsBig(pr), AsBig(pb)) > 0)
            .Sample((pq, pr, pb) =>
                Math.Sign(Predicates.P2Cosine<Int128>(AsInt128(pq), AsInt128(pr), AsInt128(pb)))
                == Math.Sign(Predicates.P2Cosine<BigInteger>(AsBig(pq), AsBig(pr), AsBig(pb))), iter: Iterations);
    }

    [Fact]
    public void P2_IsAntisymmetric()
    {
        Gen.Select(_component2D.Array[2], _component2D.Array[2], _component2D.Array[2])
            .Where((pq, pr, pb) =>
                VectorMath.Dot<BigInteger>(AsBig(pq), AsBig(pb)) > 0 && VectorMath.Dot<BigInteger>(AsBig(pr), AsBig(pb)) > 0)
            .Sample((pq, pr, pb) =>
                Math.Sign(Predicates.P2Cosine<BigInteger>(AsBig(pq), AsBig(pr), AsBig(pb)))
                == -Math.Sign(Predicates.P2Cosine<BigInteger>(AsBig(pr), AsBig(pq), AsBig(pb))), iter: Iterations);
    }

    [Fact]
    public void AngularOrder_Int128_Equals_BigInteger_And_IsAntisymmetric()
    {
        Gen.Select(_component2D.Array[2], _component2D.Array[2])
            .Where((pq, pr) => (pq[0] != 0 || pq[1] != 0) && (pr[0] != 0 || pr[1] != 0))
            .Sample((pq, pr) =>
            {
                var order = Math.Sign(Predicates.AngularOrder<Int128>(pq[0], pq[1], pr[0], pr[1]));
                return order == Math.Sign(Predicates.AngularOrder<BigInteger>(pq[0], pq[1], pr[0], pr[1]))
                    && order == -Math.Sign(Predicates.AngularOrder<Int128>(pr[0], pr[1], pq[0], pq[1]));
            }, iter: Iterations);
    }

    /// <summary>
    /// The angular order agrees with an independent exact key: turn the direction clockwise by
    /// quarter turns until <c>x &gt; 0, y ≥ 0</c>, then compare (turns, slope <c>y/x</c>).
    /// </summary>
    [Fact]
    public void AngularOrder_FollowsTheAngle()
    {
        Gen.Select(Gen.Long[-6, 6].Array[2], Gen.Long[-6, 6].Array[2])
            .Where((pq, pr) => (pq[0] != 0 || pq[1] != 0) && (pr[0] != 0 || pr[1] != 0))
            .Sample((pq, pr) =>
            {
                var (turnsQ, yq, xq) = QuarterTurns(pq[0], pq[1]);
                var (turnsR, yr, xr) = QuarterTurns(pr[0], pr[1]);
                var expected = turnsQ != turnsR ? turnsQ.CompareTo(turnsR) : (yq * xr).CompareTo(yr * xq);
                return Math.Sign(Predicates.AngularOrder<Int128>(pq[0], pq[1], pr[0], pr[1])) == Math.Sign(expected);
            }, iter: Iterations);
    }

    /// <summary>Normals have components below <c>2^bits</c>, like a cut's normal (MODEL.md §8.2).</summary>
    [Fact]
    public void HalfSpaceTest_Int128_Equals_BigInteger_In3D()
    {
        Gen.Select(_component3D.Array[3], _component3D.Array[3], _component3D.Array[3])
            .Where((_, pq, pb) => VectorMath.Dot<BigInteger>(AsBig(pq), AsBig(pb)) > 0)
            .Sample((normal, pq, pb) =>
                Predicates.HalfSpaceLessSteep<Int128>(AsInt128(normal), AsInt128(pq), AsInt128(pb))
                == Predicates.HalfSpaceLessSteep<BigInteger>(AsBig(normal), AsBig(pq), AsBig(pb)), iter: Iterations);
    }

    /// <summary>
    /// When the test rules a half-space out, every direction <c>pr</c> in it is strictly less
    /// steep than <c>pq</c>: it fails P1, or P2 prefers <c>pq</c>.
    /// </summary>
    [Fact]
    public void HalfSpaceTest_RulesOutOnlyStrictlyLessSteepDirections()
    {
        Gen.Select(Gen.Long[-4, 4].Array[3], Gen.Long[-4, 4].Array[3], Gen.Long[-4, 4].Array[3], Gen.Long[-4, 4].Array[3])
            .Where((normal, pq, pr, pb) =>
                VectorMath.Dot<BigInteger>(AsBig(pq), AsBig(pb)) > 0
                && VectorMath.Dot<BigInteger>(AsBig(normal), AsBig(pr)) >= 0
                && pr.Any(x => x != 0))
            .Sample((normal, pq, pr, pb) =>
                !Predicates.HalfSpaceLessSteep<BigInteger>(AsBig(normal), AsBig(pq), AsBig(pb))
                || !Predicates.P1<BigInteger>(AsBig(pr), AsBig(pb))
                || Predicates.P2Cosine<BigInteger>(AsBig(pq), AsBig(pr), AsBig(pb)) > 0, iter: Iterations);
    }

    [Fact]
    public void P3_Int128_Equals_BigInteger()
    {
        Gen.Select(_component2D.Array[2], _component2D.Array[2])
            .Where((uv, _) => uv[0] != 0 || uv[1] != 0)
            .Sample((uv, ub) =>
            {
                var n = VectorMath.Dot<Int128>(AsInt128(ub), AsInt128(uv));
                var m = VectorMath.Dot<Int128>(AsInt128(uv), AsInt128(uv));
                var nBig = VectorMath.Dot<BigInteger>(AsBig(ub), AsBig(uv));
                var mBig = VectorMath.Dot<BigInteger>(AsBig(uv), AsBig(uv));
                return Predicates.P3(n, m) == Predicates.P3(nBig, mBig);
            }, iter: Iterations);
    }
}
