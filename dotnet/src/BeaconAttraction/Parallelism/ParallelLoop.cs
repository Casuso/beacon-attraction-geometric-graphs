namespace BeaconAttraction.Parallelism;

/// <summary>
/// A loop over <c>0 .. count − 1</c> that runs in parallel when the caller asks for it (a
/// <see cref="ParallelOptions"/>) and the loop is long enough to pay off; otherwise a plain
/// sequential loop. Either way each index runs exactly once, so a body that writes only its
/// own entries gives the same result, and the options' cancellation token is checked at each
/// index: <c>Parallel.For</c> checks it, and so does the plain loop.
/// </summary>
internal static class ParallelLoop
{
    /// <summary>
    /// Below this many iterations a loop runs sequentially, even when parallel is asked for. It
    /// suits iterations of about one steepest step; a loop with heavier iterations passes its
    /// own minimum. Measured (docs/research/parallel-benchmarks.md): a parallel loop costs about
    /// 5–8 µs to start, and at 256 single steps it is already about twice as fast.
    /// </summary>
    public const int MinParallelCount = 256;

    /// <summary>Runs <paramref name="body"/> for every index.</summary>
    public static void For(int count, ParallelOptions? parallel, Action<int> body, int minParallelCount = MinParallelCount)
    {
        if (parallel is null || count < minParallelCount)
        {
            var token = parallel?.CancellationToken ?? CancellationToken.None;
            for (var i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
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
    public static void For<TLocal>(
        int count,
        ParallelOptions? parallel,
        Func<TLocal> createLocal,
        Action<int, TLocal> body,
        int minParallelCount = MinParallelCount)
    {
        if (parallel is null || count < minParallelCount)
        {
            var token = parallel?.CancellationToken ?? CancellationToken.None;
            var local = createLocal();
            for (var i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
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

    /// <summary>
    /// Whether <paramref name="predicate"/> holds for some index, with one state per thread as
    /// in <see cref="For{TLocal}"/>. It stops at the first index found; in parallel, the other
    /// threads stop soon after.
    /// </summary>
    public static bool Any<TLocal>(
        int count,
        ParallelOptions? parallel,
        Func<TLocal> createLocal,
        Func<int, TLocal, bool> predicate,
        int minParallelCount = MinParallelCount)
    {
        if (parallel is null || count < minParallelCount)
        {
            var token = parallel?.CancellationToken ?? CancellationToken.None;
            var local = createLocal();
            for (var i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                if (predicate(i, local))
                {
                    return true;
                }
            }

            return false;
        }

        var found = false;
        Parallel.For(
            0,
            count,
            parallel,
            createLocal,
            (i, state, local) =>
            {
                if (predicate(i, local))
                {
                    found = true;   // read only after the loop ends, which publishes it
                    state.Stop();
                }

                return local;
            },
            _ => { });
        return found;
    }
}
