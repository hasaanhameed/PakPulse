namespace PakPulse.Core.Algorithms;

/// <summary>
/// Picks the K highest-scoring items, e.g. the most relevant or most engaged posts.
/// Ties may come out in a different order from each method.
/// </summary>
public static class TopK
{
    /// <summary>
    /// Keep a min-heap of the best K seen so far; its top is the weakest of them, so each new item is
    /// compared with it and replaces it only if better. Time: O(n log K). Space: O(K).
    /// Returns the items highest score first.
    /// </summary>
    public static List<T> Select<T>(IEnumerable<T> items, int k, Func<T, double> score, OperationCounter? counter = null)
    {
        if (k <= 0) return [];

        var byScore = Comparer<(double Score, T Item)>.Create((a, b) => a.Score.CompareTo(b.Score));
        var heap = new MinHeap<(double Score, T Item)>(byScore, counter);

        foreach (T item in items)
        {
            double s = score(item);
            if (heap.Count < k)
            {
                heap.Push((s, item));
            }
            else
            {
                counter?.Add();
                if (s > heap.Peek().Score) heap.ReplaceTop((s, item));
            }
        }

        var result = new List<T>(heap.Count);
        while (heap.Count > 0) result.Add(heap.Pop().Item); // comes out lowest first
        result.Reverse();
        return result;
    }

    /// <summary>The baseline: sort every item by score, then take the first K. Time: O(n log n). Space: O(n).</summary>
    public static List<T> SelectBySorting<T>(IEnumerable<T> items, int k, Func<T, double> score, OperationCounter? counter = null)
    {
        if (k <= 0) return [];

        var scored = items.Select(item => (Score: score(item), Item: item)).ToList();
        scored.Sort((a, b) =>
        {
            counter?.Add();
            return b.Score.CompareTo(a.Score); // highest first
        });

        return [.. scored.Take(k).Select(x => x.Item)];
    }
}
