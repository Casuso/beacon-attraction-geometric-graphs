using BenchmarkDotNet.Running;

namespace BeaconAttraction.Benchmarks;

/// <summary>
/// Runs the benchmarks chosen on the command line (BenchmarkDotNet switcher), or, with the single
/// argument <c>analyze</c>, the counts and shares of <see cref="Analysis"/>.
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

        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
    }
}
