using BenchmarkDotNet.Running;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Runs the benchmarks chosen on the command line (BenchmarkDotNet switcher); with the single
/// argument <c>analyze</c>, the counts and shares of <see cref="Analysis"/>; with <c>tree</c>,
/// the attracted tree phase by phase (<see cref="TreeBreakdown"/>); with <c>precomputed</c> and
/// <c>thresholds</c>, <c>gains</c> or <c>all</c>, the precomputed index (<see cref="PrecomputedAnalysis"/>).
/// </summary>
public static class Program
{
    /// <summary>Entry point.</summary>
    public static void Main(string[] args)
    {
        if (args is ["analyze"])
        {
            Analysis.Run();
            return;
        }

        if (args is ["tree"])
        {
            TreeBreakdown.Run();
            return;
        }

        if (args is ["precomputed", var part])
        {
            PrecomputedAnalysis.Run(part);
            return;
        }

        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
    }
}
