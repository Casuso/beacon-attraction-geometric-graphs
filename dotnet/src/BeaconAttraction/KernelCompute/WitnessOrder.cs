namespace BeaconAttraction.KernelCompute;

/// <summary>
/// The order in which witnesses are tried by the kernel test (MODEL.md §9): a list of vertex
/// ids, linked through two arrays, so moving a witness to the front costs <c>O(1)</c>.
/// </summary>
internal sealed class WitnessOrder
{
    private readonly int[] _next;
    private readonly int[] _previous;

    /// <summary>Creates the list in the given order. Ids must be below <paramref name="vertexCount"/>.</summary>
    public WitnessOrder(IReadOnlyList<int> initial, int vertexCount)
    {
        _next = new int[vertexCount];
        _previous = new int[vertexCount];
        First = initial.Count > 0 ? initial[0] : -1;
        for (var i = 0; i < initial.Count; i++)
        {
            _previous[initial[i]] = i > 0 ? initial[i - 1] : -1;
            _next[initial[i]] = i + 1 < initial.Count ? initial[i + 1] : -1;
        }
    }

    /// <summary>The first witness, or -1 when the list is empty.</summary>
    public int First { get; private set; }

    /// <summary>The witness after <paramref name="v"/>, or -1 at the end.</summary>
    public int Next(int v) => _next[v];

    /// <summary>Moves <paramref name="v"/> (in the list) to the front.</summary>
    public void MoveToFront(int v)
    {
        if (v == First)
        {
            return;
        }

        // Unlink v; it is not first, so it has a previous witness.
        var previous = _previous[v];
        var next = _next[v];
        _next[previous] = next;
        if (next >= 0)
        {
            _previous[next] = previous;
        }

        // Link it before the old first.
        _previous[v] = -1;
        _next[v] = First;
        _previous[First] = v;
        First = v;
    }

    /// <summary>The witnesses, first to last.</summary>
    public IEnumerable<int> All()
    {
        for (var v = First; v >= 0; v = _next[v])
        {
            yield return v;
        }
    }
}
