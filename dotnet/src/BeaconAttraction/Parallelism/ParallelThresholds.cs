namespace BeaconAttraction.Parallelism;

/// <summary>
/// The sizes from which the algorithms run in parallel, for one neighbor index. A parallel
/// loop costs about 5–8 µs to start, so it pays only once its work outweighs that, and the
/// work depends on what a step costs: each index has its own thresholds
/// (docs/research/parallel-benchmarks.md).
/// </summary>
/// <param name="StepLoop">A loop of one step per item (the forest's steps) goes parallel from this many items.</param>
/// <param name="TreeLevel">
/// A reverse search hands off to its parallel phase at its first level with at least this many
/// vertices, and from then on each level goes parallel from this many.
/// </param>
/// <param name="KernelLoop">A kernel loop, over candidates or over the remaining witnesses, goes parallel from this many items.</param>
/// <param name="SequentialWitnesses"><c>IsInKernel</c> tries this many witnesses sequentially before going parallel.</param>
internal sealed record ParallelThresholds(int StepLoop, int TreeLevel, int KernelLoop, int SequentialWitnesses)
{
    /// <summary>
    /// For the indexes that compute steps. Measured on 2D graphs, where a step takes about
    /// 150 ns (docs/research/parallel-benchmarks.md, sections 2 to 4):
    /// <list type="bullet">
    /// <item>a loop of 256 single steps is already about twice as fast in parallel;</item>
    /// <item>smaller tree hand-offs lose on medium trees, whose levels stay narrow;</item>
    /// <item>a kernel candidate can cost many steps, so 64 of them already pay off;</item>
    /// <item>failing candidates fail at the first witnesses or test hundreds, and 128 steps
    /// cost two to three times a parallel loop's start.</item>
    /// </list>
    /// </summary>
    public static ParallelThresholds Computed { get; } =
        new(StepLoop: ParallelLoop.MinParallelCount, TreeLevel: 256, KernelLoop: 64, SequentialWitnesses: 128);
}
