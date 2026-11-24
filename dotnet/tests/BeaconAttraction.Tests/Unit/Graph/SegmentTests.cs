namespace BeaconAttraction.Tests.Unit.Graph;

/// <summary>
/// The values that name links: a segment and an edge have no direction and keep the smaller id
/// first; an arc keeps its direction and shares its segment with the opposite arc.
/// </summary>
public class SegmentTests
{
    [Fact]
    public void Segment_KeepsTheSmallerIdFirst()
    {
        var segment = new Segment(4, 1);
        var (u, v) = segment;

        Assert.Equal((1, 4), (segment.U, segment.V));
        Assert.Equal((1, 4), (u, v));
        Assert.Equal(new Segment(1, 4), segment);
        Assert.Equal(new Segment(1, 4).GetHashCode(), segment.GetHashCode());
        Assert.Equal("Segment { U = 1, V = 4 }", segment.ToString());
    }

    [Fact]
    public void Edge_KeepsTheSmallerIdFirst_AndLiesOnItsSegment()
    {
        var edge = new Edge(4, 1);

        Assert.Equal((1, 4), (edge.U, edge.V));
        Assert.Equal(new Edge(1, 4), edge);
        Assert.Equal(new Segment(1, 4), edge.Segment);
        Assert.Equal("Edge { U = 1, V = 4 }", edge.ToString());
    }

    [Fact]
    public void Arc_KeepsItsDirection_AndSharesItsSegmentWithTheOppositeArc()
    {
        var arc = new Arc(4, 1);

        Assert.Equal((4, 1), (arc.U, arc.V));
        Assert.NotEqual(new Arc(1, 4), arc);
        Assert.Equal(new Segment(1, 4), arc.Segment);
        Assert.Equal(new Arc(1, 4).Segment, arc.Segment);
        Assert.Equal("Arc { U = 4, V = 1 }", arc.ToString());
    }
}
