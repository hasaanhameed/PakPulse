namespace PakPulse.Core.Algorithms;

/// <summary>
/// The baseline: try the pattern at every position and compare character by character.
/// Time: O((n - m + 1) · m) worst case, for a text of length n and a pattern of length m. Space: O(1).
/// </summary>
public sealed class NaiveMatcher : IStringMatcher
{
    public NaiveMatcher(string pattern)
    {
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        Pattern = pattern;
    }

    public string Pattern { get; }

    public List<int> FindAll(string text, OperationCounter? counter = null)
    {
        var matches = new List<int>();
        int n = text.Length, m = Pattern.Length;

        for (int shift = 0; shift <= n - m; shift++)
        {
            int j = 0;
            while (j < m)
            {
                counter?.Add();
                if (text[shift + j] != Pattern[j]) break;
                j++;
            }
            if (j == m) matches.Add(shift);
        }

        return matches;
    }
}
