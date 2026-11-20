namespace BeaconAttraction.Parallelism;

/// <summary>
/// A loop over <c>0 .. count − 1</c> that runs in parallel when the caller asks for it (a
/// <see cref="ParallelOptions"/>) and the loop is long enough to pay off; otherwise a plain
/// sequential loop. Either way each index runs exactly once, so a body that writes only its
/// own entries gives the same result.
/// </summary>
internal static class ParallelLoop
{
    /// <summary>
    /// Below this many iterations a loop runs sequentially, even when parallel is asked for.
    /// Provisional, to be set by benchmarks.
    /// </summary>
    public const int MinParallelCount = 1024;

    /// <summary>Runs <paramref name="body"/> for every index.</summary>
    public static void For(int count, ParallelOptions? parallel, Action<int> body)
    {
        if (parallel is null || count < MinParallelCount)
        {
            for (var i = 0; i < count; i++)
            {
                body(i);
            }

            return;
        }

        Parallel.For(0, count, parallel, body);
    }

    /// <summary>
    /// Runs <paramref name="body"/> for every index, with one state per thread made by
    /// <paramref name="createLocal"/> (for example, a neighbor search, which is not
    /// thread-safe). Sequentially, a single state serves every index.
    /// </summary>
    public static void For<TLocal>(int count, ParallelOptions? parallel, Func<TLocal> createLocal, Action<int, TLocal> body)
    {
        if (parallel is null || count < MinParallelCount)
        {
            var local = createLocal();
            for (var i = 0; i < count; i++)
            {
                body(i, local);
            }

            return;
        }

        Parallel.For(
            0,
            count,
            parallel,
            createLocal,
            (i, _, local) =>
            {
                body(i, local);
                return local;
            },
            _ => { });
    }
}
