namespace PakPulse.Core.Algorithms;

/// <summary>
/// A binary min-heap stored in a list: the parent of index i is (i - 1) / 2, its children are 2i + 1 and 2i + 2.
/// The smallest item is always at index 0.
/// Time: Push, Pop and ReplaceTop O(log n); Peek O(1). Space: O(n).
/// </summary>
public sealed class MinHeap<T>
{
    private readonly List<T> _items = [];
    private readonly IComparer<T> _comparer;
    private readonly OperationCounter? _counter;

    public MinHeap(IComparer<T>? comparer = null, OperationCounter? counter = null)
    {
        _comparer = comparer ?? Comparer<T>.Default;
        _counter = counter;
    }

    public int Count => _items.Count;

    public T Peek() => Count > 0 ? _items[0] : throw new InvalidOperationException("The heap is empty.");

    public void Push(T item)
    {
        _items.Add(item);
        SiftUp(Count - 1);
    }

    public T Pop()
    {
        T top = Peek();
        _items[0] = _items[^1];
        _items.RemoveAt(Count - 1);
        if (Count > 0) SiftDown(0);
        return top;
    }

    /// <summary>Remove the smallest item and add a new one in a single O(log n) step.</summary>
    public T ReplaceTop(T item)
    {
        T top = Peek();
        _items[0] = item;
        SiftDown(0);
        return top;
    }

    private void SiftUp(int i)
    {
        while (i > 0)
        {
            int parent = (i - 1) / 2;
            if (!Less(i, parent)) break;
            Swap(i, parent);
            i = parent;
        }
    }

    private void SiftDown(int i)
    {
        while (true)
        {
            int left = 2 * i + 1, right = left + 1, smallest = i;
            if (left < Count && Less(left, smallest)) smallest = left;
            if (right < Count && Less(right, smallest)) smallest = right;
            if (smallest == i) break;
            Swap(i, smallest);
            i = smallest;
        }
    }

    private bool Less(int a, int b)
    {
        _counter?.Add();
        return _comparer.Compare(_items[a], _items[b]) < 0;
    }

    private void Swap(int a, int b) => (_items[a], _items[b]) = (_items[b], _items[a]);
}
