using BenchmarkDotNet.Running;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Runs the benchmarks chosen on the command line (BenchmarkDotNet switcher); with the single
/// argument <c>analyze</c>, the counts and shares of <see cref="Analysis"/>; with <c>tree</c>,
/// the attracted tree phase by phase (<see cref="TreeBreakdown"/>).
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

        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
    }
}
