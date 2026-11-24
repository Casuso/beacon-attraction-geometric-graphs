using BeaconAttraction.Parallelism;

namespace BeaconAttraction.Tests.Unit.Parallelism;

/// <summary>Every form of <see cref="ParallelLoop"/> checks the options' cancellation token.</summary>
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
}
