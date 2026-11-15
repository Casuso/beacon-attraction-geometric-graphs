using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Tests.Conformance;

/// <summary>conformance/predicates: P1, P2 and P3 on explicit integer vectors.</summary>
[Trait("Category", "Conformance")]
public class PredicateConformanceTests
{
    public static TheoryData<string> P1Cases() => CaseNames("predicates/p1.json");

    public static TheoryData<string> P2Cases() => CaseNames("predicates/p2.json");

    public static TheoryData<string> P3Cases() => CaseNames("predicates/p3.json");

    [Theory]
    [MemberData(nameof(P1Cases))]
    public void P1(string name)
    {
        var c = Case("predicates/p1.json", name);
        var g = Vector(c, "g");
        var r = Vector(c, "r");
        var expected = c.GetProperty("expected").GetBoolean();

        Assert.Equal(expected, Predicates.P1<BigInteger>(r, g));
        if (FitsInt128(g, r))
        {
            Assert.Equal(expected, Predicates.P1<Int128>(ToInt128(r), ToInt128(g)));
        }
    }

    [Theory]
    [MemberData(nameof(P2Cases))]
    public void P2(string name)
    {
        var c = Case("predicates/p2.json", name);
        var g = Vector(c, "g");
        var r1 = Vector(c, "r1");
        var r2 = Vector(c, "r2");
        var expected = c.GetProperty("expected").GetInt32();

        // The JSON gives 1, -1 or 0; P2 promises only the sign, like CompareTo.
        Assert.Equal(expected, Math.Sign(Predicates.P2Cosine<BigInteger>(r1, r2, g)));
        if (g.Length == 2)
        {
            // conformance/README.md: 2D cases are checked with both forms.
            Assert.Equal(expected, Math.Sign(Predicates.P2Tangent<BigInteger>(r1[0], r1[1], r2[0], r2[1], g[0], g[1])));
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

        BigInteger[] r = [.. v.Zip(u, (x, y) => x - y)];
        BigInteger[] s = [.. b.Zip(u, (x, y) => x - y)];
        var n = Predicates.Dot<BigInteger>(s, r);
        var m = Predicates.Dot<BigInteger>(r, r);

        Assert.Equal(expected.GetProperty("t").GetString(), Fraction(n, m));
        Assert.Equal(expected.GetProperty("region").GetString(), Predicates.P3(n, m) switch
        {
            P3Region.ReachU => "reach_u",
            P3Region.Interior => "interior",
            _ => "reach_v",
        });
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
