using System.Numerics;
using BeaconAttraction.Numerics;
using CsCheck;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// The Int128 path agrees with BigInteger (reference mode), and the two P2 forms agree in 2D.
/// Components go up to the 2D bound of MODEL.md §8.2 (b = 31), mixed with small values so
/// that ties and right angles occur.
/// </summary>
public class PredicateProperties
{
    private const long Iterations = 20_000;

    private const long Max2D = (1L << 31) - 1;   // b = 31
    private const long Max3D = (1L << 20) - 1;   // b = 20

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

    [Fact]
    public void P1_Int128_Equals_BigInteger()
    {
        Gen.Select(_component2D.Array[2], _component2D.Array[2]).Sample((r, g) =>
            Predicates.P1<Int128>(AsInt128(r), AsInt128(g)) == Predicates.P1<BigInteger>(AsBig(r), AsBig(g)), iter: Iterations);
    }

    [Fact]
    public void P2_TangentForm_Equals_CosineForm_And_Int128_Equals_BigInteger_In2D()
    {
        Gen.Select(_component2D.Array[2], _component2D.Array[2], _component2D.Array[2])
            .Where((r1, r2, g) =>
                Predicates.Dot<BigInteger>(AsBig(r1), AsBig(g)) > 0 && Predicates.Dot<BigInteger>(AsBig(r2), AsBig(g)) > 0)
            .Sample((r1, r2, g) =>
            {
                var tangent = Math.Sign(Predicates.P2Tangent<Int128>(r1[0], r1[1], r2[0], r2[1], g[0], g[1]));
                var tangentBig = Math.Sign(Predicates.P2Tangent<BigInteger>(r1[0], r1[1], r2[0], r2[1], g[0], g[1]));
                var cosineBig = Math.Sign(Predicates.P2Cosine<BigInteger>(AsBig(r1), AsBig(r2), AsBig(g)));
                return tangent == tangentBig && tangent == cosineBig;
            }, iter: Iterations);
    }

    [Fact]
    public void P2_CosineForm_Int128_Equals_BigInteger_In3D()
    {
        Gen.Select(_component3D.Array[3], _component3D.Array[3], _component3D.Array[3])
            .Where((r1, r2, g) =>
                Predicates.Dot<BigInteger>(AsBig(r1), AsBig(g)) > 0 && Predicates.Dot<BigInteger>(AsBig(r2), AsBig(g)) > 0)
            .Sample((r1, r2, g) =>
                Math.Sign(Predicates.P2Cosine<Int128>(AsInt128(r1), AsInt128(r2), AsInt128(g)))
                == Math.Sign(Predicates.P2Cosine<BigInteger>(AsBig(r1), AsBig(r2), AsBig(g))), iter: Iterations);
    }

    [Fact]
    public void P2_IsAntisymmetric()
    {
        Gen.Select(_component2D.Array[2], _component2D.Array[2], _component2D.Array[2])
            .Where((r1, r2, g) =>
                Predicates.Dot<BigInteger>(AsBig(r1), AsBig(g)) > 0 && Predicates.Dot<BigInteger>(AsBig(r2), AsBig(g)) > 0)
            .Sample((r1, r2, g) =>
                Math.Sign(Predicates.P2Cosine<BigInteger>(AsBig(r1), AsBig(r2), AsBig(g)))
                == -Math.Sign(Predicates.P2Cosine<BigInteger>(AsBig(r2), AsBig(r1), AsBig(g))), iter: Iterations);
    }

    [Fact]
    public void P3_Int128_Equals_BigInteger()
    {
        Gen.Select(_component2D.Array[2], _component2D.Array[2])
            .Where((r, _) => r[0] != 0 || r[1] != 0)
            .Sample((r, s) =>
            {
                var n = Predicates.Dot<Int128>(AsInt128(s), AsInt128(r));
                var m = Predicates.Dot<Int128>(AsInt128(r), AsInt128(r));
                var nBig = Predicates.Dot<BigInteger>(AsBig(s), AsBig(r));
                var mBig = Predicates.Dot<BigInteger>(AsBig(r), AsBig(r));
                return Predicates.P3(n, m) == Predicates.P3(nBig, mBig);
            }, iter: Iterations);
    }
}
