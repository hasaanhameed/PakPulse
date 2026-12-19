namespace PakPulse.Core.Algorithms;

/// <summary>
/// Greedy bin packing for LLM batches: each post is an item whose size is its estimated token count,
/// and each LLM request is a bin with a token limit and a maximum number of posts.
/// Bin packing is NP-hard, so these greedy methods trade the best answer for speed:
/// First Fit uses at most about 1.7 × the best number of bins, First Fit Decreasing at most 11/9 × best + 6/9.
/// Those guarantees are for plain bin packing. With a limit on items per bin, First Fit Decreasing can do worse than First Fit.
/// Each method returns the bins as lists of item indexes.
/// </summary>
public static class BinPacker
{
    /// <summary>Put each item, in the given order, into the first bin it fits. Time: O(n · bins), O(n²) worst case.</summary>
    public static List<List<int>> FirstFit(
        IReadOnlyList<int> sizes, int capacity, int maxItemsPerBin = int.MaxValue, OperationCounter? counter = null)
    {
        Validate(sizes, capacity, maxItemsPerBin);
        return Pack(Enumerable.Range(0, sizes.Count), sizes, capacity, maxItemsPerBin, counter);
    }

    /// <summary>Sort the items largest first, then First Fit. Time: O(n log n) for the sort + O(n · bins).</summary>
    public static List<List<int>> FirstFitDecreasing(
        IReadOnlyList<int> sizes, int capacity, int maxItemsPerBin = int.MaxValue, OperationCounter? counter = null)
    {
        Validate(sizes, capacity, maxItemsPerBin);
        var largestFirst = Enumerable.Range(0, sizes.Count).OrderByDescending(i => sizes[i]); // built-in stable sort
        return Pack(largestFirst, sizes, capacity, maxItemsPerBin, counter);
    }

    /// <summary>
    /// No packing can use fewer bins than this: ⌈total size ÷ capacity⌉, or ⌈items ÷ max per bin⌉ if larger.
    /// Used to judge how close the greedy result is to the best possible.
    /// </summary>
    public static int LowerBound(IReadOnlyList<int> sizes, int capacity, int maxItemsPerBin = int.MaxValue)
    {
        Validate(sizes, capacity, maxItemsPerBin);
        long total = sizes.Sum(s => (long)s);
        long bySize = (total + capacity - 1) / capacity;
        long byCount = ((long)sizes.Count + maxItemsPerBin - 1) / maxItemsPerBin;
        return (int)Math.Max(bySize, byCount);
    }

    private static List<List<int>> Pack(
        IEnumerable<int> order, IReadOnlyList<int> sizes, int capacity, int maxItemsPerBin, OperationCounter? counter)
    {
        var bins = new List<List<int>>();
        var used = new List<long>(); // tokens used in each bin

        foreach (int item in order)
        {
            int target = -1;
            for (int b = 0; b < bins.Count; b++)
            {
                counter?.Add();
                if (used[b] + sizes[item] <= capacity && bins[b].Count < maxItemsPerBin)
                {
                    target = b;
                    break;
                }
            }

            if (target == -1) // no bin has room: open a new one (an item bigger than the capacity gets a bin to itself)
            {
                bins.Add([]);
                used.Add(0);
                target = bins.Count - 1;
            }

            bins[target].Add(item);
            used[target] += sizes[item];
        }

        return bins;
    }

    private static void Validate(IReadOnlyList<int> sizes, int capacity, int maxItemsPerBin)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxItemsPerBin, 1);
        if (sizes.Any(s => s < 0)) throw new ArgumentException("Item sizes cannot be negative.", nameof(sizes));
    }
}
