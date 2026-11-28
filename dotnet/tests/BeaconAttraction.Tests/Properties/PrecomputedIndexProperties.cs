using BeaconAttraction.Parallelism;
using CsCheck;
using static BeaconAttraction.Tests.Properties.TreeText;

namespace BeaconAttraction.Tests.Properties;

/// <summary>
/// A copy with every step precomputed answers every query as the copy that computes them
/// (docs/CSHARP-API.md, "Precomputed steps"), sequentially and in parallel. The graphs are small
/// (at most 196 vertices, since the index holds V² steps), so a second copy gets tiny parallel
/// thresholds, and its parallel paths run too.
/// </summary>
public class PrecomputedIndexProperties
{
    private const long Iterations = 40;

    private static readonly ParallelOptions _parallel = new() { MaxDegreeOfParallelism = 4 };

    private static readonly ParallelThresholds _tiny = new(StepLoop: 8, TreeLevel: 8, KernelLoop: 2, SequentialWitnesses: 4);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EveryQuery_IsThatOfTheComputedSteps(int dimension)
    {
        Gen.Select(GraphGen(dimension), Gen.Int[0, 1_000_000].Array[2]).Sample((g, picks) =>
        {
            var expected = Answers(g.ToFrozen(), parallel: null, picks);
            Assert.Equal(expected, Answers(g.ToFrozen(NeighborIndexKind.Precomputed), parallel: null, picks));
            Assert.Equal(expected, Answers(g.ToFrozen(NeighborIndexKind.Precomputed, _parallel), _parallel, picks));

            var tiny = new FrozenGeometricGraph(new FrozenGraph(g.Engine, index: NeighborIndexKind.Precomputed, thresholds: _tiny, parallel: _parallel));
            Assert.Equal(expected, Answers(tiny, parallel: null, picks));
            Assert.Equal(expected, Answers(tiny, _parallel, picks));
        }, iter: Iterations);
    }

    /// <summary>
    /// The same graphs as directed graphs, with a quarter of their arcs removed, so most of
    /// their links are one-way and the trees grow along in-neighbors that differ from the
    /// out-neighbors.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void EveryQuery_IsThatOfTheComputedSteps_Directed(int dimension)
    {
        Gen.Select(GraphGen(dimension), Gen.UInt, Gen.Int[0, 1_000_000].Array[2]).Sample((g, seed, picks) =>
        {
            var d = RandomGraphs.WithoutSomeArcs(g.ToDirected(), (int)seed, chance: 0.25);
            var expected = Answers(d.ToFrozen(), parallel: null, picks);
            Assert.Equal(expected, Answers(d.ToFrozen(NeighborIndexKind.Precomputed), parallel: null, picks));
            Assert.Equal(expected, Answers(d.ToFrozen(NeighborIndexKind.Precomputed, _parallel), _parallel, picks));

            var tiny = new FrozenDirectedGeometricGraph(new FrozenGraph(d.Engine, index: NeighborIndexKind.Precomputed, thresholds: _tiny, parallel: _parallel));
            Assert.Equal(expected, Answers(tiny, parallel: null, picks));
            Assert.Equal(expected, Answers(tiny, _parallel, picks));
        }, iter: Iterations);
    }

    /// <summary>The kernels, and for every beacon its forest, its tree, a vertex's tree and path, and both kernel tests.</summary>
    private static List<string> Answers(IAttractionGraph graph, ParallelOptions? parallel, int[] picks)
    {
        var answers = new List<string>
        {
            string.Join(" ", graph.Kernel(parallel)),
            string.Join(" ", graph.ComponentKernel(picks[0] % graph.VertexCount, parallel)),
        };
        for (var b = 0; b < graph.VertexCount; b++)
        {
            var vertex = (picks[1] + b) % graph.VertexCount;
            answers.Add(Describe(graph.AttractionForest(b, parallel)));
            answers.Add(Describe(graph.AttractionBeaconTree(b, parallel)));
            answers.Add(Describe(graph.AttractionTree(b, vertex, parallel)));
            answers.Add(Describe(graph.AttractionPath(b, vertex)));
            answers.Add($"{graph.IsInKernel(b, parallel)} {graph.IsInComponentKernel(b, parallel)}");
        }

        return answers;
    }

    /// <summary>
    /// Either a grid with every point joined to all its neighbors (wide trees and non-empty
    /// kernels; 6 to 14 points a side in 1D and 2D, 3 to 5 in 3D, 3 in 4D), or 10 to 80
    /// distinct random points of [−6, 6]^d (at most 13 in 1D) with random edges (ties, dead
    /// points, several components). Edges the graph rejects are skipped.
    /// </summary>
    private static Gen<GeometricGraph> GraphGen(int dimension) =>
        Gen.Select(Gen.Bool, Gen.UInt).Select((grid, seed) => grid ? Grid(dimension, seed) : Random(dimension, seed));

    private static GeometricGraph Grid(int dimension, uint seed)
    {
        var random = new Random((int)seed);
        var side = dimension switch
        {
            <= 2 => random.Next(6, 15),
            3 => random.Next(3, 6),
            _ => 3,
        };
        var count = (int)Math.Pow(side, dimension);
        var g = new GeometricGraph(dimension, decimals: 0);
        for (var id = 0; id < count; id++)
        {
            g.AddVertex([.. Cell(id, side, dimension).Select(i => (decimal)i)]);
        }

        for (var u = 0; u < count; u++)
        {
            for (var v = u + 1; v < count; v++)
            {
                if (Cell(u, side, dimension).Zip(Cell(v, side, dimension)).All(p => Math.Abs(p.First - p.Second) <= 1))
                {
                    g.AddEdge(u, v);
                }
            }
        }

        return g;
    }

    private static GeometricGraph Random(int dimension, uint seed)
    {
        var random = new Random((int)seed);
        var g = new GeometricGraph(dimension, decimals: 0);
        var points = new HashSet<string>();
        var target = Math.Min(random.Next(10, 81), (int)Math.Pow(13, dimension));   // 13 coordinates per axis
        while (g.VertexCount < target)
        {
            var p = Enumerable.Range(0, dimension).Select(_ => (decimal)random.Next(-6, 7)).ToArray();
            if (points.Add(string.Join(",", p)))
            {
                g.AddVertex(p);
            }
        }

        for (var i = 0; i < 3 * g.VertexCount; i++)
        {
            var (u, v) = (random.Next(g.VertexCount), random.Next(g.VertexCount));
            if (u != v)
            {
                try
                {
                    g.AddEdge(u, v);
                }
                catch (GraphValidationException)
                {
                }
            }
        }

        return g;
    }

    /// <summary>The grid cell of vertex <paramref name="id"/>: its coordinates, base <paramref name="side"/>.</summary>
    private static int[] Cell(int id, int side, int dimension)
    {
        var cell = new int[dimension];
        for (var i = 0; i < dimension; i++)
        {
            cell[i] = id % side;
            id /= side;
        }

        return cell;
    }
}
