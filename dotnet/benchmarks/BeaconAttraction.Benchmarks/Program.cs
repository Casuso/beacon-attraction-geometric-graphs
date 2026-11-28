using BenchmarkDotNet.Running;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Runs the benchmarks chosen on the command line (BenchmarkDotNet switcher). With
/// <c>report</c> (and optionally scenario names), the C# tables of docs/PERFORMANCE.md
/// (<see cref="PerformanceReport"/>). The tuning experiments behind docs/research/: with
/// <c>analyze</c>, the counts and shares of <see cref="Analysis"/>; with <c>tree</c>, the
/// attracted tree phase by phase (<see cref="TreeBreakdown"/>); with <c>precomputed</c> and
/// <c>thresholds</c>, <c>gains</c> or <c>all</c>, the precomputed index (<see cref="PrecomputedAnalysis"/>).
/// </summary>
/// <remarks>
/// Folders: <c>Scenarios/</c> reads the shared benchmark graphs; <c>Queries/</c> holds the
/// BenchmarkDotNet classes of the public queries on them; <c>Report/</c> the numbers for users;
/// <c>Tuning/</c> the experiments that set the library's thresholds, on graphs of their own.
/// </remarks>
public static class Program
{
    /// <summary>Entry point.</summary>
    public static void Main(string[] args)
    {
        if (args is ["report", .. var names])
        {
            PerformanceReport.Run(names);
            return;
        }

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
