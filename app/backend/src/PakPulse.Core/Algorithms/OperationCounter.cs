namespace PakPulse.Core.Algorithms;

/// <summary>
/// Counts basic operations (comparisons) inside an algorithm, so the benchmarks can
/// show how the work grows with input size. Pass null when you don't need the count.
/// </summary>
public sealed class OperationCounter
{
    public long Count { get; private set; }

    public void Add(long amount = 1) => Count += amount;

    public void Reset() => Count = 0;
}
