using BeaconAttraction.Parallelism;

namespace BeaconAttraction.Tests.Unit.Parallelism;

/// <summary>
/// Every form of <see cref="ParallelLoop"/> checks the options' cancellation token, and nested
/// loops keep a shared thread limit.
/// </summary>
public class ParallelLoopTests
{
    [Theory]
    [InlineData(10)]      // below the minimum: a plain loop
    [InlineData(1_000)]   // above it: Parallel.For
    public void EveryForm_WithACancelledToken_Throws(int count)
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var parallel = new ParallelOptions { CancellationToken = source.Token };

        Assert.Throws<OperationCanceledException>(() => ParallelLoop.For(count, parallel, _ => { }));
        Assert.Throws<OperationCanceledException>(() => ParallelLoop.For(count, parallel, () => 0, (_, _) => { }));
        Assert.Throws<OperationCanceledException>(() => ParallelLoop.Any(count, parallel, () => 0, (_, _) => false));
    }

    [Fact]
    public void PlainLoop_StopsAtTheIndexAfterTheCancellation()
    {
        using var source = new CancellationTokenSource();
        var parallel = new ParallelOptions { CancellationToken = source.Token };
        var ran = new List<int>();

        Assert.Throws<OperationCanceledException>(() => ParallelLoop.For(10, parallel, i =>
        {
            ran.Add(i);
            if (i == 3)
            {
                source.Cancel();
            }
        }));

        Assert.Equal([0, 1, 2, 3], ran);
    }

    [Fact]
    public void NestedLoops_WithASharedLimit_RunAtMostThatManyBodiesAtOnce()
    {
        // Each loop alone would allow 2, so 8 outer items running inner loops could run more:
        // with the shared limit, the inner bodies never run more than 2 at a time.
        var shared = ParallelLoop.WithSharedLimit(new ParallelOptions { MaxDegreeOfParallelism = 2 });
        var gate = new Lock();
        var running = 0;
        var most = 0;
        var done = 0;

        ParallelLoop.For(
            8,
            shared,
            _ => ParallelLoop.For(
                8,
                shared,
                _ =>
                {
                    lock (gate)
                    {
                        running++;
                        most = Math.Max(most, running);
                    }

                    Thread.Sleep(1);
                    lock (gate)
                    {
                        running--;
                        done++;
                    }
                },
                minParallelCount: 1),
            minParallelCount: 1);

        Assert.Equal(64, done);
        Assert.InRange(most, 1, 2);
    }

    [Fact]
    public void SharedLimit_KeepsTheTokenAndTheLimit_OrTheOptionsThemselves()
    {
        using var source = new CancellationTokenSource();
        var limited = ParallelLoop.WithSharedLimit(new ParallelOptions { MaxDegreeOfParallelism = 3, CancellationToken = source.Token });
        var unlimited = new ParallelOptions();

        Assert.NotNull(limited);
        Assert.Equal(source.Token, limited.CancellationToken);
        Assert.Equal(3, limited.MaxDegreeOfParallelism);
        Assert.Equal(3, limited.TaskScheduler!.MaximumConcurrencyLevel);
        Assert.Same(unlimited, ParallelLoop.WithSharedLimit(unlimited));
        Assert.Null(ParallelLoop.WithSharedLimit(null));
    }
}
