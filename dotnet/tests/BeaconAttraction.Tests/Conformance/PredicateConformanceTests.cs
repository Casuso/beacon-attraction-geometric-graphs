using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>
/// conformance/predicates: P1, P2 and P3 on explicit integer vectors, and the decisions of the
/// neighbor indexes (the angular order, the cube face, the half-space test).
/// </summary>
[Trait("Category", "Conformance")]
public class PredicateConformanceTests
{
    public static TheoryData<string> P1Cases() => CaseNames("predicates/p1.json");

    public static TheoryData<string> P2Cases() => CaseNames("predicates/p2.json");

    public static TheoryData<string> P3Cases() => CaseNames("predicates/p3.json");

    public static TheoryData<string> AngularOrderCases() => CaseNames("predicates/angular-order.json");

    public static TheoryData<string> CubeFaceCases() => CaseNames("predicates/cube-face.json");

    public static TheoryData<string> HalfSpaceCases() => CaseNames("predicates/half-space.json");

    [Theory]
    [MemberData(nameof(P1Cases))]
    public void P1(string name)
    {
        var c = Case("predicates/p1.json", name);
        var pb = Vector(c, "pb");
        var pq = Vector(c, "pq");
        var expected = c.GetProperty("expected").GetBoolean();

        Assert.Equal(expected, Predicates.P1<BigInteger>(pq, pb));
        if (FitsInt128(pb, pq))
        {
            Assert.Equal(expected, Predicates.P1<Int128>(ToInt128(pq), ToInt128(pb)));
        }
    }

    [Theory]
    [MemberData(nameof(P2Cases))]
    public void P2(string name)
    {
        var c = Case("predicates/p2.json", name);
        var pb = Vector(c, "pb");
        var pq = Vector(c, "pq");
        var pr = Vector(c, "pr");
        var expected = c.GetProperty("expected").GetInt32();

        // The JSON gives 1, -1 or 0; P2 promises only the sign, like CompareTo.
        Assert.Equal(expected, Math.Sign(Predicates.P2Cosine<BigInteger>(pq, pr, pb)));
        if (pb.Length == 2)
        {
            // conformance/README.md: 2D cases are checked with both forms.
            Assert.Equal(expected, Math.Sign(Predicates.P2Tangent<BigInteger>(pq[0], pq[1], pr[0], pr[1], pb[0], pb[1])));
        }
    }

    [Theory]
    [MemberData(nameof(P3Cases))]
    public void P3(string name)
    {
        var c = Case("predicates/p3.json", name);
        var u = Vector(c, "u");
        var v = Vector(c, "v");
        var b = Vector(c, "b");
        var expected = c.GetProperty("expected");

        BigInteger[] uv = [.. v.Zip(u, (end, start) => end - start)];
        BigInteger[] ub = [.. b.Zip(u, (end, start) => end - start)];
        var n = VectorMath.Dot<BigInteger>(ub, uv);
        var m = VectorMath.Dot<BigInteger>(uv, uv);

        Assert.Equal(expected.GetProperty("t").GetString(), Fraction(n, m));
        Assert.Equal(expected.GetProperty("region").GetString(), Predicates.P3(n, m) switch
        {
            P3Region.ReachU => "reach_u",
            P3Region.Interior => "interior",
            _ => "reach_v",
        });
    }

    [Theory]
    [MemberData(nameof(AngularOrderCases))]
    public void AngularOrder(string name)
    {
        var c = Case("predicates/angular-order.json", name);
        var pq = Vector(c, "pq");
        var pr = Vector(c, "pr");
        var expected = c.GetProperty("expected").GetInt32();

        // The JSON gives 1, -1 or 0; the order promises only the sign, like CompareTo.
        Assert.Equal(expected, Math.Sign(Predicates.AngularOrder(pq[0], pq[1], pr[0], pr[1])));
        if (FitsInt128(pq, pr))
        {
            Assert.Equal(expected, Math.Sign(Predicates.AngularOrder((Int128)pq[0], (Int128)pq[1], (Int128)pr[0], (Int128)pr[1])));
        }
    }

    [Theory]
    [MemberData(nameof(CubeFaceCases))]
    public void CubeFace(string name)
    {
        var c = Case("predicates/cube-face.json", name);
        var pq = Vector(c, "pq");
        var expected = c.GetProperty("expected");
        var face = new CubeFace(expected.GetProperty("axis").GetInt32(), expected.GetProperty("sign").GetInt32());

        Assert.Equal(face, Predicates.Face<BigInteger>(pq));
        if (FitsInt128(pq))
        {
            Assert.Equal(face, Predicates.Face<Int128>(ToInt128(pq)));
        }
    }

    [Theory]
    [MemberData(nameof(HalfSpaceCases))]
    public void HalfSpace(string name)
    {
        var c = Case("predicates/half-space.json", name);
        var h = Vector(c, "h");
        var pq = Vector(c, "pq");
        var pb = Vector(c, "pb");
        var expected = c.GetProperty("expected").GetBoolean();

        Assert.Equal(expected, Predicates.HalfSpaceLessSteep<BigInteger>(h, pq, pb));
        if (FitsInt128(h, pq, pb))
        {
            Assert.Equal(expected, Predicates.HalfSpaceLessSteep<Int128>(ToInt128(h), ToInt128(pq), ToInt128(pb)));
        }
    }

    private static TheoryData<string> CaseNames(string file)
    {
        using var doc = ConformanceFiles.Load(file);
        return new(doc.RootElement.GetProperty("cases").EnumerateArray()
            .Select(c => c.GetProperty("name").GetString()!));
    }

    private static JsonElement Case(string file, string name)
    {
        using var doc = ConformanceFiles.Load(file);
        return doc.RootElement.GetProperty("cases").EnumerateArray()
            .Single(c => c.GetProperty("name").GetString() == name).Clone();
    }

    private static BigInteger[] Vector(JsonElement c, string property) =>
        [.. c.GetProperty(property).EnumerateArray()
            .Select(x => BigInteger.Parse(x.GetString()!, CultureInfo.InvariantCulture))];

    private static bool FitsInt128(params BigInteger[][] vectors) =>
        vectors.All(v => v.All(x => BigInteger.Abs(x) < (BigInteger.One << 62)));

    private static Int128[] ToInt128(BigInteger[] v) => [.. v.Select(x => (Int128)x)];

    private static string Fraction(BigInteger numerator, BigInteger denominator)
    {
        var gcd = BigInteger.GreatestCommonDivisor(numerator, denominator);
        var (n, d) = (numerator / gcd, denominator / gcd);
        if (d.Sign < 0)
        {
            (n, d) = (-n, -d);
        }

        return d.IsOne
            ? n.ToString(CultureInfo.InvariantCulture)
            : $"{n.ToString(CultureInfo.InvariantCulture)}/{d.ToString(CultureInfo.InvariantCulture)}";
    }
}
