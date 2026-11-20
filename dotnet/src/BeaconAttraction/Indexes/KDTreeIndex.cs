using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Indexes;

/// <summary>
/// The cone k-d tree (MODEL.md §7), for 3D; it is defined in any dimension from 3. Each
/// vertex's neighbors are grouped by the face of the cube their direction points through, and
/// each face's neighbors are arranged as a k-d tree on their face coordinates.
/// </summary>
/// <remarks>
/// The arrangement is the graph's own neighbor array, reordered once by <see cref="Build"/>.
/// The tree needs no nodes: every part of it is a range of a vertex's run. A part that is not
/// a leaf has its cut's neighbor <c>w</c> in the middle, the lower part before it and the
/// upper part after it, on the axis its depth gives (<see cref="CutAxis"/>). So the index
/// holds only where each face's range starts.
/// </remarks>
internal sealed class KDTreeIndex : NeighborIndex
{
    /// <summary>A part with at most this many neighbors is a leaf, scanned neighbor by neighbor.</summary>
    public const int DefaultLeafSize = 8;

    // Per vertex, FaceCount + 1 offsets into its run: face f's neighbors are
    // [starts[f], starts[f + 1]), and the last offset is the vertex's degree.
    private readonly int[] _faceStarts;

    private KDTreeIndex(IGraphView graph, int[] faceStarts, int leafSize)
        : base(graph)
    {
        _faceStarts = faceStarts;
        LeafSize = leafSize;
    }

    /// <summary>A part with at most this many neighbors is a leaf. A vertex with at most this many neighbors is scanned.</summary>
    public int LeafSize { get; }

    /// <summary>The number of faces of the cube: <c>2d</c>.</summary>
    public int FaceCount => 2 * Graph.Dimension;

    /// <summary>
    /// The axis of a cut at <paramref name="depth"/> (0 for a face's first cut): the axes other
    /// than the face's own, in increasing order, then again (MODEL.md §7).
    /// </summary>
    public static int CutAxis(CubeFace face, int depth, int dimension)
    {
        var axis = depth % (dimension - 1);
        return axis < face.Axis ? axis : axis + 1;
    }

    /// <summary>
    /// Arranges every vertex's neighbors, in place, as its cone k-d tree, and returns the index
    /// over them. It computes in the arithmetic of the graph's queries, which the face
    /// coordinate order's bound always allows (MODEL.md §8.2).
    /// </summary>
    /// <param name="graph">A graph of dimension 3 or more whose neighbor array is <paramref name="neighbors"/>.</param>
    /// <param name="neighbors">The neighbors of <c>v</c> are <c>neighbors[start[v] .. start[v + 1]]</c>.</param>
    /// <param name="start">Where each vertex's neighbors start, then their total.</param>
    /// <param name="leafSize">The most neighbors a leaf holds (at least 1).</param>
    public static KDTreeIndex Build(IGraphView graph, Span<int> neighbors, ReadOnlySpan<int> start, int leafSize = DefaultLeafSize)
    {
        if (graph.Dimension < 3)
        {
            throw new ArgumentException("The cone k-d tree is for graphs of dimension 3 or more.", nameof(graph));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(leafSize, 1);

        var vertexCount = start.Length - 1;
        var stride = (2 * graph.Dimension) + 1;
        var faceStarts = new int[vertexCount * stride];

        // Each vertex writes only its own run and its own face starts, so this loop can run in
        // parallel.
        for (var v = 0; v < vertexCount; v++)
        {
            var run = neighbors[start[v]..start[v + 1]];
            var starts = faceStarts.AsSpan(v * stride, stride);
            if (graph.QueryArithmetic == ArithmeticPath.BigInteger)
            {
                Arrange<BigInteger>(graph, v, run, starts, leafSize);
            }
            else
            {
                Arrange<Int128>(graph, v, run, starts, leafSize);
            }
        }

        return new KDTreeIndex(graph, faceStarts, leafSize);
    }

    /// <summary>
    /// Where each face's neighbors start in the run of <paramref name="u"/>: face <c>f</c> is
    /// <c>[starts[f], starts[f + 1])</c>, and the last entry is the degree.
    /// </summary>
    public ReadOnlySpan<int> FaceStarts(int u) => _faceStarts.AsSpan(u * (FaceCount + 1), FaceCount + 1);

    public override NeighborSearch<T> CreateSearch<T>(int beacon) => new KDTreeSearch<T>(Graph, this, beacon);

    /// <summary>Groups the neighbors of <paramref name="u"/> by face, then arranges each face as a k-d tree.</summary>
    private static void Arrange<T>(IGraphView graph, int u, Span<int> neighbors, Span<int> faceStarts, int leafSize)
        where T : IBinaryInteger<T>
    {
        var dimension = graph.Dimension;
        var faceCount = 2 * dimension;

        // Each neighbor with its direction uv and its face, measured once.
        var directions = new T[neighbors.Length][];
        var faces = new int[neighbors.Length];
        for (var k = 0; k < neighbors.Length; k++)
        {
            directions[k] = new T[dimension];
            VectorMath.Direction(graph.ScaledCoordinates(u), graph.ScaledCoordinates(neighbors[k]), directions[k]);
            faces[k] = Predicates.Face<T>(directions[k]).Index;
        }

        // Group by face (a counting sort): count each face, then turn the counts into starts.
        faceStarts.Clear();
        foreach (var face in faces)
        {
            faceStarts[face + 1]++;
        }

        for (var f = 0; f < faceCount; f++)
        {
            faceStarts[f + 1] += faceStarts[f];
        }

        var arranged = new (int Vertex, T[] Direction)[neighbors.Length];
        var next = faceStarts[..faceCount].ToArray();
        for (var k = 0; k < neighbors.Length; k++)
        {
            arranged[next[faces[k]]++] = (neighbors[k], directions[k]);
        }

        for (var f = 0; f < faceCount; f++)
        {
            ArrangePart(arranged.AsSpan(faceStarts[f]..faceStarts[f + 1]), CubeFace.FromIndex(f), depth: 0, dimension, leafSize);
        }

        for (var k = 0; k < neighbors.Length; k++)
        {
            neighbors[k] = arranged[k].Vertex;
        }
    }

    /// <summary>
    /// Arranges one part of a face: sorted by the face coordinate of its cut, so the middle
    /// neighbor <c>w</c> (at <c>length / 2</c>) has the neighbors at most its coordinate before
    /// it, and those at least its coordinate after it. <c>w</c> stays in place, and the parts
    /// before and after it are arranged the same way one level deeper. The search reads the
    /// part the same way.
    /// </summary>
    private static void ArrangePart<T>(Span<(int Vertex, T[] Direction)> part, CubeFace face, int depth, int dimension, int leafSize)
        where T : IBinaryInteger<T>
    {
        if (part.Length <= leafSize)
        {
            return;
        }

        var axis = CutAxis(face, depth, dimension);
        part.Sort((v, w) => Predicates.FaceCoordinateOrder<T>(v.Direction, w.Direction, face, axis));

        var middle = part.Length / 2;
        ArrangePart(part[..middle], face, depth + 1, dimension, leafSize);
        ArrangePart(part[(middle + 1)..], face, depth + 1, dimension, leafSize);
    }
}
