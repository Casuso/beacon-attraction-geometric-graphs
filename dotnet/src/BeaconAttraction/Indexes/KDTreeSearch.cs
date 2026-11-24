using System.Numerics;
using BeaconAttraction.Numerics;

namespace BeaconAttraction.Indexes;

/// <summary>
/// The steepest neighbor by searching the cone k-d tree (MODEL.md §7): down toward <c>ub</c>,
/// then back up, skipping every face and every side of a cut that the half-space test proves
/// strictly less steep than the steepest neighbor so far. Usually <c>O(log deg u)</c> per
/// step, <c>O(deg u)</c> at worst. A vertex with few out-neighbors is scanned instead
/// (<see cref="KDTreeIndex.ScanOutDegree"/>).
/// </summary>
internal sealed class KDTreeSearch<T>(IGraphView graph, KDTreeIndex index, int beacon) : GeometricSearch<T>(graph, beacon)
    where T : IBinaryInteger<T>
{
    private readonly T[] _uw = new T[graph.Dimension];   // w − u, for the neighbor a cut goes through
    private T _ubSquaredLength = T.Zero;                 // |ub|², for the half-space test
    private T _sineTerm = T.Zero;                        // |uv|²·|ub|² − (uv·ub)² of the steepest so far
    private bool _sineTermStale;                         // the steepest changed since _sineTerm was computed

    /// <inheritdoc/>
    protected override void FindSteepest(int u)
    {
        var neighbors = Graph.OutNeighborSpan(u);
        if (neighbors.Length <= index.ScanOutDegree)
        {
            foreach (var v in neighbors)
            {
                Consider(v);   // few neighbors: the linear scan is faster, and the vertex has no tree
            }

            return;
        }

        _ubSquaredLength = VectorMath.Dot(UB, UB);
        _sineTermStale = true;
        var faceStarts = index.FaceStarts(u);

        // The face of ub first: its neighbors are the closest to ub, so they give a steepest
        // neighbor that rules out the most.
        var first = Predicates.Face(UB);
        SearchPart(u, neighbors[faceStarts[first.Index]..faceStarts[first.Index + 1]], first, depth: 0);

        for (var f = 0; f < index.FaceCount; f++)
        {
            var face = CubeFace.FromIndex(f);
            var part = neighbors[faceStarts[f]..faceStarts[f + 1]];
            if (f != first.Index && !part.IsEmpty && FaceMayHoldSteepest(face))
            {
                SearchPart(u, part, face, depth: 0);
            }
        }
    }

    /// <summary>
    /// Searches one part of a face's tree: a leaf is scanned. Otherwise its cut's neighbor is
    /// considered, then the side of the cut that holds <c>ub</c>, then the other side unless the
    /// half-space test rules it out.
    /// </summary>
    private void SearchPart(int u, ReadOnlySpan<int> part, CubeFace face, int depth)
    {
        if (part.Length <= index.LeafSize)
        {
            foreach (var v in part)
            {
                _sineTermStale |= Consider(v);
            }

            return;
        }

        // The cut through the middle neighbor w, on axis j of face (i, s): the plane h·up = 0
        // with h = |uwᵢ|·eⱼ − s·uwⱼ·eᵢ. The lower part, before w, lies in h·up ≤ 0, and the
        // upper part, after w, in h·up ≥ 0 (KDTreeIndex arranged them so).
        var middle = part.Length / 2;
        var w = part[middle];
        _sineTermStale |= Consider(w);

        var j = KDTreeIndex.CutAxis(face, depth, Graph.Dimension);
        var i = face.Axis;
        Direction(u, w, _uw);
        var uwI = T.Abs(_uw[i]);
        var signedUwJ = face.Sign > 0 ? _uw[j] : -_uw[j];   // s·uwⱼ
        var normalDot = checked(checked(uwI * UB[j]) - checked(signedUwJ * UB[i]));   // h·ub
        var normalSquaredLength = checked(checked(uwI * uwI) + checked(_uw[j] * _uw[j]));   // |h|²

        var lower = part[..middle];
        var upper = part[(middle + 1)..];
        var ubIsUpper = normalDot >= T.Zero;
        SearchPart(u, ubIsUpper ? upper : lower, face, depth + 1);

        // The other side lies in the half-space on the other side of the cut, whose normal's dot
        // with ub is −|h·ub|.
        if (MayHoldSteepest(-T.Abs(normalDot), normalSquaredLength))
        {
            SearchPart(u, ubIsUpper ? lower : upper, face, depth + 1);
        }
    }

    /// <summary>
    /// Whether face <c>(i, s)</c> may hold a neighbor at least as steep as the steepest so far:
    /// false when the half-space test rules out one of its bounding half-spaces,
    /// <c>s·upᵢ ≥ 0</c>, and <c>s·upᵢ − upⱼ ≥ 0</c>, <c>s·upᵢ + upⱼ ≥ 0</c> for every other axis
    /// <c>j</c> (MODEL.md §7).
    /// </summary>
    private bool FaceMayHoldSteepest(CubeFace face)
    {
        var signedUbI = face.Sign > 0 ? UB[face.Axis] : -UB[face.Axis];   // s·ubᵢ
        if (!MayHoldSteepest(signedUbI, T.One))
        {
            return false;
        }

        var two = T.One + T.One;
        for (var j = 0; j < Graph.Dimension; j++)
        {
            if (j == face.Axis)
            {
                continue;
            }

            if (!MayHoldSteepest(checked(signedUbI - UB[j]), two) || !MayHoldSteepest(checked(signedUbI + UB[j]), two))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Whether the half-space <c>h·up ≥ 0</c>, given <c>h·ub</c> and <c>|h|²</c>, may hold a
    /// neighbor at least as steep as the steepest so far. Before any neighbor descends,
    /// nothing is ruled out. The steepest neighbor's part of the test is computed once per
    /// steepest neighbor, when a test first needs it, not in every test.
    /// </summary>
    private bool MayHoldSteepest(T normalDot, T normalSquaredLength)
    {
        if (!HasSteepest || normalDot >= T.Zero)
        {
            return true;   // nothing descends yet, or ub is in the half-space or on its plane
        }

        if (_sineTermStale)
        {
            _sineTerm = checked(checked(SteepestSquaredLength * _ubSquaredLength) - checked(SteepestDot * SteepestDot));
            _sineTermStale = false;
        }

        return !Predicates.HalfSpaceLessSteep(normalDot, normalSquaredLength, SteepestSquaredLength, _sineTerm);
    }
}
